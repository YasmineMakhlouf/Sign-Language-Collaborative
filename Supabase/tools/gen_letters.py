"""Generates the Letters unit migration (deterministic UUIDs, idempotent inserts). Run: python gen_letters.py <out.sql>"""
import json, random, sys, uuid

NS = uuid.UUID("5a7a6b00-1e77-4e25-9c1d-000000000031")  # namespace for this content only
def uid(*parts): return str(uuid.uuid5(NS, ":".join(str(p) for p in parts)))

LETTERS = [  # (id, arabic, level)
    ("aleff","أ",1),("bb","ب",1),("taa","ت",1),("thaa","ث",1),("jeem","ج",1),
    ("haa","ح",2),("khaa","خ",2),("dal","د",2),("thal","ذ",2),("ra","ر",2),
    ("zay","ز",3),("seen","س",3),("sheen","ش",3),("saad","ص",3),("dhad","ض",3),
    ("ta","ط",4),("dha","ظ",4),("ain","ع",4),("ghain","غ",4),("fa","ف",4),
    ("gaaf","ق",5),("kaaf","ك",5),("laam","ل",5),("meem","م",5),("nun","ن",5),
    ("ha","ه",6),("waw","و",6),("ya","ي",6),("la","لا",6),("al","ال",6),("toot","ة",6),
]
AR = {l: a for l, a, _ in LETTERS}
MODEL = "alphabet_v2_combined"
MODEL_CLASSES = "ain al aleff bb dal dha dhad fa gaaf ghain ha haa jeem kaaf khaa la laam meem nun ra saad seen sheen ta taa thaa thal toot waw ya zay".split()
assert sorted(MODEL_CLASSES) == sorted(AR) and len(AR) == 31
# Sima's clips for these two are currently identical: never ask the learner to tell them apart by sight.
CONFUSABLE = [{"dal", "thal"}]
def compatible(group): return not any(c <= set(group) for c in CONFUSABLE)

UNIT = uid("unit", "letters")
LESSONS = [uid("lesson", n) for n in range(1, 8)]
rnd = random.Random(20261113)

def q(s): return "'" + s.replace("'", "''") + "'"
def jq(o): return q(json.dumps(o, ensure_ascii=False, separators=(",", ":"))) + "::jsonb"

exercises, options = [], []
def ex(lesson, order, typ, prompt, sign=None, content=None, model=False, instructions=None):
    eid = uid("exercise", lesson, order)
    exercises.append((eid, lesson, order, typ, prompt, instructions, sign, content or {}, model))
    return eid
def opt(eid, order, text, correct, key=None):
    options.append((uid("option", eid, order), eid, order, text, correct, key))

def distractors(target, pool, n=3):
    cand = [x for x in pool if x != target and compatible([x, target])]
    rnd.shuffle(cand)
    picked = []
    for c in cand:
        if compatible(picked + [c, target]): picked.append(c)
        if len(picked) == n: break
    assert len(picked) == n, (target, pool)
    return picked

def choice_question(lesson, order, typ, target, pool):
    group = distractors(target, pool) + [target]
    rnd.shuffle(group)
    if typ == "identification":
        eid = ex(lesson, order, typ, "Which letter is Sima signing?", sign=target, content={"answer_format": "letter"})
        for i, x in enumerate(group, 1): opt(eid, i, AR[x], x == target)
    else:  # multiple choice: four of Sima's signs; option_text = sign shown (never displayed)
        eid = ex(lesson, order, typ, f"Which sign means {AR[target]}?", sign=target, content={"answer_format": "sign"})
        for i, x in enumerate(group, 1): opt(eid, i, x, x == target)

def matching(lesson, order, group):
    assert len(group) == 4 and compatible(group), group
    eid = ex(lesson, order, "matching", "Match each letter to its sign.", content={"answer_format": "match"})
    g = list(group); rnd.shuffle(g)
    for i, x in enumerate(g, 1): opt(eid, i, AR[x], True, x)

def camera(lesson, order, target, demo):
    content = {"show_demo": True} if demo else {}
    ex(lesson, order, "sign_practice", f"Sign the letter {AR[target]}", sign=target, content=content, model=True)

