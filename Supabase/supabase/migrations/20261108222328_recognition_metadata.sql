-- Which on-device recognition model checks an exercise, and which class it expects (Sawtak Beidak, approved 2026-11-09).
do $$
begin
  if exists (select 1 from information_schema.columns where table_schema='public' and table_name='exercises'
             and column_name in ('recognition_model_key','expected_label')) then
    raise exception 'exercises already has recognition columns. Nothing was changed.';
  end if;
  if to_regclass('public.recognition_models') is not null then
    raise exception 'public.recognition_models already exists. Nothing was changed.';
  end if;
end $$;

create table public.recognition_models (
  key          text primary key check (key ~ '^[a-z0-9_]+$'),
  version      text not null,
  classes      text[] not null check (cardinality(classes) > 0),
  is_active    boolean not null default true,
  description  text,
  created_at   timestamptz not null default now()
);

insert into public.recognition_models (key, version, classes, description) values
  ('numbers_v2_handcount', '1.0.0', array['0','1','2','3','4','5','6','7','8','9','10'],
   'LSL numbers 0-10; Unknown Level 2 + finger check + temporal smoothing (package 1.0.0)'),
  ('alphabet_v2_combined', '1.0.0',
   array['ain','al','aleff','bb','dal','dha','dhad','fa','gaaf','ghain','ha','haa','jeem','kaaf','khaa','la','laam',
         'meem','nun','ra','saad','seen','sheen','ta','taa','thaa','thal','toot','waw','ya','zay'],
   'LSL alphabet, 31 letters; Unknown check + temporal smoothing (package 1.0.0)');

alter table public.recognition_models enable row level security;
create policy recognition_models_read on public.recognition_models for select to authenticated using (true);
revoke all on public.recognition_models from anon;
grant select on public.recognition_models to authenticated;

alter table public.exercises
  add column recognition_model_key text references public.recognition_models (key) on update cascade,
  add column expected_label text;

alter table public.exercises
  add constraint exercises_recognition_pair_check check ((recognition_model_key is null) = (expected_label is null));

create function public.exercises_check_expected_label()
returns trigger language plpgsql set search_path = '' as $$
begin
  if new.recognition_model_key is not null and not exists (
       select 1 from public.recognition_models m
       where m.key = new.recognition_model_key and new.expected_label = any (m.classes)) then
    raise exception 'expected_label % is not a class of %', new.expected_label, new.recognition_model_key using errcode = '23514';
  end if;
  return new;
end; $$;

create trigger exercises_expected_label_valid
  before insert or update of recognition_model_key, expected_label on public.exercises
  for each row execute function public.exercises_check_expected_label();

-- Fill: camera exercises of the Numbers unit (Levels 1-2 guided_sign, quiz sign_practice), number taken from the linked sign.
update public.exercises e
   set recognition_model_key = 'numbers_v2_handcount', expected_label = s.label
  from public.signs s, public.lessons l, public.units u
 where s.id = e.sign_id and l.id = e.lesson_id and u.id = l.unit_id
   and u.title = 'Numbers'
   and e.type in ('guided_sign', 'sign_practice')
   and s.label = any (array['0','1','2','3','4','5','6','7','8','9','10']);

notify pgrst, 'reload schema';
