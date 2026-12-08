-- The longest toast wait (owner, 2026-12-07). See
-- docs/architecture/projects.md, "The project's models".
--
-- Before each direct tap, Investigate this screen and Explore app wait,
-- with no input, for the app's last Android toast to have time to go,
-- as Android shows an app's toasts one at a time. The toast time comes
-- from the phone's Time to take action setting, which can keep a toast
-- on screen for up to 2 minutes. This cap, in seconds, is the longest
-- such wait; past it the tap is sent, and a toast after it is not tied
-- to it. Every project, new or already made, starts at 121 seconds:
-- Android's longest Time to take action choice and about 0.5 s for a
-- toast to come and go, rounded up.
ALTER TABLE projects
    ADD COLUMN live_toast_wait_cap integer NOT NULL DEFAULT 121
        CHECK (live_toast_wait_cap > 0);
