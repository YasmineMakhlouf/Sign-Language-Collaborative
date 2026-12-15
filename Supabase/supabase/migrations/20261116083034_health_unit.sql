-- Health unit (Unit 3): Cough, Fever, Oxygen, Pain - two learning levels and a final quiz, like Numbers / Letters.
-- Additive and idempotent: every insert is "on conflict do nothing"; no existing row is updated or deleted.
-- Stable ids: md5('sawtak-health:<kind>:...')::uuid.
--
--  * recognition_models: health_v1_handshape 1.0.0 (classes = the model's own: Cough, Fever, Oxygen, Pain). The app
--    package is deploy/health_v1_handshape_position_preview/1.0.0 (hand shape + face position preview rule).
--  * Levels 1-2: lesson_type 'learn' (no hearts, no passing score), one guided_sign per sign with the Health model and
--    its own label - exactly the Numbers / Letters learning levels. Level 1: Cough, Fever. Level 2: Oxygen, Pain.
--  * Level 3: 'Health Final Quiz' - 10 questions, 3 hearts, pass 70 % (same conventions as the other final quizzes):
--    4 camera (every sign), 2 identification, 2 multiple choice, 2 matching (all four signs each).
--  * Badges health_explorer (Level 1) and health_master (final quiz), like letter_explorer / alphabet_master.
-- Unlocking, XP (10 once per lesson), streaks and achievements need no change: submit_lesson and the achievement
-- trigger are generic (unit order 1 -> 2 -> 3, the previous published lesson must be completed).

do $$
begin
  if exists (select 1 from public.units where sort_order = 3 and id <> md5('sawtak-health:unit')::uuid) then
    raise exception 'units.sort_order 3 is already used by another unit';
  end if;
  if exists (select 1 from public.recognition_models where key = 'health_v1_handshape'
               and (version <> '1.0.0' or classes <> array['Cough','Fever','Oxygen','Pain']::text[])) then
    raise exception 'recognition_models already has a different health_v1_handshape';
  end if;
end $$;

insert into public.recognition_models (key, version, classes, is_active, description) values
  ('health_v1_handshape', '1.0.0', array['Cough','Fever','Oxygen','Pain']::text[], true,
   'Health signs: MLP 87-128-128-4 hand-shape model (runs/final/health_v1_handshape/model.pt) + face-position preview rule '
   '(Cough = mouth, Fever = forehead, palm or back of the hand, Oxygen = mouth and nose, Pain = anywhere). '
   'Package health_v1_handshape_position_preview 1.0.0.')
on conflict (key) do nothing;

insert into public.units (id, title, description, sort_order, is_published) values
  (md5('sawtak-health:unit')::uuid, 'Health', 'Health signs in Lebanese Sign Language: Cough, Fever, Oxygen and Pain in two levels and a final quiz.', 3, true)
on conflict (id) do nothing;

insert into public.signs (label, description) values
  ('Cough', 'Cough'), ('Fever', 'Fever'), ('Oxygen', 'Oxygen'), ('Pain', 'Pain')
on conflict (label) do nothing;

insert into public.lessons (id, unit_id, title, description, sort_order, lesson_type, xp_reward, max_mistakes, passing_score, is_published)
select md5('sawtak-health:lesson:' || v.n)::uuid, md5('sawtak-health:unit')::uuid, v.title, v.description, v.n, v.lesson_type, 10, v.hearts, v.pass, true
from (values
  (1, 'Health Level 1', 'Cough, Fever', 'learn', 0, 0),
  (2, 'Health Level 2', 'Oxygen, Pain', 'learn', 0, 0),
  (3, 'Health Final Quiz', 'All 4 Health signs', 'quiz', 3, 70)
) as v(n, title, description, lesson_type, hearts, pass)
on conflict (id) do nothing;

-- Exercises: (lesson, order, type, prompt, sign, content, camera). Camera rows (guided_sign in the learning levels,
-- sign_practice in the quiz) name the Health model and expect their own sign.
insert into public.exercises (id, lesson_id, sort_order, type, prompt, instructions, sign_id, content, recognition_model_key, expected_label)
select md5('sawtak-health:exercise:' || v.lesson || ':' || v.n)::uuid, md5('sawtak-health:lesson:' || v.lesson)::uuid, v.n, v.type,
       v.prompt, null, s.id, v.content::jsonb,
       case when v.camera then 'health_v1_handshape' end, case when v.camera then v.sign end
from (values
  (1, 1, 'guided_sign', 'Watch the sign for Cough, then repeat it.', 'Cough', '{}', true),
  (1, 2, 'guided_sign', 'Watch the sign for Fever, then repeat it.', 'Fever', '{}', true),
  (2, 1, 'guided_sign', 'Watch the sign for Oxygen, then repeat it.', 'Oxygen', '{}', true),
  (2, 2, 'guided_sign', 'Watch the sign for Pain, then repeat it.', 'Pain', '{}', true),
  (3, 1, 'sign_practice', 'Sign Fever', 'Fever', '{}', true),
  (3, 2, 'sign_practice', 'Sign Cough', 'Cough', '{}', true),
  (3, 3, 'sign_practice', 'Sign Pain', 'Pain', '{}', true),
  (3, 4, 'sign_practice', 'Sign Oxygen', 'Oxygen', '{}', true),
  (3, 5, 'identification', 'Which word is Sima signing?', 'Oxygen', '{"answer_format":"word"}', false),
  (3, 6, 'identification', 'Which word is Sima signing?', 'Fever', '{"answer_format":"word"}', false),
  (3, 7, 'multiple_choice', 'Which sign means Pain?', 'Pain', '{"answer_format":"sign"}', false),
  (3, 8, 'multiple_choice', 'Which sign means Cough?', 'Cough', '{"answer_format":"sign"}', false),
  (3, 9, 'matching', 'Match each word to its sign.', null, '{"answer_format":"match"}', false),
  (3, 10, 'matching', 'Match each word to its sign.', null, '{"answer_format":"match"}', false)
) as v(lesson, n, type, prompt, sign, content, camera)
left join public.signs s on s.label = v.sign
on conflict (id) do nothing;

-- Options: identification and matching show the word; multiple choice stores the sign Sima shows on the tile
-- (never displayed as text); matching: option_text = word, match_key = sign.
insert into public.exercise_options (id, exercise_id, sort_order, option_text, is_correct, match_key)
select md5('sawtak-health:option:3:' || v.ex || ':' || v.n)::uuid, md5('sawtak-health:exercise:3:' || v.ex)::uuid,
       v.n, v.text, v.correct, v.match_key
from (values
  (5, 1, 'Pain', false, null::text), (5, 2, 'Oxygen', true, null), (5, 3, 'Cough', false, null), (5, 4, 'Fever', false, null),
  (6, 1, 'Cough', false, null), (6, 2, 'Pain', false, null), (6, 3, 'Fever', true, null), (6, 4, 'Oxygen', false, null),
  (7, 1, 'Oxygen', false, null), (7, 2, 'Fever', false, null), (7, 3, 'Cough', false, null), (7, 4, 'Pain', true, null),
  (8, 1, 'Fever', false, null), (8, 2, 'Cough', true, null), (8, 3, 'Pain', false, null), (8, 4, 'Oxygen', false, null),
  (9, 1, 'Fever', true, 'Fever'), (9, 2, 'Pain', true, 'Pain'), (9, 3, 'Cough', true, 'Cough'), (9, 4, 'Oxygen', true, 'Oxygen'),
  (10, 1, 'Oxygen', true, 'Oxygen'), (10, 2, 'Cough', true, 'Cough'), (10, 3, 'Fever', true, 'Fever'), (10, 4, 'Pain', true, 'Pain')
) as v(ex, n, text, correct, match_key)
on conflict (id) do nothing;

insert into public.badges (code, title, description, icon_path, xp_reward, sort_order, criteria, is_active) values
  ('health_explorer', 'Health Explorer', 'Complete Health Level 1.', 'book', 15, 27,
   jsonb_build_object('metric', 'lesson_completed', 'target', 1, 'lesson_id', md5('sawtak-health:lesson:1')::uuid::text), true),
  ('health_master', 'Health Master', 'Pass the Health Final Quiz.', 'trophy', 30, 37,
   jsonb_build_object('metric', 'lesson_completed', 'target', 1, 'lesson_id', md5('sawtak-health:lesson:3')::uuid::text), true)
on conflict (code) do nothing;

do $$
declare
  v_bad int;
begin
  if (select count(*) from public.lessons where unit_id = md5('sawtak-health:unit')::uuid and is_published) <> 3 then
    raise exception 'Health should have 3 published lessons';
  end if;
  if (select count(*) from public.exercises e where e.lesson_id in (md5('sawtak-health:lesson:1')::uuid, md5('sawtak-health:lesson:2')::uuid)
        and e.type = 'guided_sign' and e.recognition_model_key = 'health_v1_handshape' and e.expected_label is not null) <> 4 then
    raise exception 'Health learning levels should have 4 guided signs with the Health model';
  end if;
  if (select count(*) from public.exercises where lesson_id = md5('sawtak-health:lesson:3')::uuid) <> 10 then
    raise exception 'Health Final Quiz should have 10 questions';
  end if;
  select count(*) into v_bad from public.exercises e
   where e.lesson_id in (select id from public.lessons where unit_id = md5('sawtak-health:unit')::uuid)
     and ((e.type in ('guided_sign', 'sign_practice') and (e.sign_id is null or e.expected_label is distinct from (select label from public.signs where id = e.sign_id)))
       or (e.type in ('identification', 'multiple_choice') and (select count(*) filter (where o.is_correct) from public.exercise_options o where o.exercise_id = e.id) <> 1)
       or (e.type = 'matching' and (select count(*) from public.exercise_options o where o.exercise_id = e.id and o.match_key = o.option_text) <> 4));
  if v_bad > 0 then raise exception 'Health exercises are inconsistent (% rows)', v_bad; end if;
end $$;
