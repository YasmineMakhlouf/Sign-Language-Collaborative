-- Numbers Quiz (0-10): 14 -> 20 questions (approved 2026-11-09). Existing exercises keep their ids; nothing is deleted.
do $$
declare q uuid; n int;
begin
  select l.id into q from public.lessons l join public.units u on u.id = l.unit_id
   where u.title = 'Numbers' and l.title = 'Numbers Quiz (0–10)';
  if q is null then raise exception 'Numbers Quiz lesson not found. Nothing was changed.'; end if;
  select count(*) into n from public.exercises where lesson_id = q;
  if n <> 14 then raise exception 'Expected 14 quiz exercises, found %. Nothing was changed.', n; end if;
  if not exists (select 1 from public.exercises where lesson_id=q and sort_order=12 and type='multiple_choice')
     or not exists (select 1 from public.exercises where lesson_id=q and sort_order=13 and type='identification')
     or not exists (select 1 from public.exercises where lesson_id=q and sort_order=14 and type='matching')
     or exists (select 1 from public.exercise_options o join public.exercises e on e.id=o.exercise_id
                 where e.lesson_id=q and e.sort_order in (13,14)) then
    raise exception 'Quiz exercises 12-14 are not in the inspected state. Nothing was changed.';
  end if;
end $$;

create temporary table _quiz on commit drop as
  select l.id as lesson_id from public.lessons l join public.units u on u.id = l.unit_id
   where u.title = 'Numbers' and l.title = 'Numbers Quiz (0–10)';
create temporary table _sign on commit drop as select id, label from public.signs;

-- Lesson rule: 20 questions, 3 hearts, pass = 90% (= finish with at most 2 mistakes).
update public.lessons set passing_score = 90 where id = (select lesson_id from _quiz);

-- #12: was typed multiple_choice but is "which number is this sign?" -> identification (options 1/3/5/8 kept).
update public.exercises set type = 'identification', content = '{"answer_format":"number"}'::jsonb
 where lesson_id = (select lesson_id from _quiz) and sort_order = 12;

-- #13: identification of 7, add its four number options.
update public.exercises set content = '{"answer_format":"number"}'::jsonb
 where lesson_id = (select lesson_id from _quiz) and sort_order = 13;
insert into public.exercise_options (exercise_id, sort_order, option_text, is_correct)
select e.id, v.ord, v.txt, v.ok
  from public.exercises e, (values (1,'6',false),(2,'7',true),(3,'8',false),(4,'9',false)) as v(ord,txt,ok)
 where e.lesson_id = (select lesson_id from _quiz) and e.sort_order = 13;

-- Existing matching (2,4,6,9): move #14 -> #18, replace its JSON pairs with option rows
-- (option_text = number shown, match_key = sign PicoChan performs).
update public.exercises set sort_order = 18, content = '{"answer_format":"match"}'::jsonb
 where lesson_id = (select lesson_id from _quiz) and sort_order = 14;
insert into public.exercise_options (exercise_id, sort_order, option_text, match_key, is_correct)
select e.id, v.ord, v.n, v.n, true
  from public.exercises e, (values (1,'2'),(2,'4'),(3,'6'),(4,'9')) as v(ord,n)
 where e.lesson_id = (select lesson_id from _quiz) and e.sort_order = 18;

-- New exercises #14-17, #19, #20.
insert into public.exercises (lesson_id, sort_order, type, prompt, sign_id, content)
select (select lesson_id from _quiz), v.ord, v.typ, v.prompt, (select id from _sign where label = v.sign), v.content::jsonb
  from (values
    (14, 'identification',  'Which number does this sign represent?', '10',  '{"answer_format":"number"}'),
    (15, 'multiple_choice', 'Which sign means 1?',                    '1',   '{"answer_format":"sign"}'),
    (16, 'multiple_choice', 'Which sign means 4?',                    '4',   '{"answer_format":"sign"}'),
    (17, 'multiple_choice', 'Which sign means 8?',                    '8',   '{"answer_format":"sign"}'),
    (19, 'matching',        'Match each number to its sign.',         null,  '{"answer_format":"match"}'),
    (20, 'matching',        'Match each number to its sign.',         null,  '{"answer_format":"match"}')
  ) as v(ord, typ, prompt, sign, content);

-- Options. Identification: number answers. Multiple choice: option_text is the SIGN to show (never displayed as text).
insert into public.exercise_options (exercise_id, sort_order, option_text, is_correct)
select e.id, v.ord, v.txt, v.ok
  from public.exercises e
  join (values
    (14,1,'0',false),(14,2,'1',false),(14,3,'5',false),(14,4,'10',true),
    (15,1,'2',false),(15,2,'1',true),(15,3,'6',false),(15,4,'4',false),
    (16,1,'3',false),(16,2,'5',false),(16,3,'9',false),(16,4,'4',true),
    (17,1,'8',true),(17,2,'0',false),(17,3,'10',false),(17,4,'7',false)
  ) as v(ex, ord, txt, ok) on v.ex = e.sort_order
 where e.lesson_id = (select lesson_id from _quiz);

insert into public.exercise_options (exercise_id, sort_order, option_text, match_key, is_correct)
select e.id, v.ord, v.n, v.n, true
  from public.exercises e
  join (values (19,1,'0'),(19,2,'1'),(19,3,'3'),(19,4,'5'),
               (20,1,'7'),(20,2,'8'),(20,3,'10'),(20,4,'2')) as v(ex, ord, n) on v.ex = e.sort_order
 where e.lesson_id = (select lesson_id from _quiz);
