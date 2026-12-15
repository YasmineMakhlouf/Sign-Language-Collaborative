-- Correct the aleff mapping: the sign `aleff` (model class "aleff", Sima's Letter_aleff clip) is the letter ا (plain
-- alef, U+0627), NOT أ (alef with hamza above, U+0623), which has a different Lebanese sign that the model doesn't know.
-- Only the displayed Arabic changes: identifiers, labels, model classes, expected labels, match keys, ids and progress
-- are untouched. Scope: the Letters unit and the aleff sign only.

update public.signs set description = 'ا', updated_at = now() where label = 'aleff' and description = 'أ';

update public.lessons set description = replace(description, 'أ', 'ا'), updated_at = now()
 where unit_id = md5('sawtak-letters:unit')::uuid and description like '%أ%';

update public.exercises e set prompt = replace(e.prompt, 'أ', 'ا'), updated_at = now()
  from public.lessons l
 where l.id = e.lesson_id and l.unit_id = md5('sawtak-letters:unit')::uuid and e.prompt like '%أ%';

-- Answer options that show the letter: identification answers and matching letters. Only where the option is the
-- aleff letter itself (matching: match_key 'aleff'; identification: the whole text is أ).
update public.exercise_options o set option_text = 'ا'
  from public.exercises e join public.lessons l on l.id = e.lesson_id
 where o.exercise_id = e.id and l.unit_id = md5('sawtak-letters:unit')::uuid and o.option_text = 'أ';

do $$
begin
  if exists (select 1 from public.exercise_options o join public.exercises e on e.id = o.exercise_id join public.lessons l on l.id = e.lesson_id
              where l.unit_id = md5('sawtak-letters:unit')::uuid and o.option_text like '%أ%')
     or exists (select 1 from public.exercises e join public.lessons l on l.id = e.lesson_id
                 where l.unit_id = md5('sawtak-letters:unit')::uuid and e.prompt like '%أ%')
     or (select description from public.signs where label = 'aleff') <> 'ا' then
    raise exception 'aleff correction incomplete';
  end if;
end $$;
