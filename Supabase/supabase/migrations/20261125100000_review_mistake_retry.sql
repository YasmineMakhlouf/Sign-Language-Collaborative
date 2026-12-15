-- Retry a single reviewed mistake: graded on the server like submit_lesson, logged in its own table,
-- and resolves only that user's review item. Additive only: no quiz session, score, heart, XP or attempt row changes.

create table if not exists public.learning_review_retries (
  id bigint generated always as identity primary key,
  user_id uuid not null references auth.users(id) on delete cascade,
  exercise_id uuid not null references public.exercises(id) on delete cascade,
  retry_key uuid not null,
  is_correct boolean not null,
  resolved boolean not null default false,
  answer_data jsonb not null default '{}'::jsonb,
  attempted_at timestamptz not null default now(),
  constraint learning_review_retries_key unique (user_id, retry_key)
);

create index if not exists idx_review_retries_user_exercise on public.learning_review_retries (user_id, exercise_id, attempted_at desc);

alter table public.learning_review_retries enable row level security;
drop policy if exists review_retries_read_self on public.learning_review_retries;
create policy review_retries_read_self on public.learning_review_retries
  for select to authenticated using (user_id = (select auth.uid()));
revoke all on table public.learning_review_retries from public, anon, authenticated;
grant select on table public.learning_review_retries to authenticated;
grant all on table public.learning_review_retries to service_role;

create or replace function public.retry_review_mistake(p_exercise_id text, p_answer jsonb, p_retry_key text)
returns jsonb
language plpgsql
security definer
set search_path = ''
as $$
declare
  c_uuid constant text := '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$';
  v_user uuid := auth.uid();
  v_exid uuid;
  v_key uuid;
  v_previous public.learning_review_retries%rowtype;
  v_status text;
  v_type text;
  v_model text;
  v_expected text;
  v_has_options boolean;
  v_option uuid;
  v_opt_count int;
  v_ok boolean := false;
  v_resolved boolean := false;
  v_at timestamptz := now();
begin
  if v_user is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if coalesce(p_exercise_id, '') !~ c_uuid then raise exception 'invalid_exercise_id' using errcode = '22023'; end if;
  if coalesce(p_retry_key, '') !~ c_uuid then raise exception 'invalid_retry_key' using errcode = '22023'; end if;
  if p_answer is null or jsonb_typeof(p_answer) <> 'object' then raise exception 'invalid_answer' using errcode = '22023'; end if;
  v_exid := p_exercise_id::uuid;
  v_key := p_retry_key::uuid;

  perform pg_advisory_xact_lock(hashtextextended(v_user::text || ':review:' || v_exid::text, 0));

  select * into v_previous from public.learning_review_retries r where r.user_id = v_user and r.retry_key = v_key;
  if found then
    select r.status into v_status from public.learning_review_items r where r.user_id = v_user and r.exercise_id = v_previous.exercise_id;
    return jsonb_build_object('exercise_id', v_previous.exercise_id, 'is_correct', v_previous.is_correct,
                              'resolved', v_previous.resolved, 'status', coalesce(v_status, 'missing'), 'replayed', true);
  end if;

  select r.status into v_status from public.learning_review_items r where r.user_id = v_user and r.exercise_id = v_exid for update;
  if not found then raise exception 'mistake_not_found' using errcode = 'P0002'; end if;

  if (select count(*) from public.learning_review_retries r where r.user_id = v_user and r.attempted_at > v_at - interval '1 minute') >= 30 then
    raise exception 'too_many_retries' using errcode = 'P0001';
  end if;

  select e.type, e.recognition_model_key, e.expected_label,
         exists (select 1 from public.exercise_options o where o.exercise_id = e.id)
    into v_type, v_model, v_expected, v_has_options
    from public.exercises e where e.id = v_exid;
  if not found then raise exception 'mistake_not_found' using errcode = 'P0002'; end if;

  if v_model is not null then
    if p_answer->>'result' = 'skipped' then
      v_ok := false;
    elsif p_answer->>'result' = 'recognized' then
      v_ok := p_answer->>'model_key' = v_model
          and p_answer->>'model_version' = (select m.version from public.recognition_models m where m.key = v_model and m.is_active)
          and p_answer->>'label' = v_expected
          and jsonb_typeof(p_answer->'confidence') = 'number'
          and (p_answer->>'confidence')::numeric between 0.6 and 1;
    else
      raise exception 'invalid_camera_answer' using errcode = '22023';
    end if;

  elsif v_type = 'matching' then
    if jsonb_typeof(coalesce(p_answer->'attempts', '[]'::jsonb)) <> 'array' or jsonb_typeof(coalesce(p_answer->'final', '[]'::jsonb)) <> 'array'
       or exists (select 1 from jsonb_array_elements(coalesce(p_answer->'attempts','[]'::jsonb) || coalesce(p_answer->'final','[]'::jsonb)) a
                   where jsonb_typeof(a) <> 'object' or coalesce(a->>'option_id','') !~ c_uuid
                      or not exists (select 1 from public.exercise_options o where o.id = (a->>'option_id')::uuid and o.exercise_id = v_exid)) then
      raise exception 'invalid_matching_answer' using errcode = '22023';
    end if;
    select count(*) into v_opt_count from public.exercise_options o where o.exercise_id = v_exid;
    v_ok := not exists (select 1 from jsonb_array_elements(coalesce(p_answer->'attempts','[]'::jsonb)) a
                          join public.exercise_options o on o.id = (a->>'option_id')::uuid
                         where o.match_key is distinct from a->>'sign')
        and jsonb_array_length(coalesce(p_answer->'final','[]'::jsonb)) = v_opt_count
        and (select count(distinct o.id) from jsonb_array_elements(coalesce(p_answer->'final','[]'::jsonb)) a
               join public.exercise_options o on o.id = (a->>'option_id')::uuid
              where o.match_key = a->>'sign') = v_opt_count;

  elsif v_has_options then
    if coalesce(p_answer->>'option_id', '') !~ c_uuid then raise exception 'invalid_option' using errcode = '22023'; end if;
    v_option := (p_answer->>'option_id')::uuid;
    select o.is_correct into v_ok from public.exercise_options o where o.id = v_option and o.exercise_id = v_exid;
    if not found then raise exception 'invalid_option' using errcode = '22023'; end if;
    v_ok := coalesce(v_ok, false);

  else
    raise exception 'exercise_not_graded' using errcode = '22023';
  end if;

  if v_ok and v_status = 'active' then
    update public.learning_review_items r
       set status = 'resolved', resolved_at = v_at, resolved_session_id = null, last_event_at = greatest(r.last_event_at, v_at)
     where r.user_id = v_user and r.exercise_id = v_exid and r.status = 'active';
    v_resolved := found;
    if v_resolved then v_status := 'resolved'; end if;
  end if;

  insert into public.learning_review_retries (user_id, exercise_id, retry_key, is_correct, resolved, answer_data, attempted_at)
  values (v_user, v_exid, v_key, v_ok, v_resolved, p_answer, v_at);

  return jsonb_build_object('exercise_id', v_exid, 'is_correct', v_ok, 'resolved', v_resolved, 'status', v_status, 'replayed', false);
end;
$$;

revoke all on function public.retry_review_mistake(text, jsonb, text) from public, anon;
grant execute on function public.retry_review_mistake(text, jsonb, text) to authenticated;
