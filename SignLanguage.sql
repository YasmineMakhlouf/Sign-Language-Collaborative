-- Ishara – Learn Lebanese Sign Language
-- Supabase

-- Optional cleanup when rebuilding the database
DROP TABLE IF EXISTS "MissionSessions" CASCADE;
DROP TABLE IF EXISTS "VRMissions" CASCADE;
DROP TABLE IF EXISTS "SignPracticeAttempts" CASCADE;
DROP TABLE IF EXISTS "AIModelVersions" CASCADE;
DROP TABLE IF EXISTS "Exercises" CASCADE;
DROP TABLE IF EXISTS "UserProgress" CASCADE;
DROP TABLE IF EXISTS "Lessons" CASCADE;
DROP TABLE IF EXISTS "Units" CASCADE;
DROP TABLE IF EXISTS "XPTransactions" CASCADE;
DROP TABLE IF EXISTS "UserBadges" CASCADE;
DROP TABLE IF EXISTS "Streaks" CASCADE;
DROP TABLE IF EXISTS "Users" CASCADE;


-- 1. USERS
CREATE TABLE "Users" (
    user_id UUID PRIMARY KEY,
    email VARCHAR(255) NOT NULL UNIQUE,
    name VARCHAR(100) NOT NULL,
    age_group VARCHAR(20),
    role VARCHAR(20) NOT NULL DEFAULT 'learner',
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,

    CONSTRAINT users_role_check
        CHECK (role IN ('learner', 'admin'))
);


-- 2. STREAKS
CREATE TABLE "Streaks" (
    user_id UUID PRIMARY KEY,
    current_streak INTEGER NOT NULL DEFAULT 0,
    longest_streak INTEGER NOT NULL DEFAULT 0,
    last_active_date DATE,

    CONSTRAINT streaks_user_fk
        FOREIGN KEY (user_id)
        REFERENCES "Users"(user_id)
        ON DELETE CASCADE,

    CONSTRAINT streaks_current_check
        CHECK (current_streak >= 0),

    CONSTRAINT streaks_longest_check
        CHECK (longest_streak >= 0)
);


-- 3. USER BADGES
-- Badge definitions are application-defined.
CREATE TABLE "UserBadges" (
    id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id UUID NOT NULL,
    badge_type VARCHAR(50) NOT NULL,
    earned_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,

    CONSTRAINT userbadges_user_fk
        FOREIGN KEY (user_id)
        REFERENCES "Users"(user_id)
        ON DELETE CASCADE,

    CONSTRAINT userbadges_unique
        UNIQUE (user_id, badge_type)
);


-- 4. XP TRANSACTIONS
CREATE TABLE "XPTransactions" (
    id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id UUID NOT NULL,
    source_type VARCHAR(30) NOT NULL,
    source_id BIGINT,
    xp_amount INTEGER NOT NULL,
    description VARCHAR(255),
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,

    CONSTRAINT xp_user_fk
        FOREIGN KEY (user_id)
        REFERENCES "Users"(user_id)
        ON DELETE CASCADE,

    CONSTRAINT xp_amount_check
        CHECK (xp_amount > 0),

    CONSTRAINT xp_source_type_check
        CHECK (source_type IN ('lesson', 'exercise', 'vr_mission', 'other'))
);


-- 5. UNITS
CREATE TABLE "Units" (
    unit_id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    title VARCHAR(150) NOT NULL,
    description TEXT,
    "order" INTEGER NOT NULL,

    CONSTRAINT units_order_check
        CHECK ("order" > 0),

    CONSTRAINT units_order_unique
        UNIQUE ("order")
);


-- 6. LESSONS
CREATE TABLE "Lessons" (
    lesson_id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    unit_id BIGINT NOT NULL,
    title VARCHAR(150) NOT NULL,
    "order" INTEGER NOT NULL,

    CONSTRAINT lessons_unit_fk
        FOREIGN KEY (unit_id)
        REFERENCES "Units"(unit_id)
        ON DELETE CASCADE,

    CONSTRAINT lessons_order_check
        CHECK ("order" > 0),

    CONSTRAINT lessons_unit_order_unique
        UNIQUE (unit_id, "order")
);


-- 7. USER PROGRESS
CREATE TABLE "UserProgress" (
    id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id UUID NOT NULL,
    lesson_id BIGINT NOT NULL,
    status VARCHAR(30) NOT NULL DEFAULT 'not_started',
    score NUMERIC(5,2),
    completed_at TIMESTAMPTZ,

    CONSTRAINT progress_user_fk
        FOREIGN KEY (user_id)
        REFERENCES "Users"(user_id)
        ON DELETE CASCADE,

    CONSTRAINT progress_lesson_fk
        FOREIGN KEY (lesson_id)
        REFERENCES "Lessons"(lesson_id)
        ON DELETE CASCADE,

    CONSTRAINT progress_unique
        UNIQUE (user_id, lesson_id),

    CONSTRAINT progress_status_check
        CHECK (status IN ('not_started', 'in_progress', 'completed')),

    CONSTRAINT progress_score_check
        CHECK (score IS NULL OR (score >= 0 AND score <= 100))
);


