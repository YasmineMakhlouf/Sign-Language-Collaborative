// push-dispatch: sends queued phone notifications (public.push_outbox) through Firebase Cloud Messaging HTTP v1.
//
// Called by the database (pg_net, after a notification is queued, and every minute by pg_cron) with the shared
// secret stored in Vault (push_dispatch_secret). Deploy with JWT verification off: the secret is the authorization.
// Required secret: FCM_SERVICE_ACCOUNT = the Firebase service account JSON. It never leaves this function.
// Tokens, message text and credentials are never logged.

import { createClient } from "jsr:@supabase/supabase-js@2";

const BATCH_SIZE = 50;
const MAX_BATCHES = 10;
const CONCURRENCY = 10;
const TIME_BUDGET_MS = 25_000;
const FCM_TIMEOUT_MS = 10_000;
const ICON = "ic_stat_sawt";
const COLOR = "#6C55A6";

type Json = Record<string, unknown>;

interface Job {
  id: number;
  token: string;
  title: string;
  body: string;
  channel: string;
  tag: string;
  priority: "high" | "normal";
  data: Record<string, string>;
}

type Outcome = "sent" | "retry" | "invalid_token" | "failed";

interface Result {
  id: number;
  outcome: Outcome;
  error?: string;
}

interface ServiceAccount {
  project_id: string;
  client_email: string;
  private_key: string;
  token_uri?: string;
}

function reply(status: number, body: Json): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", "Cache-Control": "no-store" },
  });
}

function serverKey(): string | null {
  const keys = Deno.env.get("SUPABASE_SECRET_KEYS");
  if (keys) {
    try {
      const parsed = JSON.parse(keys) as Record<string, string>;
      if (typeof parsed?.default === "string" && parsed.default) return parsed.default;
    } catch {
      console.error("push-dispatch: SUPABASE_SECRET_KEYS is not valid JSON");
    }
  }
  return Deno.env.get("SUPABASE_SERVICE_ROLE_KEY") ?? null;
}

function serviceAccount(): ServiceAccount | null {
  const raw = Deno.env.get("FCM_SERVICE_ACCOUNT");
  if (!raw) return null;
  try {
    const parsed = JSON.parse(raw) as ServiceAccount;
    if (!parsed.project_id || !parsed.client_email || !parsed.private_key) return null;
    return parsed;
  } catch {
    return null;
  }
}

function base64Url(bytes: Uint8Array | string): string {
  const data = typeof bytes === "string" ? new TextEncoder().encode(bytes) : bytes;
  let binary = "";
  for (const b of data) binary += String.fromCharCode(b);
  return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function pemToDer(pem: string): ArrayBuffer {
  const body = pem.replace(/-----BEGIN PRIVATE KEY-----|-----END PRIVATE KEY-----|\s/g, "");
  const binary = atob(body);
  const der = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) der[i] = binary.charCodeAt(i);
  return der.buffer;
}

let cachedToken: { value: string; expiresAt: number } | null = null;
let tokenRequest: Promise<string> | null = null;

function accessToken(account: ServiceAccount, forceRefresh = false): Promise<string> {
  const now = Math.floor(Date.now() / 1000);
  if (!forceRefresh && cachedToken && cachedToken.expiresAt - 60 > now) return Promise.resolve(cachedToken.value);
  if (tokenRequest) return tokenRequest;
  tokenRequest = requestAccessToken(account).finally(() => { tokenRequest = null; });
  return tokenRequest;
}

