"""Generates the Guess the Missing Letter vocabulary migration (deterministic ids, idempotent).
Usage: python gen_vocabulary.py <out.sql>   (also prints the eligibility report)

Every hidden letter is validated against the Letters model's classes with the CORRECTED mapping
aleff = ا (plain alef). أ إ آ ء ئ ؤ ى have no trained sign and are never hidden.
"""
import json, sys

# The 31 classes of alphabet_v2_combined and the Arabic each one signs (aleff = ا).
SIGN = {"ا": "aleff", "ب": "bb", "ت": "taa", "ث": "thaa", "ج": "jeem", "ح": "haa", "خ": "khaa", "د": "dal", "ذ": "thal",
        "ر": "ra", "ز": "zay", "س": "seen", "ش": "sheen", "ص": "saad", "ض": "dhad", "ط": "ta", "ظ": "dha", "ع": "ain",
        "غ": "ghain", "ف": "fa", "ق": "gaaf", "ك": "kaaf", "ل": "laam", "م": "meem", "ن": "nun", "ه": "ha", "و": "waw",
        "ي": "ya", "ة": "toot"}  # la (لا) and al (ال) are two-letter signs; one "_" hides one letter, so they aren't used here.
MODEL_CLASSES = set("ain al aleff bb dal dha dhad fa gaaf ghain ha haa jeem kaaf khaa la laam meem nun ra saad seen "
                    "sheen ta taa thaa thal toot waw ya zay".split())
assert set(SIGN.values()) <= MODEL_CLASSES

# (image key, Arabic word, English) in sheet order: 6 rows x 8, left to right.
ROWS = [
    ("Home", "Familiar things at home", [("house", "بيت", "House"), ("door", "باب", "Door"), ("stairs", "درج", "Stairs"),
      ("bed", "سرير", "Bed"), ("table", "طاولة", "Table"), ("clothes", "ملابس", "Clothes"), ("chair", "كرسي", "Chair"),
      ("window", "نافذة", "Window")]),
    ("Kitchen and bathroom", "Everyday things you use", [("fridge", "ثلاجة", "Fridge"), ("oven", "فرن", "Oven"),
      ("sink", "مغسلة", "Sink"), ("soap", "صابون", "Soap"), ("towel", "منشفة", "Towel"), ("toothbrush", "فرشاة", "Toothbrush"),
      ("toothpaste", "معجون", "Toothpaste"), ("mirror", "مرآة", "Mirror")]),
    ("School", "Things at school", [("book", "كتاب", "Book"), ("notebook", "دفتر", "Notebook"), ("pencil", "قلم", "Pencil"),
      ("eraser", "ممحاة", "Eraser"), ("school_bag", "حقيبة", "School bag"), ("school", "مدرسة", "School"),
      ("classroom", "صف", "Classroom"), ("library", "مكتبة", "Library")]),
    ("Nature", "The world outside", [("tree", "شجرة", "Tree"), ("flower", "زهرة", "Flower"), ("grass", "عشب", "Grass"),
      ("mountain", "جبل", "Mountain"), ("river", "نهر", "River"), ("sun", "شمس", "Sun"), ("moon", "قمر", "Moon"),
      ("cloud", "سحابة", "Cloud")]),
    ("Animals", "Animals big and small", [("cat", "قطة", "Cat"), ("dog", "كلب", "Dog"), ("bird", "طائر", "Bird"),
      ("fish", "سمكة", "Fish"), ("cow", "بقرة", "Cow"), ("sheep", "خروف", "Sheep"), ("horse", "حصان", "Horse"),
      ("rabbit", "أرنب", "Rabbit")]),
    ("Fruits and vegetables", "Longer words to finish", [("apple", "تفاح", "Apple"), ("banana", "موز", "Banana"),
      ("orange", "برتقال", "Orange"), ("grapes", "عنب", "Grapes"), ("watermelon", "بطيخ", "Watermelon"),
      ("lemon", "ليمون", "Lemon"), ("carrot", "جزر", "Carrot"), ("tomato", "بندورة", "Tomato")]),
]


# Level cards: the display title and the representative picture of each level (the words' category stays as above).
LEVEL_CARDS = {1: ("Home", "house"), 2: ("Kitchen & Bathroom", "fridge"), 3: ("School", "school"),
               4: ("Nature", "tree"), 5: ("Animals", "cat"), 6: ("Fruits & Vegetables", "apple")}


def eligible(word):
    return [i for i, ch in enumerate(word) if ch in SIGN]


