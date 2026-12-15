# Sign Universe (عالم الإشارات) — setup and test checklist

A shared 3D holographic sphere of Arabic names. Each participant adds their name by **signing it letter by letter**
with the app's existing Alphabet model. Tapping a name lets Sima fingerspell it.

## Status

| Part | State |
|---|---|
| Unity code, shaders, Editor builder | Written; all assemblies compile (no errors) |
| Standalone tests (speller, placement, store, labels) + synthetic benchmark | 143 / 143 pass |
| Letters / Numbers / Health regression suite | 215 / 215 pass |
| Supabase migration `migrations/20261116200000_sign_universe.sql` | **NOT APPLIED** (the apply was declined in the permission prompt). Apply it, then run `tests/sign_universe_test.sql` |
| SignUniverse.unity | Created when you run the menu below |
| Play mode, Android, iOS | **Not tested** |

## Setup (once)

1. **Supabase.** Apply `Supabase/supabase/migrations/20261116115251_sign_universe.sql`, either in the SQL Editor or through the
   MCP `apply_migration` with the name `sign_universe`. Then run `Supabase/tests/sign_universe_test.sql`. It rolls
   everything back, and its last line should read `... ALL PASSED`.
2. **Unity.** Let Unity import and compile. Check that the Console shows no errors, including no shader errors for
   `Assets/Shaders/SignUniverse`.
3. Run the menu **Idak Sawtak > Community > Apply Sign Universe (keeps your edits)**. It creates:
   - `Assets/Scenes/SignUniverse.unity` (added to Build Settings);
   - the assets in `Assets/Art/SignUniverse`: the glow sprite, the HoloSphere and Glow materials, the label text
     preset, and Sima's RenderTexture;
   - `Assets/Prefabs/SignUniverse/UniverseNameLabel.prefab`;
   - two entry points in `Community.unity`:
     - a ★ button in the header, left of the connection pill;
     - a banner at the top of Discover.

   Running it again only adds what is missing and reconnects empty references. To regenerate a part, delete it in the
   scene and run the menu again.

## Fixes after the first scene build (2026-11-16)

- `ArgumentException: Unsupported value for 'axis'`: the builder wrote a `Vector3` through `ProfileBuilder.Set`, which has no
  Vector3 case. It now uses `SerializedProperty.vector3Value`.
- "No cameras rendering": UniverseCamera renders into a texture, so no camera was presenting to the display. The builder
  now adds **ScreenCamera** (Main Camera, clears to the background, draws nothing itself), sets UniverseCamera to
  depth -1, and keeps the full-screen RawImage hidden until its texture exists. Rerunning the menu patches an existing
  scene in place.
- Signing: two identical letters in a row (e.g. م م) now need the hand to drop or change before the second one counts.

## Names: one personal name per account, extra names for the owner (2026-11-16)

- **Everyone** (learner, admin, owner): exactly ONE personal name, signed letter by letter with the Alphabet model. "أضف اسمك"
  when there is none, "اسمي" afterwards (change by signing again, hide, remove).
- **The app owner only** (the existing `profiles.role = 'owner'`, held by one account; enforced by the unique index
  `profiles_single_owner` and the trigger `profiles_protect_role`): **"إدارة الأسماء"** adds, renames, hides / shows and removes any
  number of EXTRA names without the camera. Server-side: every call checks `require_staff('owner')` and writes the audit log.
  Admins and learners are refused, and the button is hidden for them.
- Extra names live in `sign_universe_curated`, separate from personal names. They have no user id, are never "me", and are not
  verified. The name card says "اسم أضافه فريق عالم الإشارات", and their labels have their own colour. Each has a stable place
  from its own id.
- Migrations `20261116134943_sign_universe_admin_names` + `20261116140211_sign_universe_mine_boolean` (applied).
  Tests: `sign_universe_test.sql` 106/106, `sign_universe_admin_test.sql` 57/57 (both rolled back).

## Guest names (owner only, 2026-11-16)

- In **"إدارة الأسماء"** the owner types a guest's name and taps **"سجّل الضيف بلغة الإشارة"**. The same signing screen opens
  (title "سجّل اسم ضيف بلغة الإشارة"), with the same camera, Alphabet model and 1-second rule. The guest signs every letter, and
  only then is the name saved, as a **guest** name: verified, never linked to the owner's account, and never "my name". Its card
  says "اسم ضيف، تم التحقق منه بلغة الإشارة".
- Renaming a guest name ("أعد التسجيل بلغة الإشارة") means signing it again. Hide / show / remove don't need the camera.
- Adding a name without signing is switched off on the server (`signing_required`).
- Roles: only `owner` (one account) and `learner` are in use. `admin` exists only as an allowed value from the Admin Dashboard;
  no account has it, and it is refused here.
