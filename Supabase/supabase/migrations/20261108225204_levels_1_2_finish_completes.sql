-- Levels 1-2 (Numbers 0-5, Numbers 6-10) are teaching lessons: finishing them completes them (approved 2026-11-09).
-- No hearts (max_mistakes 0 = no limit) and passing_score 0. Camera practice stays optional; a recognized sign is still
-- recorded as correct. The Numbers Quiz keeps 3 hearts / 90 %. Lesson-order validation in submit_lesson is unchanged.
do $$
begin
  if (select count(*) from public.lessons l join public.units u on u.id = l.unit_id
       where u.title = 'Numbers' and l.title in ('Numbers 0–5', 'Numbers 6–10') and l.lesson_type = 'learn'
         and l.max_mistakes = 3 and l.passing_score = 70) <> 2 then
    raise exception 'Levels 1-2 are not in the expected state (learn, 3 hearts, 70). Nothing was changed.';
  end if;
end $$;

update public.lessons l set max_mistakes = 0, passing_score = 0
  from public.units u
 where u.id = l.unit_id and u.title = 'Numbers' and l.title in ('Numbers 0–5', 'Numbers 6–10');
