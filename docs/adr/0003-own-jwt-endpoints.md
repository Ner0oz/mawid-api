# 3. Issue our own JWTs

**Status:** accepted

## Problem

The API needs sign-in that works for a mobile app. ASP.NET Core Identity offers ready-made endpoints with `MapIdentityApi`, but their tokens use a private format, not JWT.

## Decision

Identity stores the users, password hashes and roles. Our own endpoints issue 15-minute JWT access tokens and 14-day refresh tokens. A refresh token is random, works once, and is stored only as a SHA-256 hash.

## Alternatives

- **`MapIdentityApi`:** less code, but other services can't read its tokens, and it adds endpoints Mawid doesn't need.
- **An external identity provider:** the better choice for a real clinic product. It would hide the part this project is meant to show.

## Consequences

- An access token can't be revoked. It keeps working for up to 15 minutes, and so does an old role.
- A refresh token is used up by one conditional `UPDATE`, so two requests with the same token can't both succeed.