def pick(word, level, used):
    """Gradual difficulty: Levels 1-2 prefer the first signable letters, 3-4 the middle, 5-6 the end of the word.
    Within that preference, a letter not yet asked in this level is chosen first, so a level practises many signs."""
    pos = eligible(word)
    if not pos:
        return None
    if level <= 2:
        ranked = sorted(pos)
    elif level <= 4:
        mid = (len(word) - 1) / 2
        ranked = sorted(pos, key=lambda i: (abs(i - mid), i))
    else:
        ranked = sorted(pos, reverse=True)
    for i in ranked:
        if word[i] not in used:
            return i
    return ranked[0]


def q(s):
    return "'" + s.replace("'", "''") + "'"


report, words_sql, items_sql, levels_sql = [], [], [], []
order = 0
for lv, (title, desc, words) in enumerate(ROWS, 1):
    used = set()
    card_title, cover = LEVEL_CARDS[lv]
    assert cover in [w[0] for w in words], cover
    levels_sql.append(f"  ({lv}, {q(card_title)}, {q(desc)}, {q(cover)})")
    for n, (key, word, english) in enumerate(words, 1):
        order += 1
        unsupported = sorted({ch for ch in word if ch not in SIGN})
        words_sql.append(f"  ({q(key)}, {q(word)}, {q(english)}, {q(title)}, {order})")
        i = pick(word, lv, used)
        if i is None:
            report.append(f"L{lv} {key} {word}: EXCLUDED (no letter with a trained sign)")
            continue
        assert word[i] in SIGN and SIGN[word[i]] in MODEL_CLASSES
        used.add(word[i])
        items_sql.append(f"  ({lv}, {n}, {q(key)}, {i}, {q(word[i])}, {q(SIGN[word[i]])})")
        report.append(f"L{lv} #{n} {key:11s} {word} hide [{i}] {word[i]} -> {SIGN[word[i]]}"
                      + (f"   (never hidden: {' '.join(unsupported)})" if unsupported else ""))

