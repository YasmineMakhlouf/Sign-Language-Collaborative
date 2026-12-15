-- Numbers Quiz (0-10): 20 -> 15 questions (approved 2026-11-09).
--   8 camera (1,2,3,4,6,7,8,9) + 3 identification (3,7,10) + 2 multiple choice (1,8) + 2 matching (2/4/6/9, 0/1/3/5).
--   3 hearts; pass = at least 13 of 15 correct. passing_score is numeric(5,2) and submit_lesson scores with exact
--   decimal arithmetic: round(100.0*13/15, 2) = 86.67 >= 86.67 (pass), round(100.0*12/15, 2) = 80.00 (fail).
-- Nothing is deleted: the 5 removed questions (camera 0, 5, 10; multiple choice 4; matching 7/8/10/2) move, with their
-- ids and options, into a new UNPUBLISHED lesson "Numbers Quiz - question bank" that learners can never read
-- (RLS + app filters + submit_lesson all require is_published). All kept questions keep their ids.
-- Levels 1-2 and submit_lesson are not touched.

do $$
declare
  q uuid; u uuid; bank uuid; n int;
  -- kept questions in their NEW order 1..15
  keep uuid[] := array[
    '13b17509-2ff5-4937-9cc2-3f2811a32756',  -- 1  camera 1
    '027759c1-6389-42c6-a32c-055f457124f5',  -- 2  camera 2
    'a91f3f56-c327-4930-9247-6c05dbaff589',  -- 3  camera 3
    '1fb193df-1a3f-49b0-8668-80c922b3faa4',  -- 4  camera 4
    '7db846c3-9597-4c05-9a08-e4f60741c3d0',  -- 5  camera 6
    '93c9e459-06e1-4e8b-b053-080d7e2d3ad0',  -- 6  camera 7
    'd00a77b0-aae3-4c76-861a-ba4f667ac073',  -- 7  camera 8
    '1171c711-aa9c-4b33-bf39-5da7533b3519',  -- 8  camera 9
    '57b2dc4a-70e7-41e1-8861-dcf7a5c3940b',  -- 9  identification 3
    '7342cffb-edaf-439e-84ac-5afc6a75a6a4',  -- 10 identification 7
    '5ca9ed03-be83-46fb-a48d-8cebca4a5d4e',  -- 11 identification 10
    '2b5bc321-4b0d-42b7-afc8-031c865bf796',  -- 12 multiple choice 1
    '34a81228-564f-4116-82b8-dc975ba36468',  -- 13 multiple choice 8
    'f303a425-6fa2-4a55-b77a-5e08a436a097',  -- 14 matching 2,4,6,9
    '3db6e818-e2cb-4999-be48-361cf9ff5385'   -- 15 matching 0,1,3,5
  ]::uuid[];
  -- removed questions, in their question-bank order 1..5
  moved uuid[] := array[
    '1b9d1619-32a4-48da-a099-40e718e5229f',  -- camera 0
    '34fdf32f-4175-45d7-b1a2-027828ef9e62',  -- camera 5
    'c41f15e4-5e8f-4033-b24d-59a8de1def6f',  -- camera 10
    '0b283524-165a-4219-9357-17a4f313f78e',  -- multiple choice 4
    '5d63993a-8672-4f0a-b40a-abfc560af45b'   -- matching 7,8,10,2
  ]::uuid[];
begin
  -- ---------------------------------------------------------------- guard: the quiz must be in the inspected state
  select l.id, l.unit_id into q, u from public.lessons l join public.units un on un.id = l.unit_id
   where un.title = 'Numbers' and l.title = 'Numbers Quiz (0–10)';
  if q is null then raise exception 'Numbers Quiz lesson not found. Nothing was changed.'; end if;
  if not exists (select 1 from public.lessons where id = q and max_mistakes = 3 and passing_score = 90 and is_published) then
    raise exception 'Quiz rules are not 3 hearts / 90%% / published. Nothing was changed.';
  end if;
  select count(*) into n from public.exercises where lesson_id = q;
  if n <> 20 then raise exception 'Expected 20 quiz exercises, found %. Nothing was changed.', n; end if;
  select count(*) into n from public.exercises where lesson_id = q and id = any(keep || moved);
  if n <> 20 then raise exception 'Quiz exercise ids differ from the inspected ones (% of 20 match). Nothing was changed.', n; end if;
  if exists (select 1 from public.lessons where unit_id = u and sort_order = 100)
     or exists (select 1 from public.lessons where title = 'Numbers Quiz – question bank') then
    raise exception 'Question bank lesson (or its sort_order 100) already exists. Nothing was changed.';
  end if;

  -- ---------------------------------------------------------------- 1. the unpublished question bank
  insert into public.lessons (unit_id, title, description, sort_order, xp_reward, max_mistakes, passing_score, is_published, lesson_type)
  values (u, 'Numbers Quiz – question bank',
          'NOT PUBLISHED. Questions removed from the Numbers Quiz (0–10) on 2026-11-09, kept for reuse. Never shown to learners.',
          100, 0, 0, 0, false, 'quiz')
  returning id into bank;

  -- 2. move the 5 removed questions (options follow automatically: they reference the exercise id)
  update public.exercises e set lesson_id = bank, sort_order = m.ord
    from unnest(moved) with ordinality as m(id, ord) where e.id = m.id;

  -- 3. renumber the 15 kept questions (via 1000+ to respect unique (lesson_id, sort_order))
  update public.exercises set sort_order = sort_order + 1000 where lesson_id = q;
  update public.exercises e set sort_order = k.ord
    from unnest(keep) with ordinality as k(id, ord) where e.id = k.id;

  -- 4. pass mark: 13 of 15
  update public.lessons set passing_score = 86.67 where id = q;

  -- ---------------------------------------------------------------- verify before committing
  if (select count(*) from public.exercises where lesson_id = q) <> 15
     or (select count(*) from public.exercises where lesson_id = q and type = 'sign_practice' and recognition_model_key is not null) <> 8
     or (select count(*) from public.exercises where lesson_id = q and type = 'identification') <> 3
     or (select count(*) from public.exercises where lesson_id = q and type = 'multiple_choice') <> 2
     or (select count(*) from public.exercises where lesson_id = q and type = 'matching') <> 2
     or (select max(sort_order) from public.exercises where lesson_id = q) <> 15
     or (select count(*) from public.exercises where lesson_id = bank) <> 5 then
    raise exception 'Post-check failed: quiz is not 15 = 8/3/2/2 with order 1-15, or the bank does not hold 5. Rolled back.';
  end if;
  if not (round(100.0 * 13 / 15, 2) >= (select passing_score from public.lessons where id = q)
          and round(100.0 * 12 / 15, 2) < (select passing_score from public.lessons where id = q)) then
    raise exception 'Post-check failed: 13/15 must pass and 12/15 must fail. Rolled back.';
  end if;
end $$;