lessons_sql = []
for level in range(1, 7):
    lid = LESSONS[level - 1]
    group = [l for l, _, lv in LETTERS if lv == level]
    title = f"Letters Level {level}"
    desc = "Letters " + " ".join(AR[x] for x in group)
    lessons_sql.append((lid, title, desc, level, "practice", 10, 3, 70))
    order = 1
    for x in group:
        ex(lid, order, "guided_sign", f"Meet the letter {AR[x]}", sign=x, content={"learn": True},
           instructions="Watch Sima sign it. Tap Replay to see it again.")
        order += 1
    ident = rnd.sample(group, 2)
    for x in ident: choice_question(lid, order, "identification", x, group); order += 1
    mc = rnd.sample([x for x in group if x not in ident], 2)
    for x in mc: choice_question(lid, order, "multiple_choice", x, group); order += 1
    pool = list(group); rnd.shuffle(pool)
    mgroup = []
    for x in pool:
        if len(mgroup) < 4 and compatible(mgroup + [x]): mgroup.append(x)
    matching(lid, order, mgroup); order += 1
    for x in group: camera(lid, order, x, demo=True); order += 1

lid = LESSONS[6]
lessons_sql.append((lid, "Letters Final Quiz", "All 31 letters", 7, "quiz", 10, 3, 70))
ALL = [l for l, _, _ in LETTERS]
cam = ["bb", "khaa", "seen", "ain", "laam", "waw", "la"]
ident = ["jeem", "ra", "saad", "fa", "nun"]
mcq = ["thaa", "thal", "dhad", "gaaf"]
used = set(cam + ident + mcq)
rest = [x for x in ALL if x not in used]
assert len(rest) == 15
rest.append("aleff" if "aleff" not in rest else "ya")  # one repeat to make 16
groups = None
for attempt in range(1000):
    r = list(rest); rnd.shuffle(r)
    g = [r[i:i + 4] for i in range(0, 16, 4)]
    if all(compatible(x) and len(set(x)) == 4 for x in g): groups = g; break
assert groups
order = 1
for x in cam: camera(lid, order, x, demo=False); order += 1
for x in ident: choice_question(lid, order, "identification", x, ALL); order += 1
for x in mcq: choice_question(lid, order, "multiple_choice", x, ALL); order += 1
for g in groups: matching(lid, order, g); order += 1
covered = set(cam + ident + mcq + [y for g in groups for y in g])
assert covered == set(ALL), set(ALL) - covered

import hashlib
def mid(*parts): return str(uuid.UUID(hashlib.md5(("sawtak-letters:" + ":".join(str(p) for p in parts)).encode()).hexdigest()))
LNO = {l: i for i, l in enumerate(LESSONS, 1)}
out = []
w = out.append
w("-- Letters unit (Unit 2): 31 Lebanese Sign Language letters, six practice levels and a final quiz.")
w("-- Generated by gen_letters.py. Stable ids: md5('sawtak-letters:<kind>:<lesson>:<n>')::uuid. Every insert is")
w("-- idempotent (on conflict do nothing) and additive: no existing row is updated or deleted.")
w("")
w("do $$")
w("begin")
w(f"  if not exists (select 1 from public.recognition_models where key = {q(MODEL)} and is_active and version = '1.0.0'")
w(f"                 and classes @> array[{', '.join(q(x) for x in ALL)}]::text[]) then")
w("    raise exception 'alphabet_v2_combined 1.0.0 is missing, inactive or lacks a letter class';")
w("  end if;")
w(f"  if exists (select 1 from public.units where sort_order = 2 and id <> md5('sawtak-letters:unit')::uuid) then")
w("    raise exception 'units.sort_order 2 is already used by another unit';")
w("  end if;")
w("end $$;")
w("")
w("insert into public.units (id, title, description, sort_order, is_published) values")
w("  (md5('sawtak-letters:unit')::uuid, 'Letters', 'The Lebanese Sign Language alphabet: 31 letters in six levels and a final quiz.', 2, true)")
w("on conflict (id) do nothing;")
w("")
w("insert into public.signs (label, description) values")
w(",\n".join(f"  ({q(l)}, {q(a)})" for l, a, _ in LETTERS))
w("on conflict (label) do nothing;")
w("")
w("-- Levels 1-6: lesson_type 'practice' (learn cards + graded practice, 3 hearts, pass 70 %). Level 7: the final quiz.")
w("insert into public.lessons (id, unit_id, title, description, sort_order, lesson_type, xp_reward, max_mistakes, passing_score, is_published)")
w("select md5('sawtak-letters:lesson:' || v.n)::uuid, md5('sawtak-letters:unit')::uuid, v.title, v.description, v.n, v.lesson_type, 10, 3, 70, true")
w("from (values")
w(",\n".join(f"  ({s}, {q(t)}, {q(d)}, {q(ty)})" for i, t, d, s, ty, xp, mm, ps in lessons_sql))
w(") as v(n, title, description, lesson_type)")
w("on conflict (id) do nothing;")
w("")
w("-- Exercises: (lesson, order, type, prompt, instructions, sign, content, camera). Camera rows use the alphabet model")
w("-- and expect their own sign; learn cards (guided_sign, no model, no options) are not graded.")
w("insert into public.exercises (id, lesson_id, sort_order, type, prompt, instructions, sign_id, content, recognition_model_key, expected_label)")
w("select md5('sawtak-letters:exercise:' || v.lesson || ':' || v.n)::uuid, md5('sawtak-letters:lesson:' || v.lesson)::uuid, v.n, v.type,")
w("       v.prompt, v.instructions, s.id, v.content::jsonb,")
w(f"       case when v.camera then {q(MODEL)} end, case when v.camera then v.sign end")
w("from (values")
rows = []
for eid, l, o, t, p, ins, sign, c, model in exercises:
    rows.append(f"  ({LNO[l]}, {o}, {q(t)}, {q(p)}, {q(ins) if ins else 'null'}, {q(sign) if sign else 'null'}, "
                f"{q(json.dumps(c, ensure_ascii=False, separators=(',', ':')))}, {'true' if model else 'false'})")
