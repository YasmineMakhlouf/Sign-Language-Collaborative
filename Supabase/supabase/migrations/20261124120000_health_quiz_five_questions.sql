-- Health Final Quiz: exactly 5 questions (4 camera signs + 1 matching with all four pairs).
-- Removed questions are moved, not deleted, to an unpublished archive lesson so past attempts,
-- scores and mistake history keep their references. Quiz settings are unchanged.

insert into public.lessons (id, unit_id, title, description, sort_order, xp_reward, max_mistakes, passing_score, is_published, lesson_type)
select '3f8c4d8e-cc37-6c46-aba9-ae74d8aba680', l.unit_id, 'Health Final Quiz (retired questions)',
       'Questions removed from the Health Final Quiz on 2026-11-24. Kept for attempt history only.',
       900, 0, l.max_mistakes, l.passing_score, false, 'quiz'
  from public.lessons l
 where l.id = '3f8c4d8e-cc37-6c46-aba9-ae74d8aba67f'
on conflict (id) do nothing;

update public.exercises e
   set lesson_id = '3f8c4d8e-cc37-6c46-aba9-ae74d8aba680', sort_order = 100 + e.sort_order, updated_at = now()
 where e.lesson_id = '3f8c4d8e-cc37-6c46-aba9-ae74d8aba67f'
   and e.id in ('d7d5977a-1157-e92d-dc9e-1ee0786e20e7', '361a5d40-de20-034e-bf1a-06351e61eb59',
                '9528989d-f5cc-9d54-c893-643a079f2835', 'c06c25ad-915f-faf5-360d-33c9237ca5a8',
                'b0860c94-3aff-bb56-99a3-4a8b3c85db04');

update public.exercises set sort_order = sort_order + 1000
 where lesson_id = '3f8c4d8e-cc37-6c46-aba9-ae74d8aba67f';

update public.exercises e
   set sort_order = v.n, updated_at = now()
  from (values ('8cd981b4-7cd2-d1cb-3bfe-52c5da1033a4'::uuid, 1),
               ('f8dad9e4-f8bc-8fd4-269b-576c1999bb20'::uuid, 2),
               ('1087aa29-a87c-5670-6e2a-365bc15555d8'::uuid, 3),
               ('1dcf446d-ba97-7402-ac77-4065dc5af6a1'::uuid, 4),
               ('92a4b422-ab72-d9f9-575c-900919668952'::uuid, 5)) v(id, n)
 where e.id = v.id and e.lesson_id = '3f8c4d8e-cc37-6c46-aba9-ae74d8aba67f';

update public.exercises
   set prompt = 'Match each word to its sign.', updated_at = now()
 where id = '92a4b422-ab72-d9f9-575c-900919668952';
