-- The caps on a live screen's model read (owner, 2026-12-04). See
-- docs/architecture/projects.md, "The project's models".
--
-- When Investigate this screen and Explore app ask the model for
-- vision-based checks, complex questions, for the likely touch targets
-- on a screen, the model is asked for at most this many targets and an
-- answer listing more is not used. An answer longer than the character
-- cap is not used either, which also ends a model that repeats itself.
-- Every project, new or already made, starts with 40 targets and 12,000
-- characters, the values used before these were settings.
ALTER TABLE projects
    ADD COLUMN live_vision_target_cap integer NOT NULL DEFAULT 40
        CHECK (live_vision_target_cap > 0),
    ADD COLUMN live_vision_answer_cap integer NOT NULL DEFAULT 12000
        CHECK (live_vision_answer_cap > 0);
