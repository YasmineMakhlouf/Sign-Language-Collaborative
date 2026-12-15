-- Detailed Progress: per-exercise review items, read functions and idempotent quiz submission.
-- Additive only: no existing row is updated or deleted, submit_lesson is unchanged.

create table if not exists public.learning_review_items (
  user_id uuid not null references auth.users(id) on delete cascade,
  exercise_id uuid not null references public.exercises(id) on delete cascade,
  lesson_id uuid not null references public.lessons(id) on delete cascade,
  status text not null default 'active' check (status in ('active', 'resolved')),
  wrong_count integer not null default 1 check (wrong_count >= 1),
  first_wrong_at timestamptz not null,
  last_wrong_at timestamptz not null,
  last_wrong_session_id uuid references public.lesson_sessions(id) on delete set null,
  last_wrong_answer jsonb not null default '{}'::jsonb,
  resolved_at timestamptz,
  resolved_session_id uuid references public.lesson_sessions(id) on delete set null,
  last_event_at timestamptz not null,
  primary key (user_id, exercise_id),
  constraint learning_review_items_resolution check ((status = 'resolved') = (resolved_at is not null))
);

create index if not exists idx_review_items_user_status on public.learning_review_items (user_id, status, last_wrong_at desc);
create index if not exists idx_review_items_lesson on public.learning_review_items (lesson_id);
create index if not exists idx_attempts_exercise on public.exercise_attempts (exercise_id);
create index if not exists idx_sessions_user_lesson on public.lesson_sessions (user_id, lesson_id, started_at desc);

alter table public.learning_review_items enable row level security;
drop policy if exists review_items_read_self on public.learning_review_items;
create policy review_items_read_self on public.learning_review_items
  for select to authenticated using (user_id = (select auth.uid()));
revoke all on table public.learning_review_items from public, anon, authenticated;
grant select on table public.learning_review_items to authenticated;
grant all on table public.learning_review_items to service_role;

create table if not exists public.lesson_submission_keys (
  user_id uuid not null references auth.users(id) on delete cascade,
  attempt_key uuid not null,
  session_id uuid references public.lesson_sessions(id) on delete set null,
  result jsonb not null,
  created_at timestamptz not null default now(),
  primary key (user_id, attempt_key)
);
alter table public.lesson_submission_keys enable row level security;
revoke all on table public.lesson_submission_keys from public, anon, authenticated;
grant all on table public.lesson_submission_keys to service_role;

create or replace function public.track_review_item()
returns trigger
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_user uuid;
  v_lesson uuid;
  v_type text;
  v_at timestamptz := coalesce(new.attempted_at, now());
begin
  begin
    select s.user_id, s.lesson_id, l.lesson_type into v_user, v_lesson, v_type
      from public.lesson_sessions s join public.lessons l on l.id = s.lesson_id
     where s.id = new.session_id;
    if v_user is null or v_type is distinct from 'quiz' or new.is_correct is null then
      return new;
    end if;

    if new.is_correct then
      update public.learning_review_items r
         set status = 'resolved', resolved_at = v_at, resolved_session_id = new.session_id, last_event_at = v_at
       where r.user_id = v_user and r.exercise_id = new.exercise_id
         and r.status = 'active' and r.last_event_at <= v_at;
    else
      insert into public.learning_review_items as r
        (user_id, exercise_id, lesson_id, status, wrong_count, first_wrong_at, last_wrong_at,
         last_wrong_session_id, last_wrong_answer, last_event_at)
      values
        (v_user, new.exercise_id, v_lesson, 'active', 1, v_at, v_at, new.session_id,
         jsonb_build_object('selected_option_id', new.selected_option_id, 'answer', coalesce(new.answer_data, '{}'::jsonb)), v_at)
      on conflict (user_id, exercise_id) do update set
        wrong_count = r.wrong_count + 1,
        lesson_id = excluded.lesson_id,
        first_wrong_at = least(r.first_wrong_at, excluded.first_wrong_at),
        last_wrong_at = greatest(r.last_wrong_at, excluded.last_wrong_at),
        last_wrong_session_id = case when excluded.last_event_at >= r.last_event_at then excluded.last_wrong_session_id else r.last_wrong_session_id end,
        last_wrong_answer = case when excluded.last_event_at >= r.last_event_at then excluded.last_wrong_answer else r.last_wrong_answer end,
        status = case when excluded.last_event_at >= r.last_event_at then 'active' else r.status end,
        resolved_at = case when excluded.last_event_at >= r.last_event_at then null else r.resolved_at end,
        resolved_session_id = case when excluded.last_event_at >= r.last_event_at then null else r.resolved_session_id end,
        last_event_at = greatest(r.last_event_at, excluded.last_event_at);
    end if;
  exception when others then
    raise warning 'track_review_item failed: %', sqlstate;
  end;
  return new;
