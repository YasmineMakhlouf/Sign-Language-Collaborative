-- Letters Levels 1-6 use the same learning lessons as Numbers Levels 1-2.
-- Numbers learning levels are lesson_type 'learn' with one guided_sign exercise per sign: Sima demonstrates it on the
-- lesson screen and the learner practises it with the camera (the exercise names its recognition model and expected
-- label). Letters Levels 1-6 now have exactly that shape:
--  * the guided_sign card of each letter gets the alphabet model + its own label and the Numbers wording;
--  * the identification / multiple choice / matching / separate camera exercises are MOVED (ids, options unchanged) to an
--    unpublished "Letters – practice bank" lesson, as was done for the Numbers quiz bank. Nothing is deleted;
--  * lesson_type 'practice' -> 'learn' (still no hearts and no passing score).
-- The Letters Final Quiz is unchanged. No progress or attempts exist for these exercises (checked before applying).

insert into public.lessons (id, unit_id, title, description, sort_order, lesson_type, xp_reward, max_mistakes, passing_score, is_published)
values (md5('sawtak-letters:lesson:bank')::uuid, md5('sawtak-letters:unit')::uuid, 'Letters – practice bank',
        'Unpublished: practice questions moved out of Letters Levels 1-6 (kept for later use).', 100, 'quiz', 0, 0, 0, false)
on conflict (id) do nothing;

update public.exercises e
   set lesson_id = md5('sawtak-letters:lesson:bank')::uuid,
       sort_order = l.sort_order * 100 + e.sort_order,
       updated_at = now()
  from public.lessons l
 where l.id = e.lesson_id
   and l.id in (select md5('sawtak-letters:lesson:' || n)::uuid from generate_series(1, 6) n)
   and e.type <> 'guided_sign';

update public.exercises e
   set recognition_model_key = 'alphabet_v2_combined',
       expected_label = s.label,
       prompt = 'Watch the sign for ' || s.description || ', then repeat it.',
       instructions = null,
       content = '{}'::jsonb,
       updated_at = now()
  from public.signs s
 where s.id = e.sign_id
   and e.type = 'guided_sign'
   and e.lesson_id in (select md5('sawtak-letters:lesson:' || n)::uuid from generate_series(1, 6) n);

update public.lessons
   set lesson_type = 'learn', updated_at = now()
 where id in (select md5('sawtak-letters:lesson:' || n)::uuid from generate_series(1, 6) n);

do $$
begin
  if exists (select 1 from public.exercises e
              where e.lesson_id in (select md5('sawtak-letters:lesson:' || n)::uuid from generate_series(1, 6) n)
                and (e.type <> 'guided_sign' or e.recognition_model_key is distinct from 'alphabet_v2_combined' or e.expected_label is null)) then
    raise exception 'Letters learning levels are not all guided signs with the alphabet model';
  end if;
  if (select count(*) from public.exercises e where e.lesson_id in (select md5('sawtak-letters:lesson:' || n)::uuid from generate_series(1, 6) n)) <> 31 then
    raise exception 'Letters learning levels should have 31 guided signs';
  end if;
end $$;
