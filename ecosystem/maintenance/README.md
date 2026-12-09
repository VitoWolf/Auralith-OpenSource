# One-time artifact maintenance (2026-12-08)

The repository had 76 listed active artifacts (13189298867 bytes). The explicit owner-approved inventory selects 40 obsolete/duplicate artifacts (5817712643 bytes). Preserve the stable 0.1.9 test artifact and private release, pinned Windows engine candidate (run 47801239132), latest Windows and rollback, latest two network-tested Android packages, newest diagnostic candidate, Apple simulator, Lite and representative legacy builds. All historical releases, source branches, tags, commits, provider engine artifacts named auralith-win-x64, and logs remain untouched. Workflow verifies exact identifiers, metadata and completed runs before deleting. No retention rule automatically deletes new or unknown artifacts. Quota recalculation may lag deletion. This is separate from application code or release approval.

## Verified outcome

Runs 48087662636 and 48087849681 removed all 40 listed artifacts. Repository inventory confirmed 36 remaining artifacts, 7,371,586,224 bytes, a reduction of 5,817,712,643 bytes. Stable 0.1.9 and all eight required artifacts were verified present; foundation run 48087850073 passed. The one-time workflow is removed from the active branch after success; its inventory and historical workflow commits remain for audit. This does not certify the account-wide billing quota has updated.
