-- Health unit: ONE learning lesson ("Health Signs": Cough, Fever, Oxygen, Pain) + the Health Final Quiz.
-- Incremental (20261116083034_health_unit is not modified). Nothing is deleted:
--  * Health Level 1 becomes "Health Signs" and receives Level 2's two guided signs (Oxygen, Pain), MOVED with their
--    ids unchanged (no duplicates) - the same way earlier units moved exercises between lessons;
--  * Health Level 2 is kept but UNPUBLISHED and retitled (sort_order 100, like the other units' banks), so it can no
--    longer appear on the roadmap, be unlocked or be submitted; its row stays for history;
--  * unlocking is generic (previous PUBLISHED lesson), so the quiz now unlocks after Health Signs;
--  * progress hand-over (checked before applying: no Health progress, sessions, XP or badges existed): anyone who had
--    completed Level 2 also gets Health Signs marked completed (insert only, never downgraded; no XP is created).
-- The final quiz (10 questions, 3 hearts, pass 70, 10 XP) and the Health model are unchanged.

do $$
begin
  if not exists (select 1 from public.lessons where id = md5('sawtak-health:lesson:1')::uuid)
     or not exists (select 1 from public.lessons where id = md5('sawtak-health:lesson:2')::uuid) then
    raise exception 'Health lessons from migration health_unit not found';
  end if;
end $$;

-- 1. The surviving learning lesson
update public.lessons
   set title = 'Health Signs', description = 'Cough, Fever, Oxygen, Pain', updated_at = now()
 where id = md5('sawtak-health:lesson:1')::uuid;

-- 2. Oxygen and Pain move into it (orders 3 and 4); ids, signs, model and labels unchanged
update public.exercises e
   set lesson_id = md5('sawtak-health:lesson:1')::uuid, sort_order = 2 + e.sort_order, updated_at = now()
 where e.lesson_id = md5('sawtak-health:lesson:2')::uuid and e.type = 'guided_sign';

-- 3. The old second level: unpublished, out of the way, kept
update public.lessons
   set is_published = false, sort_order = 100, title = 'Health Level 2 (retired)',
       description = 'Unpublished: its signs (Oxygen, Pain) are now in Health Signs.', updated_at = now()
 where id = md5('sawtak-health:lesson:2')::uuid;

-- 4. Quiz keeps its place right after the learning lesson
update public.lessons set sort_order = 2, updated_at = now()
 where id = md5('sawtak-health:lesson:3')::uuid and sort_order <> 2;

-- 5. Progress hand-over (insert only)
insert into public.user_progress (user_id, lesson_id, status, best_score, attempts_count, first_completed_at, last_played_at)
select p.user_id, md5('sawtak-health:lesson:1')::uuid, 'completed', p.best_score, 0, p.first_completed_at, p.last_played_at
  from public.user_progress p
 where p.lesson_id = md5('sawtak-health:lesson:2')::uuid and p.status = 'completed'
on conflict (user_id, lesson_id) do update set status = 'completed',
  first_completed_at = coalesce(public.user_progress.first_completed_at, excluded.first_completed_at);

update public.units
   set description = 'Health signs in Lebanese Sign Language: Cough, Fever, Oxygen and Pain in one lesson and a final quiz.', updated_at = now()
 where id = md5('sawtak-health:unit')::uuid;

do $$
begin
  if (select count(*) from public.lessons where unit_id = md5('sawtak-health:unit')::uuid and is_published) <> 2 then
    raise exception 'Health should have exactly 2 published lessons';
  end if;
  if (select string_agg(e.expected_label, ',' order by e.sort_order) from public.exercises e
       where e.lesson_id = md5('sawtak-health:lesson:1')::uuid and e.type = 'guided_sign'
         and e.recognition_model_key = 'health_v1_handshape') is distinct from 'Cough,Fever,Oxygen,Pain' then
    raise exception 'Health Signs should teach Cough, Fever, Oxygen, Pain';
  end if;
  if exists (select 1 from public.exercises where lesson_id = md5('sawtak-health:lesson:2')::uuid) then
    raise exception 'the retired Health Level 2 should have no exercises left';
  end if;
  if (select count(*) from public.exercises where lesson_id = md5('sawtak-health:lesson:3')::uuid) <> 10 then
    raise exception 'Health Final Quiz should still have 10 questions';
  end if;
end $$;
