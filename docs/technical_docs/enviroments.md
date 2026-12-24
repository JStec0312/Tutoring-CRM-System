# Web API environments

| Environment | Runtime | Uploads |
| --- | --- | --- |
| Local | IDE / local Docker | TutoringManagementSystem/storage / Docker volume api-storage |
| Dev | VPS | api_storage mounted at /app/storage |

Only Local enables Scalar, OpenAPI and Expo localhost CORS. R2 migration is tracked in #187.

## Public email links

Related issue: [#200](https://github.com/JStec0312/Tutoring-CRM-System/issues/200).

Public URLs are configured per environment. Global `appsettings.json` contains no localhost URLs and no fallback email URLs. `appsettings.Local.json` uses Expo web at `http://localhost:8081`. The VPS runs with `ASPNETCORE_ENVIRONMENT=Dev`, which loads `appsettings.Dev.json` from the API image:

| Setting | Local | Dev VPS |
| --- | --- | --- |
| `EmailVerification:ConfirmationUrl` | `http://localhost:8081/confirm-email` | `https://dev.tutoringcrm.pl/confirm-email` |
| `ParentalConsent:ConfirmationUrl` | `http://localhost:8081/parental-consent` | `https://dev.tutoringcrm.pl/parental-consent` |
| `PasswordReset:ResetUrl` | `http://localhost:8081/reset-password` | `https://dev.tutoringcrm.pl/reset-password` |
| `StudentInvitations:FrontendBaseUrl` | `http://localhost:8081` | `https://dev.tutoringcrm.pl` |

Caddy serves the frontend on `https://dev.tutoringcrm.pl` and routes `/api/*` to the backend on the same origin. Email links open frontend pages; the confirmation page calls `GET /api/auth/email/confirm?token=...` after the user confirms.

Deploy the API and web client to activate these defaults and the confirmation page. The API image includes `appsettings.Dev.json`; no server Compose edit is needed for these defaults. Environment variables override the files, so remove any stale localhost overrides from the API service. Custom deployments can map `EmailVerification__ConfirmationUrl`, `ParentalConsent__ConfirmationUrl`, `PasswordReset__ResetUrl` and `StudentInvitations__FrontendBaseUrl` into the service environment. Production deployments must configure their own public URLs. API deployment only replaces the image; it does not upload server Compose or runtime settings.

For email/password students under 16, only the parent receives a verification/consent email. Its link appends `?token=...` to `ParentalConsent:ConfirmationUrl`; the backend provides a read-only `GET /api/auth/parental-consent` and an explicit `POST /api/auth/parental-consent/decision`. The frontend consent page and registration form changes are still pending, so the configured URL reserves that route rather than providing a working page. Opening a link alone never grants consent. `ParentalConsentOptions` has a localhost default when the setting is absent; the Local, Dev and integration-test files explicitly set their own URLs. See [US-001](backend_docs/user_stories/us_001/README.md).

The email and invitation response link to `/invitations/{token}` in the [mobile/web client](https://github.com/JStec0312/Tutoring-CRM-Mobile). That page preserves the invitation during sign-in or registration and sends `POST /api/student-invitations/{token}/accept` only after a student confirms acceptance. Opening the email link alone does not accept an invitation.