- Migration `20261116210823_sign_universe_guest_names` (applied). Tests: guest 34/34, owner/learner 57/57, base 106/106.

## How it works

**Scene layout.**
- **UniverseCamera** renders the 3D universe into a screen-sized RenderTexture.
- A full-screen **RawImage** in the Canvas shows that texture (`UniverseView`). The app's push/pop slide, overlay order
  and touch input therefore behave as on every other screen.
- The rest of the app stays 2D.

**Sphere.**
- `HoloSphere.shader` (additive, unlit, one pass): fresnel rim from purple to cyan, latitude/longitude grid, a slow
  scan band and a faint far side.
- Decorations: 3 orbit rings (LineRenderers), a star field and drifting motes (particle systems), and soft backglow
  sprites.
- No post-processing.

**Motion (`UniverseOrbit`).**
- **Auto-rotation:** 6°/s to the right, frame-rate independent.
- **Drag:** turns the sphere in any direction, and keeps momentum that fades out. The automatic turn eases back in
  2.5 s after the last touch.
- **Zoom:** pinch, or the mouse wheel in the Editor, between distances 3.1 and 8.5 (sphere radius 2), so the camera
  never goes inside.
- **Tap:** only counts below the EventSystem's drag threshold, so a drag never selects a name.

**Where names sit.**
- The server stores latitude, longitude and tile from `md5("sign-universe:" + user id)`: uniform over latitudes
  −70°…70°, tiles of 15°×15°.
- A name never moves when others join. Removing your name and adding it again keeps the same place.

**Labels.**
- Every 0.12 s, `LabelSelector` picks the names that get a label:
  - only names facing the camera;
  - your own name and the selected one first, then the most central;
  - never two that overlap (occupancy grid).
- At most 150 labels fully zoomed in, and 12 fully zoomed out.
- Labels come from a fixed pool of 3D TextMesh Pro objects. They are never created per member.
- Each label shows the name shaped once (ArabicShaper / RTLTMPro, right to left), always faces the camera, and keeps the
  same screen size. The Almarai atlas is dynamic, so new glyphs are added as needed.

**Points.**
- One particle system draws every loaded name at its exact place.
- Members that aren't loaded are drawn as points spread inside their tile, using the server's per-tile counts. These
  points are approximate.
- Budget: 6,000 points. The points rebuild only when the data changes.

**Loading.**
- `sign_universe_overview` gives the totals and per-tile counts.
- Then pages of 500 names are loaded, up to 3,000 kept. When you zoom into a region whose members aren't all loaded,
  that region's tiles are fetched: at most 1,500 extra, and the oldest regions are dropped first.
- The database has no 200-name limit.

**Live updates.**
- Realtime INSERT on `sign_universe_feed`, a row holding only a change number, then `sign_universe_changes` after the
  last change number. Bursts are debounced and nothing is ever reloaded in full.
- Catch-up runs after every reconnect.
- One socket per open screen, stopped when the screen closes.

## Adding your name

1. Type the name in **"اسمك بالعربي"**.
   - TextMesh Pro's input field can't shape Arabic, so the real field stays invisible and a shaped copy is shown in its
     place. The phone's own keyboard text box shows Arabic natively.
2. The name is checked while you type. The server applies the same rules again in `sign_universe_letters`; both are
   tested with the same vectors.
   - Unicode NFC; whitespace collapsed; up to 3 words; 2–16 signs; at most 40 characters.
   - Arabic letters only. Diacritics and tatweel are allowed and kept in the shown name, but they are not signed.
3. **Letters → Alphabet model classes.** All 31 classes were inspected in the model's MANIFEST:
   - ا aleff, ب bb, ت taa, ث thaa, ج jeem, ح haa, خ khaa, د dal, ذ thal, ر ra, ز zay, س seen, ش sheen, ص saad,
     ض dhad, ط ta, ظ dha, ع ain, غ ghain, ف fa, ق gaaf, ك kaaf, ل laam, م meem, ن nun, ه ha, و waw, ي ya, ة toot.
   - ل followed by ا is the single sign **لا (la)**.
   - **ال is not turned into "al"**: in names such as الياس it isn't the article, so it is signed ا then ل. The "al"
     class is therefore never used for names.
4. **Unsupported letters:** أ إ آ ٱ ء ئ ؤ ى and Persian letters have no class in the model, so they are not signed as
   another letter.
   - The app explains this in Arabic.
   - Where a common plain spelling exists (أ إ آ ٱ → ا, ى/ی → ي, ک → ك), it offers that spelling as a button the user
     may choose. Otherwise it asks for another spelling.
   - The name is never changed silently.
