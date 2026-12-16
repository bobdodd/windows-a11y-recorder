-- A project's description (owner, 2026-12-16: "we need (probably Opus
-- level) model analysis of what the screen is and does ... and that
-- needs to be based on a project description of what the app does").
-- See docs/architecture/projects.md, "The project's description", and
-- stage 4 of docs/architecture/android-screen-understanding-plan.md.
--
-- Each part is the text the tester typed, trimmed, or null where none
-- was typed:
--   description_purpose: what the app or website is for and who uses it;
--   description_examples: the test data to type, such as names,
--     addresses, search terms, dates and the test account's user name;
--   description_instructions: what the recorder may do without asking.
-- The test account's password is protected for the Windows user with the
-- Windows Data Protection API before it is written, like the project's
-- API key, and is never shown again. Null is no password.
ALTER TABLE projects
    ADD COLUMN description_purpose text CHECK (length(description_purpose) > 0),
    ADD COLUMN description_examples text CHECK (length(description_examples) > 0),
    ADD COLUMN description_instructions text CHECK (length(description_instructions) > 0),
    ADD COLUMN test_account_password text CHECK (length(test_account_password) > 0);
