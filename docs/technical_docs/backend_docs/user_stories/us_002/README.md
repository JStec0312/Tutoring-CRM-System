# US-002 — Sign in and sign out

> As a user, I want to sign in and sign out so that I can securely access my account.

## Scope

An active user logs in with email/password and receives a JWT access token plus an `HttpOnly` refresh-token cookie. The refresh endpoint rotates the token and issues a new access token. Sign-out revokes the current refresh token (or all of a user's active tokens) and clears the cookie.

Native clients use the JSON endpoints below and store refresh tokens in the device secure store. The web and native transports use the same password login handler and token-family rules.

For email/password students under 16, parental consent activates the account and is sufficient for password login; no student email confirmation is required. Students aged 16 or older retain the standard confirmation flow. Registration and consent do not issue a session themselves. See [US-001](../us_001/README.md).

Google sign-in uses the same CRM session issuance after verifying the Google identity. Its endpoints and account flows are documented in [US-073](../us_073/README.md).

## FILES

- Implementation: [Login](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/Login/), [RefreshToken](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/RefreshToken/), [SignOut](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/SignOut/), [SignOutAll](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/SignOutAll/)
- Tests: [Login](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/Login/), [RefreshToken](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/RefreshToken/), [SignOut](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/SignOut/), [SignOutAll](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/SignOutAll/)

## API

| Method | Endpoint | Auth | Result |
| --- | --- | --- | --- |
| POST | `/api/auth/login` | Anonymous | Accepts `{ "email": "...", "password": "..." }` and returns `accessToken` and `expiresAt` with a refresh-token cookie for an active account. |
| POST | `/api/auth/refresh` | Refresh-token cookie | Rotates the refresh token, returns a new access token, replaces the cookie. |
| POST | `/api/auth/sign-out` | Anonymous (cookie-based) | Revokes the presented refresh token when active and deletes the cookie. |
| POST | `/api/auth/sign-out-all` | JWT | Revokes all active refresh tokens for the authenticated account and deletes the cookie. |
| POST | `/api/auth/mobile/login` | Email/password JSON | Returns `accessToken`, `expiresAt`, `refreshToken`, `refreshTokenExpiresAt`; no cookie. |
| POST | `/api/auth/mobile/refresh` | `{ "refreshToken": "..." }` JSON | Returns rotated token pair; no cookie fallback. |
| POST | `/api/auth/mobile/sign-out` | `{ "refreshToken": "..." }` JSON | Idempotent revocation of the presented token; returns `204`. |

## Implementation

- `LoginHandler` verifies the password and account status. An active Google-linked account without a password returns `409 Auth.GoogleAccountHasNoPassword`; the frontend names Google and directs the user to Google sign-in. Other unknown-email or invalid-password attempts return `401 Auth.InvalidCredentials`. Google-linked accounts that also have a password retain normal password validation. No session or refresh cookie is issued for the Google-only error. Valid credentials for an inactive account return `403` with `Auth.InactiveAccount.`.
- After those checks, `LoginSessionIssuer` generates the signed CRM JWT (`sub`, `email`, `jti`, and `role` claims) and stages a refresh token with a new family ID. The login handler saves the refresh token's SHA-256 hash before returning the session. [LoginSessionIssuer](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/Login/LoginSessionIssuer.cs)
- Web login uses `LoginRefreshTokenCookie` to apply the configured cookie name, security attributes, expiry, and path. Web Google sign-in uses the same helper. Native password login returns the token pair in JSON. [LoginRefreshTokenCookie](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/Login/LoginRefreshTokenCookie.cs)
- Refresh tokens form a rotation family: a valid refresh call revokes the old token (`ReplacedByTokenId`) and issues a new one in the same family; a revoked/expired token being reused revokes the rest of the family (reuse detection) before rejecting with `401`.
- Refresh rejects a missing cookie, unknown token, or an inactive/missing account.
- Sign-out is idempotent for a missing, unknown, or already-revoked cookie token; sign-out-all revokes every active refresh token for the authenticated account.
- Web responses keep the refresh token in the configured `HttpOnly` cookie. Native responses carry it in JSON with `Cache-Control: no-store`; only its hash is persisted server-side. Use HTTPS in production; never log/store raw tokens outside device secure storage.
- Mobile login shares existing invalid-credentials/inactive-account errors. Mobile refresh returns `401 Auth.InvalidRefreshToken` for empty, unknown, expired/reused tokens or inactive accounts. Missing required JSON fields return `400`; missing JSON content type/body may return `415`. Access-token validity is unaffected by refresh revocation until JWT expiry.

## Diagram

![Login](diagrams/login.svg)

![Refresh token rotation](diagrams/refresh_token.svg)

![Native session](diagrams/mobile_session.svg)

Native code: [MobileLogin](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/MobileLogin/), [MobileRefreshToken](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/MobileRefreshToken/), [MobileSignOut](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/MobileSignOut/). Tests: [MobileSessionTests](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/Mobile/MobileSessionTests.cs).

The [mobile auth documentation](https://github.com/JStec0312/Tutoring-CRM-Mobile/blob/dev/auth/README.md) describes protected request replay after `401`, session invalidation and web tab synchronization.

## Tests

`Tutoring.IntegrationTests`: login with valid/invalid credentials and inactive accounts, refresh rotation/reuse detection/invalid-token rejection, and sign-out/sign-out-all cookie and revocation behavior.

Native coverage adds JSON/no-cookie transport, no-store response, persisted hash, rotation/family revocation, session-isolated idempotent logout, invalid/expired tokens, inactive accounts, missing body and unchanged web response shape.
