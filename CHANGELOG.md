# Changelog

## Unreleased

### Added

- MedLog's phone app in a browser, hosted next to the website at https://mawid-medlog-app.onrender.com
- A link to the phone app on the website and in the README
- A title and a short description in the API docs

### Changed

- Without MedLog, the website says that health records are off instead of showing an error with a retry that can't help
- Error messages on the website are in Arabic when the site is in Arabic

## 1.0.0 - 2026-12-25

The first release, live at https://mawid-165w.onrender.com.

### Added

- Project skeleton with PostgreSQL in Docker, a health check, API docs and CI
- Accounts with patient, clinic staff and admin roles, JWT access tokens and single-use refresh tokens
- Docker image, and automatic deployment to Render and Neon together with MedLog
- Clinics, doctors, services, working hours, time off, and public search
- Free start times for a service on a date
- Booking with a 10-minute hold, overlap protection in the database, cancelling, and the clinic's day view
- Fee payments and refunds through Moyasar in test mode
- Doctor accounts, health records shared by the patient for each visit, and prescriptions, through MedLog
- A website in Arabic and English where visitors try a private demo as patient or doctor, without signing up
- Demo data, and the whole system from one `docker compose up`