w(",\n".join(rows))
w(") as v(lesson, n, type, prompt, instructions, sign, content, camera)")
w("left join public.signs s on s.label = v.sign")
w("on conflict (id) do nothing;")
w("")
w("-- Options: (lesson, exercise order, option order, text, correct, match_key). Identification and matching show the")
w("-- Arabic letter; multiple choice stores the sign id that Sima shows on the tile (never displayed as text).")
w("insert into public.exercise_options (id, exercise_id, sort_order, option_text, is_correct, match_key)")
w("select md5('sawtak-letters:option:' || v.lesson || ':' || v.ex || ':' || v.n)::uuid,")
w("       md5('sawtak-letters:exercise:' || v.lesson || ':' || v.ex)::uuid, v.n, v.text, v.correct, v.match_key")
w("from (values")
eorder = {e[0]: (LNO[e[1]], e[2]) for e in exercises}
w(",\n".join(f"  ({eorder[e][0]}, {eorder[e][1]}, {o}, {q(t)}, {'true' if c else 'false'}, {q(k) if k else 'null::text'})" for i, e, o, t, c, k in options))
w(") as v(lesson, ex, n, text, correct, match_key)")
w("on conflict (id) do nothing;")
w("")
w("insert into public.badges (code, title, description, icon_path, xp_reward, sort_order, criteria, is_active) values")
w("  ('letter_explorer', 'Letter Explorer', 'Complete Letters Level 1.', 'book', 15, 25,")
w("   jsonb_build_object('metric', 'lesson_completed', 'target', 1, 'lesson_id', md5('sawtak-letters:lesson:1')::uuid::text), true),")
w("  ('alphabet_master', 'Alphabet Master', 'Pass the Letters Final Quiz.', 'trophy', 30, 35,")
w("   jsonb_build_object('metric', 'lesson_completed', 'target', 1, 'lesson_id', md5('sawtak-letters:lesson:7')::uuid::text), true)")
w("on conflict (code) do nothing;")
sql = "\n".join(out) + "\n"
open(sys.argv[1], "w", encoding="utf-8", newline="\n").write(sql)
LESSONS_MD5 = [mid("lesson", n) for n in range(1, 8)]
summary = {"unit": mid("unit"), "lessons": LESSONS_MD5, "exercises": len(exercises), "options": len(options),
           "per_lesson": {}}
for i, l in enumerate(LESSONS, 1):
    ex_l = [e for e in exercises if e[1] == l]
    graded = [e for e in ex_l if e[8] or any(o[1] == e[0] for o in options)]
    summary["per_lesson"][i] = {"total": len(ex_l), "graded": len(graded),
                                "types": sorted({e[3] for e in ex_l}),
                                "camera": [e[6] for e in ex_l if e[8]]}
summary["quiz_matching_groups"] = groups
json.dump(summary, open(sys.argv[1] + ".summary.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(json.dumps(summary, ensure_ascii=False))