end;
$$;

revoke all on function public.track_review_item() from public, anon, authenticated;

drop trigger if exists exercise_attempts_review on public.exercise_attempts;
create trigger exercise_attempts_review
  after insert on public.exercise_attempts
  for each row execute function public.track_review_item();

with x as (
  select s.user_id, a.id, a.exercise_id, s.lesson_id, a.is_correct, a.attempted_at, a.session_id, a.selected_option_id, a.answer_data
    from public.exercise_attempts a
    join public.lesson_sessions s on s.id = a.session_id
    join public.lessons l on l.id = s.lesson_id
   where l.lesson_type = 'quiz' and a.is_correct is not null
), w as (
  select distinct on (user_id, exercise_id) user_id, exercise_id, lesson_id, attempted_at as last_wrong_at,
         session_id, selected_option_id, answer_data
    from x where not is_correct
   order by user_id, exercise_id, attempted_at desc, id desc
), agg as (
  select user_id, exercise_id, count(*) filter (where not is_correct) as wrong_count,
         min(attempted_at) filter (where not is_correct) as first_wrong_at, max(attempted_at) as last_event_at
    from x group by user_id, exercise_id
), fixed as (
  select distinct on (x.user_id, x.exercise_id) x.user_id, x.exercise_id, x.attempted_at, x.session_id
    from x join w on w.user_id = x.user_id and w.exercise_id = x.exercise_id
   where x.is_correct and x.attempted_at > w.last_wrong_at
   order by x.user_id, x.exercise_id, x.attempted_at, x.id
)
insert into public.learning_review_items
  (user_id, exercise_id, lesson_id, status, wrong_count, first_wrong_at, last_wrong_at, last_wrong_session_id,
   last_wrong_answer, resolved_at, resolved_session_id, last_event_at)
select w.user_id, w.exercise_id, w.lesson_id,
       case when f.user_id is null then 'active' else 'resolved' end,
       agg.wrong_count, agg.first_wrong_at, w.last_wrong_at, w.session_id,
       jsonb_build_object('selected_option_id', w.selected_option_id, 'answer', coalesce(w.answer_data, '{}'::jsonb)),
       f.attempted_at, f.session_id, greatest(agg.last_event_at, w.last_wrong_at)
  from w
  join agg on agg.user_id = w.user_id and agg.exercise_id = w.exercise_id
  left join fixed f on f.user_id = w.user_id and f.exercise_id = w.exercise_id
on conflict (user_id, exercise_id) do nothing;