sql = f"""-- Guess the Missing Letter: vocabulary (48 illustrated words) and 6 levels, plus progress.
-- Generated by Supabase/tools/gen_vocabulary.py. Stable ids md5('sawtak-vocab:...')::uuid; idempotent.
-- Game levels are separate from roadmap lessons on purpose: lessons ARE the roadmap (every published lesson is a node,
-- unlocked in one global order), so game levels have their own tables and their own unlock order (level N after N-1).
-- Each item hides one letter (hidden_index, UTF-16 index = character index; these words have no diacritics) whose sign is
-- a class of alphabet_v2_combined (aleff = ا). The learner signs it; submit_game_level checks the result on the server.

create table if not exists public.vocabulary_words (
  id uuid primary key, image_key text not null unique, word text not null unique, english text not null,
  category text not null, sort_order int not null, created_at timestamptz not null default now());
create table if not exists public.game_levels (
  id uuid primary key, game text not null, level int not null check (level > 0), title text not null, description text,
  cover_image_key text, is_published boolean not null default true, created_at timestamptz not null default now(),
  unique (game, level));
-- Level cards (title + representative picture); also added when an earlier copy of this script created the table without it.
alter table public.game_levels add column if not exists cover_image_key text;
create table if not exists public.game_level_items (
  id uuid primary key, level_id uuid not null references public.game_levels(id) on delete cascade,
  sort_order int not null check (sort_order > 0), word_id uuid not null references public.vocabulary_words(id),
  hidden_index int not null check (hidden_index >= 0), missing_char text not null check (char_length(missing_char) = 1),
  recognition_model_key text not null references public.recognition_models(key), expected_label text not null,
  unique (level_id, sort_order), unique (level_id, word_id));
create table if not exists public.game_level_progress (
  user_id uuid not null references public.profiles(id) on delete cascade,
  level_id uuid not null references public.game_levels(id) on delete cascade,
  status text not null check (status in ('in_progress', 'completed')), best_correct int not null default 0,
  attempts int not null default 0, first_completed_at timestamptz, last_played_at timestamptz not null default now(),
  primary key (user_id, level_id));

alter table public.vocabulary_words enable row level security;
alter table public.game_levels enable row level security;
alter table public.game_level_items enable row level security;
alter table public.game_level_progress enable row level security;
revoke all on public.vocabulary_words, public.game_levels, public.game_level_items, public.game_level_progress from anon, authenticated;
grant select on public.vocabulary_words, public.game_levels, public.game_level_items, public.game_level_progress to authenticated;
drop policy if exists vocabulary_words_read on public.vocabulary_words;
create policy vocabulary_words_read on public.vocabulary_words for select to authenticated using (true);
drop policy if exists game_levels_read on public.game_levels;
create policy game_levels_read on public.game_levels for select to authenticated using (is_published);
drop policy if exists game_level_items_read on public.game_level_items;
create policy game_level_items_read on public.game_level_items for select to authenticated
  using (exists (select 1 from public.game_levels l where l.id = level_id and l.is_published));
drop policy if exists game_level_progress_own on public.game_level_progress;
create policy game_level_progress_own on public.game_level_progress for select to authenticated using (user_id = auth.uid());

insert into public.vocabulary_words (id, image_key, word, english, category, sort_order)
select md5('sawtak-vocab:word:' || v.key)::uuid, v.key, v.word, v.english, v.category, v.n
from (values
{",\n".join(words_sql)}
) as v(key, word, english, category, n)
on conflict (id) do nothing;

insert into public.game_levels (id, game, level, title, description, cover_image_key)
select md5('sawtak-vocab:level:missing_letter:' || v.n)::uuid, 'missing_letter', v.n, v.title, v.description, v.cover
from (values
{",\n".join(levels_sql)}
) as v(n, title, description, cover)
on conflict (id) do update set title = excluded.title, cover_image_key = excluded.cover_image_key;
alter table public.game_levels alter column cover_image_key set not null;

insert into public.game_level_items (id, level_id, sort_order, word_id, hidden_index, missing_char, recognition_model_key, expected_label)
select md5('sawtak-vocab:item:' || v.lvl || ':' || v.key)::uuid, md5('sawtak-vocab:level:missing_letter:' || v.lvl)::uuid, v.n,
       md5('sawtak-vocab:word:' || v.key)::uuid, v.idx, v.ch, 'alphabet_v2_combined', v.label
from (values
{",\n".join(items_sql)}
) as v(lvl, n, key, idx, ch, label)
on conflict (id) do nothing;

-- Every item must point at the hidden character of its own word and at a class of the active Letters model.
do $$
begin
  if exists (select 1 from public.game_level_items i join public.vocabulary_words w on w.id = i.word_id
              where substr(w.word, i.hidden_index + 1, 1) <> i.missing_char
                 or not (i.expected_label = any ((select classes from public.recognition_models where key = i.recognition_model_key and is_active)::text[]))) then
    raise exception 'a missing-letter item does not match its word or the model classes';
  end if;
end $$;

-- Levels with items and this learner's progress; a level is unlocked when it is the first or the previous one is completed.
create or replace function public.get_missing_letter_levels() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid();
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  return jsonb_build_object('ok', true, 'levels', coalesce((
    select jsonb_agg(jsonb_build_object(
             'id', l.id, 'level', l.level, 'title', l.title, 'description', l.description, 'cover_image_key', l.cover_image_key,
             'status', coalesce(p.status, 'not_started'), 'best_correct', coalesce(p.best_correct, 0),
             'unlocked', l.level = 1 or p.status = 'completed' or exists (
                 select 1 from public.game_levels pl join public.game_level_progress pp on pp.level_id = pl.id
                  where pl.game = l.game and pl.level = l.level - 1 and pp.user_id = v_me and pp.status = 'completed'),
             'items', (select coalesce(jsonb_agg(jsonb_build_object(
                          'id', i.id, 'word', w.word, 'english', w.english, 'image_key', w.image_key,
                          'hidden_index', i.hidden_index, 'missing_char', i.missing_char,
                          'model_key', i.recognition_model_key, 'expected_label', i.expected_label) order by i.sort_order), '[]'::jsonb)
                         from public.game_level_items i join public.vocabulary_words w on w.id = i.word_id where i.level_id = l.id))
           order by l.level)
      from public.game_levels l
      left join public.game_level_progress p on p.level_id = l.id and p.user_id = v_me
     where l.game = 'missing_letter' and l.is_published), '[]'::jsonb));
end $$;

-- Saves one attempt. p_results: [{{item_id, result: 'recognized'|'skipped', model_key, model_version, label, confidence}}].
-- A recognized sign counts only for the item's model and active version, its expected label and confidence 0.6-1.
-- 3 hearts: the 3rd mistake ends the attempt (not completed). Completed = every item answered with fewer than 3 mistakes.
create or replace function public.submit_game_level(p_level_id uuid, p_results jsonb) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_level public.game_levels%rowtype;
  v_total int; v_answered int := 0; v_correct int := 0; v_mistakes int := 0;
  v_item jsonb; v_row public.game_level_items%rowtype; v_ok boolean; v_status text; v_was_completed boolean;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if p_results is null or jsonb_typeof(p_results) <> 'array' or jsonb_array_length(p_results) > 100 then
    raise exception 'invalid_results' using errcode = '22023';
  end if;
  select * into v_level from public.game_levels where id = p_level_id and is_published;
  if not found then raise exception 'level_not_available' using errcode = 'P0002'; end if;
  perform pg_advisory_xact_lock(hashtextextended('game:' || v_me::text || ':' || p_level_id::text, 0));
  v_was_completed := exists (select 1 from public.game_level_progress where user_id = v_me and level_id = p_level_id and status = 'completed');
  if not v_was_completed and v_level.level > 1 and not exists (
       select 1 from public.game_levels pl join public.game_level_progress pp on pp.level_id = pl.id
        where pl.game = v_level.game and pl.level = v_level.level - 1 and pp.user_id = v_me and pp.status = 'completed') then
    raise exception 'level_locked' using errcode = '42501';
  end if;
  if exists (select 1 from public.game_level_progress where user_id = v_me and level_id = p_level_id
               and last_played_at > now() - interval '5 seconds') then
    raise exception 'submitted_too_recently' using errcode = 'P0001';
  end if;
  if (select count(*) from jsonb_array_elements(p_results)) <> (select count(distinct a->>'item_id') from jsonb_array_elements(p_results) a) then
    raise exception 'duplicate_items' using errcode = '22023';
  end if;
  select count(*) into v_total from public.game_level_items where level_id = p_level_id;

  for v_item in select * from jsonb_array_elements(p_results) loop
    select * into v_row from public.game_level_items
     where id = case when coalesce(v_item->>'item_id', '') ~ '^[0-9a-fA-F-]{{36}}$' then (v_item->>'item_id')::uuid end
       and level_id = p_level_id;
    if not found then raise exception 'item_not_in_level' using errcode = '22023'; end if;
    if v_item->>'result' = 'skipped' then v_ok := false;
    elsif v_item->>'result' = 'recognized' then
      v_ok := v_item->>'model_key' = v_row.recognition_model_key
          and v_item->>'model_version' = (select m.version from public.recognition_models m where m.key = v_row.recognition_model_key and m.is_active)
          and v_item->>'label' = v_row.expected_label
          and jsonb_typeof(v_item->'confidence') = 'number' and (v_item->>'confidence')::numeric between 0.6 and 1;
    else raise exception 'invalid_result' using errcode = '22023';
    end if;
    v_answered := v_answered + 1;
    if v_ok then v_correct := v_correct + 1; else v_mistakes := v_mistakes + 1; end if;
  end loop;

  if v_mistakes > 3 then raise exception 'too_many_mistakes' using errcode = '22023'; end if;
  if v_mistakes < 3 and v_answered < v_total then raise exception 'level_incomplete' using errcode = '22023'; end if;
  v_status := case when v_mistakes < 3 and v_answered = v_total then 'completed' else 'in_progress' end;

  insert into public.game_level_progress as p (user_id, level_id, status, best_correct, attempts, first_completed_at, last_played_at)
  values (v_me, p_level_id, v_status, v_correct, 1, case when v_status = 'completed' then now() end, now())
  on conflict (user_id, level_id) do update set
    status = case when p.status = 'completed' or excluded.status = 'completed' then 'completed' else 'in_progress' end,
    best_correct = greatest(p.best_correct, excluded.best_correct), attempts = p.attempts + 1,
    first_completed_at = coalesce(p.first_completed_at, excluded.first_completed_at), last_played_at = now();

  return jsonb_build_object('ok', true, 'status', v_status, 'passed', v_status = 'completed', 'correct', v_correct,
                            'total', v_total, 'mistakes', v_mistakes, 'first_completion', v_status = 'completed' and not v_was_completed,
                            'next_level_unlocked', v_status = 'completed' and exists (
                                select 1 from public.game_levels n where n.game = v_level.game and n.level = v_level.level + 1 and n.is_published));
end $$;

revoke all on function public.get_missing_letter_levels(), public.submit_game_level(uuid, jsonb) from public, anon;
grant execute on function public.get_missing_letter_levels(), public.submit_game_level(uuid, jsonb) to authenticated;
"""
open(sys.argv[1], "w", encoding="utf-8", newline="\n").write(sql)
print("\n".join(report))
print(f"\nwords {len(words_sql)}, levels {len(levels_sql)}, items {len(items_sql)}")
