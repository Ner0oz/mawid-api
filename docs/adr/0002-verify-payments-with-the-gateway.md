# 2. Ask the gateway instead of trusting webhooks

**Status:** accepted

## Problem

The app and Moyasar both report that a payment finished. Either report can be missing, late, repeated or forged. The payment itself is created in the patient's browser, so its amount can't be trusted either.

## Decision

Both reports only say which payment to look at. One piece of code then asks Moyasar for it and checks our payment id, the amount and the currency while holding a lock on the appointment. Money that can't confirm the visit is recorded as `RefundPending` and refunded.

## Alternatives

- **Trust the webhook body after checking its secret:** one leaked secret would confirm unpaid visits.
- **Store webhook bodies and process them later:** adds a queue, and keeps cardholder names and the secret in our database.

## Consequences

- Reports can arrive in any order and any number of times.
- The webhook makes one call to Moyasar before it answers. If that fails it returns an error, and Moyasar sends the event again.
- A refund survives a crash or an outage, because the intention is saved before the call and a job retries it.
