# 1. Prevent overlaps with a PostgreSQL exclusion constraint

**Status:** accepted

## Problem

A doctor can't be in two visits at once. Visits have different lengths, so 10:00 to 10:30 and 10:15 to 10:30 clash without sharing a start time. Two requests can also arrive together, and both can see the time as free.

## Decision

The database refuses overlaps with `EXCLUDE USING gist (doctor_id WITH =, tstzrange(starts_at_utc, ends_at_utc, '[)') WITH &&)` for live appointments. A second constraint does the same for each patient. The API turns the violation into `409 Conflict`.

Bookings also lock the patient's row and then the doctor's row first. The constraints alone keep the data correct, but simultaneous inserts can wait on each other until PostgreSQL ends one with a deadlock error.

## Alternatives

- **Check, then insert:** wrong under load, because both checks can pass.
- **Unique index on the start time:** misses visits of different lengths.
- **One row per 15-minute slot with a unique index:** works, but every visit becomes several rows to keep in step.

## Consequences

- No code path can create an overlap, including a future one that forgets to check.
- EF Core can't describe the constraint, so it is SQL in a migration, and a test proves it exists.
- It ties the project to PostgreSQL.
