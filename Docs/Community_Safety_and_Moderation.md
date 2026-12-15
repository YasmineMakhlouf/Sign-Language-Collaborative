# Community: privacy, safety and moderation

The app is for learners aged 13+. Community is built so that safety rules are enforced **by the database**, not
only by the Unity screens.

## What other users can see

| Data | Who can see it |
|---|---|
| Username, display name, avatar | Anyone who finds you (search, suggestions, requests, chats) |
| Bio, learning interests | You, your friends, and everyone if your profile is **Searchable** |
| Email, age group, role, password | Nobody. The Community functions never return them |
| Location | Never collected. There is no map, GPS or nearby feature |
| Messages | Only the two people in the conversation (RLS). Moderators see only the text copied into a report |

## User controls (Community settings)

- **Searchable profile** (`profiles.is_public`, off by default): when off, partial searches and suggestions skip you;
  only someone who types your exact username can find you.
- **Show me in suggestions** (`show_in_suggestions`).
- **Allow messages** (`allow_messages_from`): turn off to pause all chats.
- **Block**: hides both users from each other, removes the friendship and pending requests, and stops messages in
  both directions. Unblock any time from Community settings.
- **Report** a user or a single message, with a reason, optional details and "Also block".

## Built-in limits (spam protection)

| Action | Limit |
|---|---|
| Friend requests | 20 per hour, at most 50 waiting; 24 h wait after a decline; one pending request per pair |
| Messages | 30 per minute, 1000 per day; 1–1000 characters; only between accepted friends |
| Reports | 10 per day; the same open report isn't repeated within 24 h |
| Usernames | Reserved names (admin, support, sima, official, …) are refused |

## Moderation process

Reports are stored in `public.user_reports` (reason, details, reporter, reported user and, for message reports,
a copy of the message text in `message_snapshot`). Regular users can only see their own reports.

**Who moderates:** the owner (and, if ever delegated, admins) in the in-app **Owner Dashboard**
(Settings → Owner Dashboard). See `Admin_Dashboard_Guide.md` for the full review workflow: pending →
under review → dismissed / resolved / actioned, message removal, warnings, suspensions, bans, appeals, and the
audit log. Every decision is recorded.

Useful query (SQL Editor):

```sql
select r.created_at, r.reason, r.details, r.message_snapshot,
       reporter.username as reporter, reported.username as reported,
       (select count(*) from public.user_reports x where x.reported_id = r.reported_id) as reports_about_user
from public.user_reports r
left join public.profiles reporter on reporter.id = r.reporter_id
left join public.profiles reported on reported.id = r.reported_id
where r.status = 'open'
order by (r.reason = 'safety') desc, r.created_at;
```

## Deleted accounts

All Community rows reference `profiles(id)` with `on delete cascade`, and the existing `delete_user_data`
function also clears every table that points at the user. Deleting an account removes its friendships,
requests, blocks, reports, conversations and messages.