-- 8. EXERCISES
CREATE TABLE "Exercises" (
    exercise_id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    lesson_id BIGINT NOT NULL,
    type VARCHAR(30) NOT NULL,
    content TEXT NOT NULL,
    correct_answer TEXT NOT NULL,

    CONSTRAINT exercises_lesson_fk
        FOREIGN KEY (lesson_id)
        REFERENCES "Lessons"(lesson_id)
        ON DELETE CASCADE,

    CONSTRAINT exercises_type_check
        CHECK (type IN (
            'multiple_choice',
            'matching',
            'identification',
            'sign_practice',
            'other'
        ))
);


-- 9. AI MODEL VERSIONS
CREATE TABLE "AIModelVersions" (
    model_version_id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    version VARCHAR(50) NOT NULL,
    storage_path TEXT,
    trained_at TIMESTAMPTZ,
    is_active BOOLEAN NOT NULL DEFAULT FALSE,

    CONSTRAINT ai_model_version_unique
        UNIQUE (name, version)
);


-- 10. SIGN PRACTICE ATTEMPTS
CREATE TABLE "SignPracticeAttempts" (
    id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id UUID NOT NULL,
    exercise_id BIGINT NOT NULL,
    model_version_id BIGINT,
    recognized_sign VARCHAR(100),
    feedback_score NUMERIC(5,2),
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,

    CONSTRAINT practice_user_fk
        FOREIGN KEY (user_id)
        REFERENCES "Users"(user_id)
        ON DELETE CASCADE,

    CONSTRAINT practice_exercise_fk
        FOREIGN KEY (exercise_id)
        REFERENCES "Exercises"(exercise_id)
        ON DELETE CASCADE,

    CONSTRAINT practice_model_fk
        FOREIGN KEY (model_version_id)
        REFERENCES "AIModelVersions"(model_version_id)
        ON DELETE SET NULL,

    CONSTRAINT practice_feedback_check
        CHECK (
            feedback_score IS NULL
            OR (feedback_score >= 0 AND feedback_score <= 100)
        )
);


-- 11. VR MISSIONS
CREATE TABLE "VRMissions" (
    mission_id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    unit_id BIGINT NOT NULL,
    title VARCHAR(150) NOT NULL,
    difficulty VARCHAR(30),
    time_limit INTEGER,
    xp_reward INTEGER NOT NULL DEFAULT 0,
    scene_path TEXT,

    CONSTRAINT vrmissions_unit_fk
        FOREIGN KEY (unit_id)
        REFERENCES "Units"(unit_id)
        ON DELETE CASCADE,

    CONSTRAINT vrmissions_time_check
        CHECK (time_limit IS NULL OR time_limit > 0),

    CONSTRAINT vrmissions_xp_check
        CHECK (xp_reward >= 0)
);


-- 12. MISSION SESSIONS
CREATE TABLE "MissionSessions" (
    session_id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id UUID NOT NULL,
    mission_id BIGINT NOT NULL,
    model_version_id BIGINT,
    status VARCHAR(30) NOT NULL DEFAULT 'started',
    score NUMERIC(5,2),
    xp_earned INTEGER NOT NULL DEFAULT 0,
    started_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    completed_at TIMESTAMPTZ,

    CONSTRAINT missionsessions_user_fk
        FOREIGN KEY (user_id)
        REFERENCES "Users"(user_id)
        ON DELETE CASCADE,

    CONSTRAINT missionsessions_mission_fk
        FOREIGN KEY (mission_id)
        REFERENCES "VRMissions"(mission_id)
        ON DELETE CASCADE,

    CONSTRAINT missionsessions_model_fk
        FOREIGN KEY (model_version_id)
        REFERENCES "AIModelVersions"(model_version_id)
        ON DELETE SET NULL,

    CONSTRAINT missionsessions_status_check
        CHECK (status IN (
            'started',
            'completed',
            'failed',
            'abandoned'
        )),

    CONSTRAINT missionsessions_score_check
        CHECK (
            score IS NULL
            OR (score >= 0 AND score <= 100)
        ),

    CONSTRAINT missionsessions_xp_check
        CHECK (xp_earned >= 0)
);


-- INDEXES
CREATE INDEX idx_user_progress_user
    ON "UserProgress"(user_id);

CREATE INDEX idx_user_progress_lesson
    ON "UserProgress"(lesson_id);

CREATE INDEX idx_exercises_lesson
    ON "Exercises"(lesson_id);

CREATE INDEX idx_sign_practice_user
    ON "SignPracticeAttempts"(user_id);

CREATE INDEX idx_sign_practice_exercise
    ON "SignPracticeAttempts"(exercise_id);

CREATE INDEX idx_mission_sessions_user
    ON "MissionSessions"(user_id);

CREATE INDEX idx_mission_sessions_mission
    ON "MissionSessions"(mission_id);

CREATE INDEX idx_xp_transactions_user
    ON "XPTransactions"(user_id);