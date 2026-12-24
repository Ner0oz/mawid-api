# Changelog

## Unreleased

### Added

- Project skeleton with PostgreSQL in Docker, a health check, API docs and CI
- Accounts with patient, clinic staff and admin roles, JWT access tokens and single-use refresh tokens
- Docker image and automatic deployment to Render and Neon
- Clinics, doctors, services, working hours, time off, and public search
- Free start times for a service on a date
- Booking with a 10-minute hold, overlap protection in the database, cancelling, and the clinic's day view
- Fee payments and refunds through Moyasar in test mode
- Doctor accounts, health records shared by the patient for each visit, and prescriptions, through MedLog
- Demo data, and the whole system from one `docker compose up`
