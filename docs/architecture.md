# Architecture

```mermaid
flowchart LR
    app[Patients, doctors and clinic staff] -->|HTTPS, JWT| api[Mawid.Api<br>endpoints, validation, auth]
    api --> domain[Mawid.Domain<br>availability, appointment and refund rules]
    api --> infra[Mawid.Infrastructure<br>EF Core, payments, background jobs]
    infra --> domain
    infra --> db[(PostgreSQL 17)]
    infra -->|look up and refund| moyasar[Moyasar test mode]
    app -->|card details| moyasar
    moyasar -->|webhook| api
    api -->|1-minute visit pass| medlog[MedLog<br>medicines and readings]
    app -->|15-minute patient pass| medlog
```

- **Mawid.Domain** holds the rules and knows nothing about HTTP or the database. A test enforces that.
- **Mawid.Infrastructure** holds the database, the payment gateway and three jobs that run every minute: they expire unpaid holds, retry refunds and delete demo visitors after 24 hours.
- **Mawid.Api** is grouped by feature. Each folder has its endpoints, request types and validation.
- **web** is the React website. The Docker image builds it and the API serves it, so both share one address. A patient's browser also calls MedLog directly, with the patient pass.

## How a visit is booked

```mermaid
sequenceDiagram
    actor Patient
    participant API
    participant DB as PostgreSQL
    participant Moyasar
    Patient->>API: POST /appointments
    API->>DB: insert, Held for 10 minutes
    alt someone else has the time
        DB-->>API: exclusion violation
        API-->>Patient: 409 Conflict
    else the time is free
        API-->>Patient: 201 Created
    end
    Patient->>API: POST /appointments/{id}/payments
    API-->>Patient: amount and form settings
    Patient->>Moyasar: card details
    Moyasar-->>Patient: payment id
    Patient->>API: POST /payments/{id}/verify
    API->>Moyasar: what happened to this payment?
    Moyasar-->>API: paid, amount, currency
    API->>DB: Confirmed
    API-->>Patient: confirmed appointment
```

## How a doctor opens a health record

```mermaid
sequenceDiagram
    actor Patient
    actor Doctor
    participant Mawid
    participant MedLog
    Patient->>Mawid: share my record for this visit
    Doctor->>Mawid: GET /appointments/{id}/health-record
    Mawid->>Mawid: own visit? shared? not over?
    Mawid->>MedLog: record, with a pass for this patient
    MedLog-->>Mawid: medicines and readings
    Mawid-->>Doctor: record
    Doctor->>Mawid: POST /appointments/{id}/prescriptions
    Mawid->>MedLog: prescribe
    alt it may clash with a current medicine
        MedLog-->>Mawid: warnings, nothing saved
        Mawid-->>Doctor: 409 with the warnings
        Doctor->>Mawid: send again and accept
    end
    MedLog->>MedLog: plan the doses
```

## Appointment states

```mermaid
stateDiagram-v2
    [*] --> Held
    [*] --> Confirmed: free visit
    Held --> Confirmed: paid
    Held --> Expired: 10 minutes pass
    Held --> Cancelled
    Confirmed --> Cancelled
    Confirmed --> CheckedIn
    Confirmed --> NoShow
    CheckedIn --> Completed
```

## Conventions

- Times are stored and returned in UTC. Working hours are in Riyadh time.
- Money is a whole number of halalas.
- Every error is a `ProblemDetails` response.
- Data that belongs to someone else is `404`, never `403`, so its existence stays private.
- Mawid stores a patient's name, phone and email, and nothing medical. Health records pass through and are never saved or logged.

## Decisions

1. [Prevent overlaps with a PostgreSQL exclusion constraint](adr/0001-exclusion-constraint.md)
2. [Ask the gateway instead of trusting webhooks](adr/0002-verify-payments-with-the-gateway.md)
3. [Issue our own JWTs](adr/0003-own-jwt-endpoints.md)
4. [Keep health records in MedLog and decide access here](adr/0004-health-records-stay-in-medlog.md)
