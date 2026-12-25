# Mawid

[![CI](https://github.com/Ner0oz/mawid-api/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Ner0oz/mawid-api/actions/workflows/ci.yml)

Mawid (موعد, "appointment") is a clinic appointment API built with ASP.NET Core 10 and PostgreSQL 17. Patients find a doctor, hold a time and pay the consultation fee. Clinic staff manage doctors, schedules and the day's appointments.

**[Try it live](https://mawid-165w.onrender.com)**, as the patient and as the doctor. No sign-up. The site opens in Arabic, or [in English with this link](https://mawid-165w.onrender.com/?lang=en). It runs on free hosting that sleeps when idle, so the first visit can take a minute or two. The patients' phone app is [online too](https://mawid-medlog-app.onrender.com), in Arabic.

[![The start page with a button for the patient and one for the doctor](docs/images/home.png)](https://mawid-165w.onrender.com)

| The doctor is warned before prescribing | The patient sees the result |
| --- | --- |
| ![A warning that aspirin and warfarin together raise the risk of bleeding](docs/images/prescribe.png) | ![Today's doses, current medicines and charts of blood pressure and glucose](docs/images/health.png) |

- **No double bookings.** The database itself refuses overlapping visits. A test sends 20 overlapping requests at once, and exactly one succeeds.
- **Payments that survive real life.** Late, repeated, wrong or cancelled payments are refunded, and refunds are retried when the gateway is down. Test mode only.
- **Tested against the real thing.** Integration tests make HTTP calls to the running API with a real PostgreSQL in Docker.
- **Health records only with consent.** For each visit, the patient chooses whether the doctor can see their [MedLog](https://github.com/Ner0oz/Medlog) record. Access ends with the visit.
- **Little personal data.** Name, phone and email. Medical data stays in MedLog.

## Run it

You need [Docker Desktop](https://www.docker.com/products/docker-desktop/).

```sh
docker compose up --build
```

Then open http://localhost:8080/scalar for the API docs. The demo data has three clinics and these accounts, all with the password `demo-password`:

| Email | Role |
| --- | --- |
| `patient@demo.example` | Patient |
| `staff@demo.example` | Staff of Olaya Family Clinic |
| `doctor@demo.example` | Dr Huda Salem at Olaya Family Clinic |
| `admin@demo.example` | Admin |

[Mawid.http](src/Mawid.Api/Mawid.http) books a visit step by step in Visual Studio. `docker compose down -v` removes everything.

### The website, with MedLog

This also starts [MedLog](https://github.com/Ner0oz/Medlog), from a copy next to this folder. Open http://localhost:8080 and choose **Try as patient** or **Try as doctor**:

```sh
git clone https://github.com/Ner0oz/Medlog.git ../Medlog
docker compose -f docker-compose.yml -f docker-compose.medlog.yml up --build
```

Every visitor gets a private patient, doctor and clinic with sample data, deleted after 24 hours. The website is in Arabic and English.

If you ran Mawid before this was added, run `docker compose down -v` first to get the new demo accounts. It deletes the local database.

## How it works

[docs/architecture.md](docs/architecture.md) has the diagrams. The main decisions:

- [Prevent overlaps with a PostgreSQL exclusion constraint](docs/adr/0001-exclusion-constraint.md)
- [Ask the gateway instead of trusting webhooks](docs/adr/0002-verify-payments-with-the-gateway.md)
- [Issue our own JWTs](docs/adr/0003-own-jwt-endpoints.md)
- [Keep health records in MedLog and decide access here](docs/adr/0004-health-records-stay-in-medlog.md)

| Project | Contents |
| --- | --- |
| `src/Mawid.Api` | Endpoints, validation and sign-in, grouped by feature |
| `web` | The website: React and TypeScript, served by the API |
| `src/Mawid.Domain` | Scheduling, appointment and refund rules, with no database or web dependencies |
| `src/Mawid.Infrastructure` | EF Core, payments and background jobs |
| `tests/Mawid.UnitTests` | Fast tests of the rules |
| `tests/Mawid.IntegrationTests` | HTTP tests against the API and a real PostgreSQL |

## Endpoints

All routes start with `/api/v1`.

| Route | Who |
| --- | --- |
| `POST /auth/register`, `/auth/login`, `/auth/refresh` | Anyone |
| `GET /me` | Signed in |
| `GET /clinics?city=&specialty=`, `GET /clinics/{id}` | Anyone |
| `GET /doctors/{id}/availability?serviceId=&date=` | Anyone |
| `POST /clinics`, `PUT /doctors/{id}/account` | Admin |
| `PUT /clinics/{id}`, `POST /clinics/{id}/doctors` | Staff of the clinic |
| `POST /doctors/{id}/services`, `PUT /doctors/{id}/working-hours`, `POST /doctors/{id}/time-off` | Staff of the clinic |
| `GET /clinics/{id}/appointments?date=&doctorId=` | Staff of the clinic |
| `POST /appointments`, `GET /appointments/mine` | Patient |
| `GET /appointments/{id}`, `POST /appointments/{id}/cancel` | The patient or staff of the clinic. The doctor can only read it |
| `POST /appointments/{id}/status` | Staff of the clinic, or the visit's doctor |
| `GET /appointments/assigned?date=` | Doctor |
| `POST /me/medlog-token`, `PUT /appointments/{id}/record-sharing` | Patient |
| `GET /appointments/{id}/health-record`, `POST /appointments/{id}/prescriptions` | The visit's doctor, while the patient shares |
| `POST /appointments/{id}/payments`, `POST /payments/{id}/verify` | Patient |
| `POST /webhooks/moyasar` | Moyasar |
| `GET /demo/status`, `POST /demo/sessions` | Anyone, when `Demo:Sessions` is on |

Register and login share a limit of 5 requests a minute per IP address. Send an `Idempotency-Key` header with a booking to make retries safe. [docs/payments.md](docs/payments.md) explains payments and how to try them.

## Work on it

You also need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The version is pinned in `global.json`.

Once, in PowerShell, create your own token signing key. It is kept outside the repository:

```powershell
$bytes = New-Object byte[] 48
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String($bytes)) --project src/Mawid.Api | Out-Null
dotnet tool restore
```

Then run the API at http://localhost:5166/scalar:

```sh
docker compose up -d --wait postgres
dotnet ef database update --project src/Mawid.Infrastructure --startup-project src/Mawid.Api
dotnet run --project src/Mawid.Api --launch-profile http
```

To work on the website, keep both systems running in Docker as above, then open http://localhost:5173:

```sh
cd web
npm ci
npm run dev
```

Run the tests, with Docker running:

```sh
dotnet test --solution Mawid.sln
```

The unit tests alone don't need Docker: `dotnet test --project tests/Mawid.UnitTests`.

### Create an admin without the demo data

No endpoint can create an admin, on purpose. Register an account, run this in the database, and log in again:

```sql
UPDATE user_roles SET role_id = (SELECT id FROM roles WHERE name = 'Admin')
WHERE user_id = (SELECT id FROM users WHERE email = 'you@example.com');
```

## CI and deployment

Every pull request is checked for formatting, built with warnings as errors, tested with coverage, and built as a Docker image. After a merge, once the checks pass on `main`, Render deploys the new version, which updates its database when it starts. [docs/deployment.md](docs/deployment.md) has the setup.

The free plan sleeps when idle, so the first visit after a while takes a minute or two.
