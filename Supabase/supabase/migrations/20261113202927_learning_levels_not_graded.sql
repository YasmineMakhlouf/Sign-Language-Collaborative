-- Learning levels are not graded; only final quizzes use hearts and a passing score.
--  * Letters Levels 1-6 (lesson_type 'practice'): no hearts (max_mistakes 0), no passing score (0). submit_lesson then
--    completes the level once every practice activity is answered (XP once, next level unlocked), with no failure state.
--  * Numbers Levels 1-2 ('learn') already have max_mistakes 0 / passing_score 0 (unchanged).
--  * Final quizzes (Numbers Quiz, Letters Final Quiz): 3 hearts and a 70 % passing score. The Numbers Quiz moves from
--    86.67 to 70; with 3 hearts the attempt still ends at the 3rd mistake, so the same answers pass or fail as before.
--  * A constraint keeps hearts and passing scores on quizzes only.
-- Only these lesson rows change; no progress, sessions, XP or achievements are touched.

update public.lessons
   set max_mistakes = 0, passing_score = 0, updated_at = now()
 where id in (select md5('sawtak-letters:lesson:' || n)::uuid from generate_series(1, 6) n)
   and lesson_type = 'practice';

update public.lessons l
   set passing_score = 70, updated_at = now()
  from public.units u
 where u.id = l.unit_id and u.title = 'Numbers' and l.lesson_type = 'quiz' and l.is_published and l.passing_score <> 70;

alter table public.lessons
  add constraint lessons_only_quizzes_are_graded
  check (lesson_type = 'quiz' or (max_mistakes = 0 and passing_score = 0));

comment on column public.lessons.lesson_type is
  'learn = guided signs on the lesson screen; practice = learn cards + ungraded practice on the quiz screen; '
  'quiz = graded final quiz (hearts = max_mistakes, passing_score). Only quizzes may have hearts or a passing score.';
