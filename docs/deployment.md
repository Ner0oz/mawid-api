# Deployment

Mawid with its website, and [MedLog](https://github.com/Ner0oz/Medlog), run on Render. Their databases are on Neon. Everything is on free plans.

`render.yaml` describes both services, and a static site with MedLog's phone app in a browser. After a merge to `main`, Render waits for the CI checks to pass and then deploys. The new version updates its database when it starts. If it can't start, the old one keeps running.

## Setup

### 1. Neon

1. Sign up at [neon.com](https://neon.com). Stay on the free plan.
2. Create two projects with **PostgreSQL 17 or 18**, called `mawid` and `medlog`, in the Frankfurt region if it is offered.
3. In each project, open **Connect**, turn connection pooling **off**, and choose the **.NET** format. That is the connection string. It starts with `Host=` and ends with a `;`.

### 2. Render

1. Sign up at [render.com](https://render.com) with GitHub. Don't add a payment method: without one, Render pauses free services at the limits instead of charging.
2. Choose **New > Blueprint** and pick `mawid-api`. If Render asks which repositories it may use, allow `mawid-api` and `Medlog`.
3. Paste the two connection strings when asked:

   | Name | Value |
   | --- | --- |
   | `ConnectionStrings__Mawid` | From the `mawid` project |
   | `ConnectionStrings__Default` | From the `medlog` project |

4. Apply. When both services are live, open the address of `mawid`. MedLog's phone app is at the address of `mawid-medlog-app`.

The connection strings are passwords. Never put them in a file, an issue or a chat.

## If a deploy fails

Open the failed deploy and look for "Unhandled exception" in its log.

| Message | Fix |
| --- | --- |
| `Format of the initialization string does not conform to specification` | The connection string has something extra before `Host=` or after the last `;`. Correct it under **Environment**, then save and deploy. |
| `Connection string 'Mawid' is not configured` | Render only asks for the connection strings the first time a Blueprint runs. If that run stopped halfway, add `ConnectionStrings__Mawid` under **Environment** yourself. |

When `mawid-medlog` fails, Render cancels `mawid` too. Fix the first one, then use **Manual sync** on the Blueprint.

## Free plan limits

- A service sleeps after 15 minutes without visitors and takes about a minute to wake. The website wakes MedLog as soon as it opens, and tells the visitor why they are waiting.
- The phone app's site never sleeps. It wakes MedLog and shows a window while the visitor waits.
- Both services share 750 hours a month, and only use them while awake. The phone app's site uses none. If they run out, Render pauses them until the next month.

## Rolling back

Revert the pull request and merge the revert. Migrations are not undone, so a change that removes or renames a column needs two releases: first stop using the column, then remove it.

## Demo accounts

Never set `Demo__Password` on a public address. It would create accounts, in Mawid even an admin, with that password. The website doesn't need it: every visitor gets private accounts without passwords.
