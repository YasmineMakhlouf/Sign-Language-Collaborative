# Mandatory usernames — manual Unity checks

Database: migrations `usernames_mandatory` and `usernames_hidden_until_chosen` (applied).
Automated: `Supabase/tests/usernames_mandatory_test.sql` (38 checks, rolled back).

## One-time setup in Unity
1. Menu **Idak Sawtak > Auth > Build Username Setup Scene**. This creates `Assets/Scenes/UsernameSetup.unity` and adds it to Build Settings.
2. Open the scene and adjust the layout if you like. It is a normal scene you can edit in Edit Mode.

## Checks
| # | Steps | Expected |
|---|-------|----------|
| 1 | Sign up a new account and verify the email | Username Setup opens; no way to reach the Roadmap |
| 2 | Android Back on Username Setup | Stays on the screen |
| 3 | Type `ab`, `1abc`, `admin` | Red message; Continue disabled. Spaces and symbols can't be typed |
| 4 | Type `TEST` (owner's name in another case) | "already taken"; Continue disabled |
| 5 | Type a free name | "@name is available"; Continue enabled |
| 6 | Press Continue | Story (first time) then the Roadmap |
| 7 | Close the app and reopen | Goes straight in; never asked again |
| 8 | Log in with an account that existed before | Never asked; keeps its username (or a `user_12345` one) |
| 9 | Edit Profile → change username | Saved; duplicates (any case) and reserved names refused |
| 10 | New account, close the app on Username Setup, reopen | Username Setup again |
| 11 | "Log out" on Username Setup | Back to Welcome |
| 12 | Community search for a new account that hasn't chosen yet | Not found |