5. **Start.** The server starts an attempt and decides the letters (`sign_universe_start`).
6. **Signing.** One letter at a time, using the lessons' camera and recognition stack (`DeviceCameraController`,
   `SignRecognitionSession` with `alphabet_v2_combined`) and the quiz rule: only that exact letter, held steadily for
   1 s.
   - **"أظهر الحرف"** shows Sima signing it; **"أعد المحاولة"** restarts the letter.
   - No model labels or confidence numbers are ever shown.
7. **Save.** The recognised letters (model, version, label, confidence; no images) go to `sign_universe_submit`. Then
   **"صار اسمك جزء من عالم الإشارات!"** appears, and the camera flies to your name and highlights it.

**What the server checks, and the limits of that check.**
- The server checks that:
  - the attempt is yours, unexpired and unused;
  - every label is exactly the expected letter;
  - the model is the active `alphabet_v2_combined` version;
  - each confidence is between 0.6 and 1;
  - at least 1 s passed per letter.
- Attempts are limited to 20 per hour.
- These are **consistency checks of client-side recognition, not cryptographic proof** that a person signed the name.
  A modified client could still fake the evidence. No camera images or video are sent or stored.

## Privacy and control

- The tables are behind RLS with no table grants. Every read and write goes through `security definer` functions that
  use `auth.uid()`.
- A user can only create or change their own entry. There is one entry per user, and a second submission updates it.
- Public names show only the Arabic display name and its place: no email, username, confidence or letters. Letters are
  fetched only for the playback.
- Names are hidden when the account is banned or suspended, and when either user has blocked the other.
- **"أظهر اسمي للجميع"** makes a name visible to yourself only (opt out).
- **"احذف اسمي"** removes the name and letters. The account, XP, streak and progress are untouched. The empty row keeps
  your place on the sphere.
- Staff can hide a name with `admin_sign_universe_hide(user, hide, reason)`. This is audited, and a hidden name can't
  be re-added by its owner.

## Synthetic benchmark (desktop .NET, one core; NOT a phone)

This is the label-selection CPU work done every 0.12 s, with the app's loading caps.

| Users | Loaded | Requests at open | Selection ms (avg / max) | Labels | Allocation per pass |
|---|---|---|---|---|---|
| 100 | 100 | 3 | 0.010 / 0.014 | 20 | 0 B |
| 1,000 | 1,000 | 4 | 0.094 / 0.108 | 74 | 0 B |
| 10,000 | 3,000 | 8 | 0.278 / 0.311 | 94 | 0 B |
| 100,000 | 3,000 | 8 | 0.245 / 0.293 | 94 | 0 B |

**Not measured yet: real frame rate, GPU time, draw calls and device memory.**
- Measure them in Play mode, and on a mid-range Android phone:
  - set **Synthetic Users** on the Canvas's `SignUniverseScreen` (Editor only; nothing is written to the database);
  - turn on **Show Stats**;
  - use Unity's Profiler / Frame Debugger.
- Expected draw calls: the sphere, the points, 3 rings, stars, motes, 3 backglows, and about one batch per label. Each
  label is a TextMesh Pro mesh sharing one material.

## Play mode / device checklist (not yet run)

- Community → ★ button or the Discover banner → Sign Universe slides in.
- **Sphere:** it turns slowly to the right. Drag turns it in every direction, with momentum, and the auto-turn resumes.
  Pinch zooms within limits. A drag never opens a name.
- **Labels:** names read correctly in Arabic (joined letters, right to left, لا ligature) and never flip while turning.
  Zoomed out shows mostly points; zoomed in shows more names, without overlaps.
- **Adding a name:**
  - "أضف اسمك" → type نور → letters ن - و - ر → "ابدأ بلغة الإشارة";
  - sign each letter: a wrong letter shows "هذه إشارة مختلفة"; "أظهر الحرف" shows Sima;
  - success → the camera flies to your name, highlighted.
- **Unsupported letters:** type أحمد → the explanation appears with the "استخدم «احمد»" button.
- **Tapping a name:** the card opens → "شاهد الاسم بلغة الإشارة" → Sima signs each letter while the letter is shown
  large. Replay and Back work.
- **My name:** "اسمي" → visibility toggle, change name, remove (with confirmation).
- **Live update:** with two accounts, a name added on one appears on the other without restarting.
- **Camera:** the camera turns off when leaving signing or the screen. Android Back closes panels, then the screen.
- **Regression:** Numbers, Letters and Health still work.
