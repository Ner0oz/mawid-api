# Payments

Fees are paid through [Moyasar](https://docs.moyasar.com) in test mode. No real money moves, and the API refuses to start with live keys.

## How it works

1. `POST /api/v1/appointments/{id}/payments` returns what Moyasar's form needs, including our payment id as metadata.
2. The form takes the card details and sends them straight to Moyasar. They never reach this API.
3. The app calls `POST /api/v1/payments/{id}/verify` with the id Moyasar returned.
4. Moyasar also calls `POST /api/v1/webhooks/moyasar`, which covers an app that lost its connection.

Steps 3 and 4 run the same code. It asks Moyasar for the payment, checks our id, the amount and the currency, and confirms the appointment. It is safe to run in any order and any number of times.

| What happens | Result |
| --- | --- |
| The money arrives after the hold ran out | Refunded |
| The amount or currency is wrong | Refunded, and the visit stays on hold |
| The same visit is paid twice | The second payment is refunded |
| The patient cancels more than 24 hours before | Refunded |
| The patient cancels later than that, or doesn't come | The clinic keeps the fee |
| The clinic cancels | Refunded |
| Moyasar is unreachable during a refund | Tried again every minute |

Webhook bodies are not stored. They hold the cardholder's name and the webhook secret, and Moyasar can always be asked again.

## Setup

1. Create a Moyasar account and copy the **test** keys (`pk_test_...` and `sk_test_...`).
2. Choose a webhook secret of at least 16 random characters.
3. Set the three values. On your own computer:

   ```sh
   dotnet user-secrets set "Moyasar:PublishableKey" "pk_test_..." --project src/Mawid.Api
   dotnet user-secrets set "Moyasar:SecretKey" "sk_test_..." --project src/Mawid.Api
   dotnet user-secrets set "Moyasar:WebhookSecret" "..." --project src/Mawid.Api
   ```

   On Render, set `Moyasar__PublishableKey`, `Moyasar__SecretKey` and `Moyasar__WebhookSecret` under **Environment**.
4. In Moyasar's dashboard, add a webhook for `https://<your address>/api/v1/webhooks/moyasar` with the same secret and the `payment_paid`, `payment_failed`, `payment_refunded` and `payment_voided` events. If Moyasar asks for a verification code, it is in the API's logs.

Without the keys everything else works, and starting a payment returns `503`.

## Try it

Open `/pay.html`, paste a patient's access token and the id of a held appointment, and pay with a [test card](https://docs.moyasar.com/guides/card-payments/test-cards). The mada card `4201 3201 1111 1010` is approved.
