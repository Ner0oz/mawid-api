# Deployment

The API runs on Render and the database on Neon, both on free plans. After CI passes on `main`, `.github/workflows/deploy.yml` applies the migrations, starts a deploy on Render, and waits until `/version` reports the new commit and `/health` succeeds.

The deploy job is skipped until the `API_URL` variable in step 3 exists.

## First-time setup

### 1. Neon

1. Create a project with **PostgreSQL 17**, in the Frankfurt region if it is offered, so it is close to the API.
2. Open **Connect** and copy the connection string in **.NET** format. Turn connection pooling off, because migrations need a direct connection.

### 2. Render

1. Choose **New > Blueprint** and pick this repository. Render reads `render.yaml`.
2. When asked for `ConnectionStrings__Mawid`, paste the Neon connection string. Render generates the token signing key itself.
3. When the service exists, copy its address (`https://....onrender.com`) and, under **Settings > Deploy**, its deploy hook URL.

### 3. GitHub

In the repository, open **Settings > Secrets and variables > Actions** and add:

| Kind | Name | Value |
| --- | --- | --- |
| Secret | `DATABASE_CONNECTION_STRING` | The Neon connection string |
| Secret | `RENDER_DEPLOY_HOOK_URL` | The deploy hook URL |
| Variable | `API_URL` | The service's address, with no `/` at the end |

Add `API_URL` last, because it switches deployment on. The next merge to `main` deploys.

The connection string and the deploy hook URL are secrets. Never put them in a file, an issue or a chat.

## Rolling back

Revert the pull request and merge the revert. Migrations are not undone, so a change that removes or renames a column needs two releases: first stop using the column, then remove it.

## Demo data on the live API

After the first successful deploy, set `Demo__Seed` to `true` under **Environment** on Render to add three made-up clinics. No accounts are created unless `Demo__Password` is also set. Leave that one out on a public address: it would create an admin account with that password.