create or replace function public.learning_answer_summary(p_exercise_id uuid, p_option_id uuid, p_answer jsonb)
returns jsonb
language sql
stable
security invoker
set search_path = ''
as $$
  with e as (
    select e.id, e.type, e.prompt, e.recognition_model_key, e.expected_label, s.label as sign_label,
           coalesce(e.content->>'answer_format', case when e.type = 'matching' then 'match' when e.type = 'multiple_choice' then 'sign' else 'number' end) as answer_format,
           (select o.option_text from public.exercise_options o where o.exercise_id = e.id and o.is_correct order by o.sort_order limit 1) as correct_text
      from public.exercises e left join public.signs s on s.id = e.sign_id
     where e.id = p_exercise_id
  ), k as (
    select e.*,
           case when e.recognition_model_key is not null then 'camera'
                when e.type = 'matching' then 'matching'
                when e.answer_format = 'sign' then 'sign_choice'
                else 'identify' end as kind
      from e
  )
  select jsonb_build_object(
    'kind', k.kind,
    'type', k.type,
    'answer_format', k.answer_format,
    'prompt', k.prompt,
    'sign_label', k.sign_label,
    'expected_label', k.expected_label,
    'correct_text', case when k.kind = 'camera' then k.expected_label else k.correct_text end,
    'chosen_text', case when k.kind = 'camera' then nullif(coalesce(p_answer, '{}'::jsonb)->>'label', '')
                        when p_option_id is null then null
                        else (select o.option_text from public.exercise_options o where o.id = p_option_id) end,
    'skipped', coalesce(p_answer->>'result', '') = 'skipped',
    'demo_sign', case k.kind when 'camera' then k.expected_label
                             when 'sign_choice' then coalesce(k.correct_text, k.sign_label)
                             when 'identify' then coalesce(k.sign_label, k.correct_text)
                             else null end,
    'wrong_pairs', case when k.kind <> 'matching' then '[]'::jsonb else coalesce((
      select jsonb_agg(distinct jsonb_build_object('item', o.option_text, 'correct_sign', o.match_key, 'chosen_sign', p.sign))
        from (select a->>'option_id' as option_id, a->>'sign' as sign
                from jsonb_array_elements(coalesce(p_answer->'attempts', '[]'::jsonb) || coalesce(p_answer->'final', '[]'::jsonb)) a
               where jsonb_typeof(a) = 'object'
                 and coalesce(a->>'option_id', '') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$') p
        join public.exercise_options o on o.id = p.option_id::uuid and o.exercise_id = k.id
       where o.match_key is distinct from p.sign), '[]'::jsonb) end)
  from k;
$$;

create or replace function public.get_learning_details()
returns jsonb
language sql
stable
security invoker
set search_path = ''
as $$
  with me as (select auth.uid() as uid),
  graded as (
    select e.lesson_id, count(*)::int as n from public.exercises e
     where e.recognition_model_key is not null or exists (select 1 from public.exercise_options o where o.exercise_id = e.id)
     group by e.lesson_id
  ),
  sessions as (
    select s.* from public.lesson_sessions s, me
     where s.user_id = me.uid and s.status in ('completed', 'failed') and s.completed_at is not null
  ),
  ranked as (
    select s.*, row_number() over (partition by s.lesson_id order by s.completed_at desc, s.id desc) as rn from sessions s
  ),
  history as (
    select r.lesson_id, jsonb_agg(jsonb_build_object(
             'session_id', r.id, 'status', r.status, 'score', coalesce(r.score, 0), 'correct', r.correct_answers,
             'answered', r.total_answers, 'mistakes', r.mistakes_used, 'xp', r.xp_earned, 'completed_at', r.completed_at)
           order by r.completed_at desc, r.id desc) as list
      from ranked r where r.rn <= 20 group by r.lesson_id
  ),
  counts as (
    select s.lesson_id, count(*)::int as total, count(*) filter (where s.status = 'completed')::int as passed,
           max(s.score) as best_score, min(s.mistakes_used) filter (where s.status = 'completed') as fewest_mistakes
      from sessions s group by s.lesson_id
  ),
  review as (
    select r.lesson_id, count(*) filter (where r.status = 'active')::int as active,
           count(*) filter (where r.status = 'resolved')::int as resolved
      from public.learning_review_items r, me where r.user_id = me.uid group by r.lesson_id
  ),
  lesson_rows as (
    select l.unit_id, l.sort_order, l.id, jsonb_build_object(
             'id', l.id, 'title', l.title, 'description', l.description, 'lesson_type', l.lesson_type,
             'sort_order', l.sort_order, 'xp_reward', l.xp_reward, 'max_mistakes', l.max_mistakes,
             'passing_score', l.passing_score, 'graded', coalesce(g.n, 0),
             'status', p.status, 'best_score', coalesce(p.best_score, -1), 'progress_attempts', coalesce(p.attempts_count, 0),
             'first_completed_at', p.first_completed_at, 'last_played_at', p.last_played_at,
             'attempts_total', coalesce(c.total, 0), 'attempts_passed', coalesce(c.passed, 0),
             'best_attempt_score', coalesce(c.best_score, -1), 'fewest_mistakes', coalesce(c.fewest_mistakes, -1),
             'active_mistakes', coalesce(rv.active, 0), 'resolved_mistakes', coalesce(rv.resolved, 0),
             'attempts', coalesce(h.list, '[]'::jsonb)) as body
      from public.lessons l
      join public.units u on u.id = l.unit_id and u.is_published
      cross join me
      left join graded g on g.lesson_id = l.id
      left join public.user_progress p on p.lesson_id = l.id and p.user_id = me.uid
      left join counts c on c.lesson_id = l.id
      left join review rv on rv.lesson_id = l.id
      left join history h on h.lesson_id = l.id
     where l.is_published
  )
  select jsonb_build_object(
    'units', coalesce((
      select jsonb_agg(jsonb_build_object(
               'id', u.id, 'title', u.title, 'description', u.description, 'sort_order', u.sort_order,
               'lessons', coalesce((select jsonb_agg(lr.body order by lr.sort_order, lr.id) from lesson_rows lr where lr.unit_id = u.id), '[]'::jsonb))
             order by u.sort_order, u.id)
        from public.units u where u.is_published), '[]'::jsonb),
    'xp_total', (select coalesce(sum(x.amount), 0) from public.xp_transactions x, me where x.user_id = me.uid),
    'active_mistakes', (select count(*) from public.learning_review_items r, me where r.user_id = me.uid and r.status = 'active'),
    'resolved_mistakes', (select count(*) from public.learning_review_items r, me where r.user_id = me.uid and r.status = 'resolved')
  );
$$;

create or replace function public.get_review_mistakes(p_include_resolved boolean default false)
returns jsonb
language sql
stable
security invoker
set search_path = ''
as $$
  select coalesce(jsonb_agg(item order by sort_status, last_wrong_at desc), '[]'::jsonb)
    from (
      select case r.status when 'active' then 0 else 1 end as sort_status, r.last_wrong_at,
             jsonb_build_object(
               'exercise_id', r.exercise_id, 'lesson_id', r.lesson_id, 'lesson_title', l.title,
               'unit_id', u.id, 'unit_title', u.title, 'status', r.status, 'wrong_count', r.wrong_count,
               'first_wrong_at', r.first_wrong_at, 'last_wrong_at', r.last_wrong_at, 'resolved_at', r.resolved_at,
               'summary', public.learning_answer_summary(r.exercise_id,
                 case when coalesce(r.last_wrong_answer->>'selected_option_id', '') ~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$'
                      then (r.last_wrong_answer->>'selected_option_id')::uuid end,
                 r.last_wrong_answer->'answer')) as item
        from public.learning_review_items r
        join public.lessons l on l.id = r.lesson_id
        join public.units u on u.id = l.unit_id
       where r.user_id = (select auth.uid()) and (r.status = 'active' or coalesce(p_include_resolved, false))
       order by sort_status, r.last_wrong_at desc
       limit 300
    ) t;
$$;

create or replace function public.get_attempt_answers(p_session_id uuid)
returns jsonb
language sql
stable
security invoker
set search_path = ''
as $$
  select coalesce(jsonb_agg(jsonb_build_object(
           'exercise_id', a.exercise_id, 'sort_order', e.sort_order, 'is_correct', a.is_correct,
           'review_status', r.status,
           'summary', public.learning_answer_summary(a.exercise_id, a.selected_option_id, a.answer_data))
         order by e.sort_order, a.attempted_at, a.id), '[]'::jsonb)
    from public.lesson_sessions s
    join public.exercise_attempts a on a.session_id = s.id
    join public.exercises e on e.id = a.exercise_id
    left join public.learning_review_items r on r.user_id = s.user_id and r.exercise_id = a.exercise_id
   where s.id = p_session_id and s.user_id = (select auth.uid());
$$;

create or replace function public.submit_lesson_attempt(p_lesson_id text, p_answers jsonb, p_attempt_key text)
returns jsonb
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_user uuid := auth.uid();
  v_key uuid;
  v_previous jsonb;
  v_result jsonb;
begin
  if v_user is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if coalesce(p_attempt_key, '') !~ '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$' then
    raise exception 'invalid_attempt_key' using errcode = '22023';
  end if;
  v_key := p_attempt_key::uuid;
  perform pg_advisory_xact_lock(hashtextextended(v_user::text || ':attempt:' || v_key::text, 0));

  select k.result into v_previous from public.lesson_submission_keys k where k.user_id = v_user and k.attempt_key = v_key;
  if found then return v_previous || jsonb_build_object('replayed', true); end if;

  v_result := public.submit_lesson(p_lesson_id, p_answers);
  insert into public.lesson_submission_keys (user_id, attempt_key, session_id, result)
  values (v_user, v_key, (v_result->>'session_id')::uuid, v_result);
  return v_result;
end;
$$;

revoke all on function public.learning_answer_summary(uuid, uuid, jsonb) from public, anon;
revoke all on function public.get_learning_details() from public, anon;
revoke all on function public.get_review_mistakes(boolean) from public, anon;
revoke all on function public.get_attempt_answers(uuid) from public, anon;
revoke all on function public.submit_lesson_attempt(text, jsonb, text) from public, anon;
grant execute on function public.learning_answer_summary(uuid, uuid, jsonb) to authenticated;
grant execute on function public.get_learning_details() to authenticated;
grant execute on function public.get_review_mistakes(boolean) to authenticated;
grant execute on function public.get_attempt_answers(uuid) to authenticated;
grant execute on function public.submit_lesson_attempt(text, jsonb, text) to authenticated;
