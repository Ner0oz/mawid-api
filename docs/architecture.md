# Architecture

```mermaid
flowchart LR
    app[Patient app or clinic staff] -->|HTTPS, JWT| api[Mawid.Api<br>endpoints, validation, auth]
    api --> domain[Mawid.Domain<br>availability, appointment and refund rules]
    api --> infra[Mawid.Infrastructure<br>EF Core, payments, background jobs]
    infra --> domain
    infra --> db[(PostgreSQL 17)]
    infra -->|look up and refund| moyasar[Moyasar test mode]
    app -->|card details| moyasar
    moyasar -->|webhook| api
```

- **Mawid.Domain** holds the rules and knows nothing about HTTP or the database. A test enforces that.
- **Mawid.Infrastructure** holds the database, the payment gateway and two jobs that run every minute: one expires unpaid holds, the other retries refunds.
- **Mawid.Api** is grouped by feature. Each folder has its endpoints, request types and validation.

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
- Mawid stores a patient's name, phone and email, and nothing medical.

## Decisions

1. [Prevent overlaps with a PostgreSQL exclusion constraint](adr/0001-exclusion-constraint.md)
2. [Ask the gateway instead of trusting webhooks](adr/0002-verify-payments-with-the-gateway.md)
3. [Issue our own JWTs](adr/0003-own-jwt-endpoints.md)