async function requestAccessToken(account: ServiceAccount): Promise<string> {
  const now = Math.floor(Date.now() / 1000);

  const tokenUri = account.token_uri ?? "https://oauth2.googleapis.com/token";
  const header = base64Url(JSON.stringify({ alg: "RS256", typ: "JWT" }));
  const claims = base64Url(JSON.stringify({
    iss: account.client_email,
    scope: "https://www.googleapis.com/auth/firebase.messaging",
    aud: tokenUri,
    iat: now,
    exp: now + 3600,
  }));
  const key = await crypto.subtle.importKey(
    "pkcs8",
    pemToDer(account.private_key),
    { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" },
    false,
    ["sign"],
  );
  const signature = new Uint8Array(await crypto.subtle.sign("RSASSA-PKCS1-v1_5", key, new TextEncoder().encode(`${header}.${claims}`)));
  const assertion = `${header}.${claims}.${base64Url(signature)}`;

  const response = await fetch(tokenUri, {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({ grant_type: "urn:ietf:params:oauth:grant-type:jwt-bearer", assertion }),
    signal: AbortSignal.timeout(FCM_TIMEOUT_MS),
  });
  if (!response.ok) throw new Error(`oauth_${response.status}`);
  const json = await response.json() as { access_token?: string; expires_in?: number };
  if (!json.access_token) throw new Error("oauth_no_token");
  cachedToken = { value: json.access_token, expiresAt: now + (json.expires_in ?? 3600) };
  return cachedToken.value;
}

function fcmMessage(job: Job): Json {
  const isConversation = job.tag.startsWith("conversation:");
  return {
    message: {
      token: job.token,
      notification: { title: job.title, body: job.body },
      data: job.data,
      android: {
        priority: job.priority === "high" ? "HIGH" : "NORMAL",
        ttl: "86400s",
        ...(isConversation ? { collapse_key: job.tag.slice(0, 100) } : {}),
        notification: {
          channel_id: job.channel,
          icon: ICON,
          color: COLOR,
          tag: job.tag,
          visibility: "PRIVATE",
          default_sound: true,
          default_vibrate_timings: true,
          notification_priority: job.priority === "high" ? "PRIORITY_HIGH" : "PRIORITY_DEFAULT",
        },
      },
    },
  };
}

function fcmError(json: unknown): { code: string; aboutToken: boolean } {
  const error = (json as { error?: { status?: string; message?: string; details?: Array<{ errorCode?: string }> } })?.error;
  const detail = error?.details?.find((d) => typeof d?.errorCode === "string")?.errorCode;
  return { code: detail ?? error?.status ?? "UNKNOWN", aboutToken: /registration token/i.test(error?.message ?? "") };
}

async function send(job: Job, account: ServiceAccount): Promise<Result> {
  const url = `https://fcm.googleapis.com/v1/projects/${account.project_id}/messages:send`;
  for (let attempt = 0; attempt < 2; attempt++) {
    let response: Response;
    try {
      const token = await accessToken(account, attempt > 0);
      response = await fetch(url, {
        method: "POST",
        headers: { "Content-Type": "application/json", Authorization: `Bearer ${token}` },
        body: JSON.stringify(fcmMessage(job)),
        signal: AbortSignal.timeout(FCM_TIMEOUT_MS),
      });
    } catch (e) {
      return { id: job.id, outcome: "retry", error: e instanceof Error ? e.message.slice(0, 60) : "network" };
    }
    if (response.ok) {
      await response.body?.cancel();
      return { id: job.id, outcome: "sent" };
    }
    const { code, aboutToken } = fcmError(await response.json().catch(() => null));
    if (response.status === 401 && attempt === 0) continue;
    if (code === "UNREGISTERED" || code === "SENDER_ID_MISMATCH" || response.status === 404 || (code === "INVALID_ARGUMENT" && aboutToken)) {
      return { id: job.id, outcome: "invalid_token", error: code };
    }
    if (code === "INVALID_ARGUMENT") return { id: job.id, outcome: "failed", error: code };
    return { id: job.id, outcome: "retry", error: `${code} HTTP ${response.status}` };
  }
  return { id: job.id, outcome: "retry", error: "UNAUTHENTICATED" };
}

async function sendAll(jobs: Job[], account: ServiceAccount): Promise<Result[]> {
  const results: Result[] = [];
  let next = 0;
  async function worker() {
    while (next < jobs.length) {
      const job = jobs[next++];
      if (!job?.token || !job.title) {
        results.push({ id: job.id, outcome: "failed", error: "incomplete_job" });
        continue;
      }
      results.push(await send(job, account));
    }
  }
  await Promise.all(Array.from({ length: Math.min(CONCURRENCY, jobs.length) }, worker));
  return results;
}

Deno.serve(async (req) => {
  if (req.method !== "POST") return reply(405, { error: "method_not_allowed" });

  const secret = req.headers.get("x-push-secret") ?? "";
  const supabaseUrl = Deno.env.get("SUPABASE_URL");
  const key = serverKey();
  if (!supabaseUrl || !key) {
    console.error("push-dispatch: server key missing");
    return reply(500, { error: "server_misconfigured" });
  }
  const admin = createClient(supabaseUrl, key, { auth: { persistSession: false, autoRefreshToken: false } });

  if (secret.length < 32) return reply(401, { error: "unauthorized" });
  const verified = await admin.rpc("push_verify_dispatch_secret", { p_secret: secret });
  if (verified.error || verified.data !== true) return reply(401, { error: "unauthorized" });

  const account = serviceAccount();
  if (!account) {
    console.error("push-dispatch: FCM_SERVICE_ACCOUNT is missing or invalid; jobs stay queued");
    return reply(503, { error: "fcm_not_configured" });
  }

  const started = Date.now();
  const totals = { claimed: 0, sent: 0, retry: 0, invalid_token: 0, failed: 0 };
  for (let batch = 0; batch < MAX_BATCHES && Date.now() - started < TIME_BUDGET_MS; batch++) {
    const claimed = await admin.rpc("push_claim", { p_limit: BATCH_SIZE });
    if (claimed.error) {
      console.error("push-dispatch: claim failed", claimed.error.code ?? "");
      break;
    }
    const jobs = (claimed.data ?? []) as Job[];
    if (jobs.length === 0) break;
    totals.claimed += jobs.length;

    const results = await sendAll(jobs, account);
    for (const r of results) totals[r.outcome]++;
    const completed = await admin.rpc("push_complete", { p_results: results });
    if (completed.error) {
      console.error("push-dispatch: complete failed", completed.error.code ?? "");
      break;
    }
  }

  console.log("push-dispatch", JSON.stringify(totals));
  return reply(200, { ok: true, ...totals });
});
