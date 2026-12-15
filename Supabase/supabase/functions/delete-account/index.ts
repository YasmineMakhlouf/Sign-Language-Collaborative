// Idak Sawtak — delete-account Edge Function. REVIEW FIRST. NOT deployed automatically.
//
// Permanently deletes the CALLER's account. The caller is identified only by the access token in the
// Authorization header; the request body is ignored, so a client can never name another user.
//
// Security checks, in order:
//   1. The token is validated by Supabase Auth (auth.getUser): signature, expiry, user still exists.
//   2. Recent re-authentication: the token's signed "amr" claim must contain a "password" entry whose
//      timestamp is at most MAX_REAUTH_AGE_SECONDS old. Supabase records that timestamp when the password
//      was actually checked (sign-in / re-authentication); refreshing a session does NOT move it forward.
//      So an old or stolen session cannot delete the account; only a password entered in the last few
//      minutes can. The password itself never reaches this function.
// Then, using the service-role key that exists only inside this function's environment:
//   3. Deletes the user's files in the avatars bucket ({user id}/...).
//   4. Deletes the user's rows in one database transaction: public.delete_user_data(user id)
//      (Supabase/09_account_deletion.sql). Shared learning content is never touched.
//   5. Deletes the Supabase Auth user (hard delete: sessions, refresh tokens and identities go with it).
// Each step is safe to repeat, so a retry after a network interruption finishes the job. Tokens,
// passwords and email addresses are never logged.

import { createClient } from "jsr:@supabase/supabase-js@2";

const MAX_REAUTH_AGE_SECONDS = 5 * 60;
const CLOCK_SKEW_SECONDS = 60;
const AVATARS_BUCKET = "avatars";

type Json = Record<string, unknown>;

function reply(status: number, body: Json): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", "Cache-Control": "no-store" },
  });
}

/**
 * The server key Supabase injects into every Edge Function. Projects on the new API keys get
 * SUPABASE_SECRET_KEYS ({"default": "sb_secret_..."}); the legacy SUPABASE_SERVICE_ROLE_KEY is used only as a
 * fallback (it stops working once legacy keys are disabled). Neither is ever logged or sent to the app.
 */
function serverKey(): string | null {
  const keys = Deno.env.get("SUPABASE_SECRET_KEYS");
  if (keys) {
    try {
      const parsed = JSON.parse(keys) as Record<string, string>;
      if (typeof parsed?.default === "string" && parsed.default) return parsed.default;
    } catch {
      console.error("delete-account: SUPABASE_SECRET_KEYS is not valid JSON");
    }
  }
  return Deno.env.get("SUPABASE_SERVICE_ROLE_KEY") ?? null;
}

/** Payload of a JWT that Supabase Auth has already validated (step 1). */
function decodePayload(jwt: string): Json | null {
  const parts = jwt.split(".");
  if (parts.length !== 3) return null;
  try {
    const b64 = parts[1].replace(/-/g, "+").replace(/_/g, "/");
    const padded = b64.padEnd(b64.length + ((4 - (b64.length % 4)) % 4), "=");
    return JSON.parse(atob(padded)) as Json;
  } catch {
    return null;
  }
}

/** Unix time of the most recent password authentication recorded in the token, or 0. */
function lastPasswordAuth(claims: Json): number {
  const amr = Array.isArray(claims.amr) ? claims.amr : [];
  let latest = 0;
  for (const entry of amr) {
    if (entry && typeof entry === "object") {
      const e = entry as Json;
      if (e.method === "password" && typeof e.timestamp === "number" && e.timestamp > latest) latest = e.timestamp;
    }
  }
  return latest;
}

// deno-lint-ignore no-explicit-any
async function deleteFolder(admin: any, folder: string, depth = 0): Promise<string | null> {
  if (depth > 3) return "folder_too_deep";
  for (let round = 0; round < 50; round++) { // 50 × 100 files: far beyond an avatar folder; stops a runaway loop.
    const { data, error } = await admin.storage.from(AVATARS_BUCKET).list(folder, { limit: 100, offset: 0 });
    if (error) return /not.?found/i.test(error.message ?? "") ? null : "list_failed";
    if (!data || data.length === 0) return null;

    const files: string[] = [];
    for (const item of data) {
      const path = `${folder}/${item.name}`;
      if (item.id === null) {
        const nested = await deleteFolder(admin, path, depth + 1); // A sub-folder.
        if (nested) return nested;
      } else {
        files.push(path);
      }
    }
    if (files.length === 0) return null;
    const { error: removeError } = await admin.storage.from(AVATARS_BUCKET).remove(files);
    if (removeError) return "remove_failed";
  }
  return "too_many_files";
}

Deno.serve(async (req: Request) => {
  if (req.method !== "POST") return reply(405, { error: "method_not_allowed" });

  const header = req.headers.get("Authorization") ?? "";
  const token = header.startsWith("Bearer ") ? header.slice(7).trim() : "";
  if (!token) return reply(401, { error: "not_authenticated" });

  const url = Deno.env.get("SUPABASE_URL");
  const serviceKey = serverKey();
  if (!url || !serviceKey) {
    console.error("delete-account: missing SUPABASE_URL or a secret / service_role key");
    return reply(500, { error: "server_not_configured" });
  }
  const admin = createClient(url, serviceKey, { auth: { persistSession: false, autoRefreshToken: false } });

  // 1. Who is calling (verified by Supabase Auth, never taken from the request body).
  const { data: userData, error: userError } = await admin.auth.getUser(token);
  const user = userData?.user;
  if (userError || !user) return reply(401, { error: "not_authenticated" });

  // 2. Password entered within the last few minutes.
  const claims = decodePayload(token);
  if (!claims || claims.sub !== user.id) return reply(401, { error: "not_authenticated" });
  const now = Math.floor(Date.now() / 1000);
  const passwordAt = lastPasswordAuth(claims);
  if (!passwordAt || now - passwordAt > MAX_REAUTH_AGE_SECONDS || passwordAt > now + CLOCK_SKEW_SECONDS) {
    return reply(403, { error: "reauthentication_required" });
  }

  const ref = user.id.slice(0, 8); // Short reference for logs (no email, no token).

  // 3. Avatar files.
  const storageProblem = await deleteFolder(admin, user.id);
  if (storageProblem) {
    console.error(`delete-account ${ref}: storage cleanup failed (${storageProblem})`);
    return reply(500, { error: "storage_cleanup_failed" });
  }

  // 4. The user's rows, in one transaction.
  const { data: removed, error: dataError } = await admin.rpc("delete_user_data", { p_user_id: user.id });
  if (dataError) {
    // Message text is from Postgres (table/constraint names, no personal data) and helps fix FK problems.
    console.error(`delete-account ${ref}: data cleanup failed (${dataError.code ?? "?"}: ${dataError.message ?? ""})`);
    return reply(500, { error: "data_cleanup_failed" });
  }
  console.log(`delete-account ${ref}: rows removed ${JSON.stringify(removed ?? {})}`);

  // 5. The Auth user itself (hard delete).
  const { error: deleteError } = await admin.auth.admin.deleteUser(user.id, false);
  if (deleteError) {
    // A parallel request may have finished first: that is still a deleted account.
    if (deleteError.status === 404 || /not.?found/i.test(deleteError.message ?? "")) {
      return reply(200, { deleted: true });
    }
    console.error(`delete-account ${ref}: auth user deletion failed (${deleteError.status ?? "?"}: ${deleteError.message ?? ""})`);
    return reply(500, { error: "auth_delete_failed" });
  }

  console.log(`delete-account ${ref}: deleted`);
  return reply(200, { deleted: true });
});
