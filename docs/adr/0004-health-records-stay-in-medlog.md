# 4. Keep health records in MedLog and decide access here

**Status:** accepted

## Problem

A doctor should see a patient's medicines and readings during a visit. MedLog has that data. Mawid knows which doctor has which visit, and whether the patient agreed.

## Decision

- The patient turns sharing on for one visit, and it starts off. A doctor can read the record once the visit is confirmed, and prescribe after check-in. Access ends when the visit does.
- Mawid checks this on every request. It then calls MedLog's server with a pass that lasts one minute and names one patient and one doctor. The doctor's browser never gets it.
- Patients open their own record in MedLog directly, with a separate 15-minute pass.
- The passes are signed with a key that only the two servers share. It is not the key for Mawid's own sign-in.

## Alternatives

- **Copy records into Mawid:** two versions of medical data to protect and keep in step.
- **Tell MedLog about appointments and consent:** turning sharing off would depend on a message arriving.
- **Give the doctor's browser a pass for MedLog:** it would keep working after the patient stops sharing.
- **Match accounts by email:** Mawid doesn't verify emails, so anyone could claim another person's record.

## Consequences

- When MedLog is down, booking still works and health records return 503.
- A patient who already has a MedLog account gets a new, empty record when they come from Mawid. Joining the two would need proof that both belong to them.
