# Mawid

[![CI](https://github.com/Ner0oz/mawid-api/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Ner0oz/mawid-api/actions/workflows/ci.yml)

Mawid (موعد, "appointment") is a clinic appointment API built with ASP.NET Core 10 and PostgreSQL 17. Patients will be able to find a doctor, hold a time slot and pay the consultation fee; clinic staff will manage doctors, schedules and the day's appointments.

**Status:** milestone 1, the project skeleton. There are no booking features yet. The API serves a health check and its own documentation.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (the version is pinned in `global.json`)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)

## Run it

```sh
docker compose up -d --wait
dotnet run --project src/Mawid.Api --launch-profile http
```

| URL | What it is |
| --- | --- |
| http://localhost:5166/scalar | API documentation |
| http://localhost:5166/openapi/v1.json | OpenAPI document |
| http://localhost:5166/health | `200` when the API can reach the database, `503` when it can't |

`docker compose down` stops PostgreSQL and keeps its data. Add `-v` to delete the data too.

The database password in `docker-compose.yml` and `appsettings.Development.json` is for local use only. Real secrets belong in `dotnet user-secrets` or environment variables, never in Git.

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

## CI

GitHub Actions runs `.github/workflows/ci.yml` on every pull request and every push to `main`: restore, formatting check, build with warnings as errors, then all tests with coverage.
