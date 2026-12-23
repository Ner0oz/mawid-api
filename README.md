# Mawid

[![CI](https://github.com/Ner0oz/mawid-api/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Ner0oz/mawid-api/actions/workflows/ci.yml)

Mawid (موعد, "appointment") is a clinic appointment API built with ASP.NET Core 10 and PostgreSQL 17. Patients will be able to find a doctor, hold a time slot and pay the consultation fee; clinic staff will manage doctors, schedules and the day's appointments.

**Status:** all planned features are built. Payments run in test mode only.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (the version is pinned in `global.json`)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)

## Run it

First-time setup, in PowerShell. This creates your own token signing key and keeps it outside the repository:

```powershell
$bytes = New-Object byte[] 48
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String($bytes)) --project src/Mawid.Api | Out-Null
dotnet tool restore
```

Then start PostgreSQL, apply the migrations and run the API:

```sh
docker compose up -d --wait
dotnet ef database update --project src/Mawid.Infrastructure --startup-project src/Mawid.Api
dotnet run --project src/Mawid.Api --launch-profile http
```

| URL | What it is |
| --- | --- |
| http://localhost:5166/scalar | API documentation |
| http://localhost:5166/openapi/v1.json | OpenAPI document |
| http://localhost:5166/health | `200` when the API can reach the database, `503` when it can't |

`docker compose down` stops PostgreSQL and keeps its data. Add `-v` to delete the data too.

The database password in `docker-compose.yml` and `appsettings.Development.json` is for local use only. Real secrets belong in `dotnet user-secrets` or environment variables, never in Git.

## Accounts

| Route | What it does |
| --- | --- |
| `POST /api/v1/auth/register` | Creates a patient account |
| `POST /api/v1/auth/login` | Returns an access token (15 minutes) and a refresh token (14 days) |
| `POST /api/v1/auth/refresh` | Swaps a refresh token for a new pair; each one works once |
| `GET /api/v1/me` | Returns the signed-in user's profile |

Register and login share a limit of 5 requests a minute per IP address. Refresh tokens are stored only as SHA-256 hashes, and every error is a `ProblemDetails` response.

## Clinics and doctors

| Route | Who |
| --- | --- |
| `GET /api/v1/clinics?city=&specialty=` and `GET /api/v1/clinics/{id}` | Anyone |
| `GET /api/v1/doctors/{id}/availability?serviceId=&date=2027-01-15` | Anyone |
| `POST /api/v1/clinics` | Admin |
| `PUT /api/v1/clinics/{id}`, `POST /api/v1/clinics/{id}/doctors` | Staff of the clinic |
| `POST /api/v1/doctors/{id}/services`, `PUT .../working-hours`, `POST .../time-off` | Staff of the clinic |

Staff of another clinic get `404`, not `403`, so nobody can probe for other clinics' data.

### Create the first admin

No endpoint can create an admin, on purpose. Register an account, then run this in the database, for example in Neon's SQL editor, and log in again:

```sql
UPDATE user_roles SET role_id = (SELECT id FROM roles WHERE name = 'Admin')
WHERE user_id = (SELECT id FROM users WHERE email = 'you@example.com');
```

## Appointments

| Route | Who |
| --- | --- |
| `POST /api/v1/appointments` | Patient |
| `GET /api/v1/appointments/mine` | Patient |
| `GET /api/v1/appointments/{id}`, `POST .../cancel` | The patient, or staff of the clinic |
| `POST /api/v1/appointments/{id}/status` | Staff of the clinic |
| `GET /api/v1/clinics/{id}/appointments?date=&doctorId=` | Staff of the clinic |

Booking holds the time for 10 minutes. Two PostgreSQL exclusion constraints guarantee that neither a doctor nor a patient is ever in two visits at once, even when requests arrive together. An `Idempotency-Key` header makes retries safe.

## Payments

The consultation fee is paid with mada, Visa or Mastercard through Moyasar in test mode, confirmed by the app or by webhook, and refunded when the rules allow. [docs/payments.md](docs/payments.md) explains the flow and the setup.

## Test it

```sh
dotnet test --solution Mawid.sln
```

Docker must be running: the integration tests start their own temporary PostgreSQL container, separate from the one in `docker-compose.yml`.

To run only the unit tests, which don't need Docker:

```sh
dotnet test --project tests/Mawid.UnitTests
```

## Layout

| Project | Contents |
| --- | --- |
| `src/Mawid.Api` | Endpoints and startup |
| `src/Mawid.Domain` | Entities and scheduling rules, with no database or web dependencies |
| `src/Mawid.Infrastructure` | EF Core and PostgreSQL |
| `tests/Mawid.UnitTests` | Fast tests of the domain |
| `tests/Mawid.IntegrationTests` | HTTP tests against the API and a real PostgreSQL |

## CI and deployment

GitHub Actions runs `.github/workflows/ci.yml` on every pull request and every push to `main`: restore, formatting check, build with warnings as errors, all tests with coverage, then a Docker image build.

After CI passes on `main`, `.github/workflows/deploy.yml` applies the database migrations and deploys to Render. [docs/deployment.md](docs/deployment.md) has the setup. The free plan sleeps when idle, so the first request after a while takes about a minute.
