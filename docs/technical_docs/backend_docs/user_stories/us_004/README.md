
> As a user, I want to edit my profile data and password so that my account information stays up to date.

## Scope

An authenticated user can read and update their username. The signed-in password change verifies the current password. The reset-token flow continues to support users who cannot sign in.

## FILES

- Implementation: [UpdateProfile](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Users/UpdateProfile/), [RequestPasswordReset](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/RequestPasswordReset/), [ResetPassword](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/ResetPassword/)
- Tests: [UpdateProfile](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Users/UpdateProfile/), [RequestPasswordReset](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/RequestPasswordReset/), [ResetPassword](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/ResetPassword/)

## API

| Method | Endpoint | Auth | Result |
| --- | --- | --- | --- |
| GET | `/api/users/me/profile` | JWT | Returns the username for the authenticated account. |
| PUT | `/api/users/me/profile` | JWT | Updates the username for the authenticated account, returns `204 No Content`. |
| PUT | `/api/users/me/password` | JWT | Verifies `currentPassword`, applies the password policy to `newPassword` and returns `204 No Content`. An incorrect current password returns `400 Auth.IncorrectCurrentPassword`. |
| POST | `/api/auth/password-reset/request` | Anonymous | Returns `204 No Content` for password accounts, unknown emails, and inactive accounts. Active Google-linked accounts without a password return `409 Auth.GoogleAccountHasNoPassword` and receive no reset email. |
| POST | `/api/auth/password-reset` | Anonymous (reset token) | Sets a new password for a valid, unused, unexpired token, returns `204 No Content`. |

## Implementation

- Profile updates preserve the username when omitted. The endpoint checks username uniqueness against other accounts. First name, last name and phone number are no longer collected or returned.
- `RemoveAccountPersonalDetails` drops these three columns from `UserAccounts` and removes `FirstName` from existing registration and password reset outbox payloads. Queued email tokens are preserved. Rolling back recreates empty columns; it does not restore deleted data.
- A signed-in password change saves the new hash and revokes active refresh and unused password reset tokens in the same transaction. Existing access tokens expire on their original schedule.
- `RequestPasswordResetHandler` invalidates a user's other active reset tokens and creates a new one, saved with a `PasswordResetRequested` outbox event in the same transaction. It responds identically for unknown emails and inactive accounts to avoid leaking account existence.
- Before invalidating or generating tokens, an active account with no password and an existing Google link raises `GoogleAccountHasNoPasswordException`. The frontend directs the user to Google sign-in. Google-linked accounts that already have a password retain normal reset behavior. This explicit response reveals Google-only account status for an active matching email; unknown and inactive accounts still return `204`.
- The outbox/RabbitMQ/email pipeline mirrors registration: `OutboxProcessor` → RabbitMQ → `EmailConsumer` → `EmailEventDispatcher` → `SmtpMailer`.
- The email handler reads the frontend page URL from `PasswordReset:ResetUrl` and appends the encoded token. The local default targets Expo Web at `http://localhost:8081/reset-password`. Override it with `PasswordReset__ResetUrl` when deploying.
- `ResetPasswordHandler` validates the token hash, enforces the password policy, then changes the password, marks the token used, revokes all of the user's active refresh tokens (forces re-login everywhere), and invalidates the user's other active reset tokens.
- Invalid, expired, or already-used reset tokens return `401 Auth.InvalidPasswordResetToken`.

## Diagram

![Update profile](diagrams/update_profile.svg)

![Password reset](diagrams/password_update.svg)

## Tests

`Tutoring.IntegrationTests`: profile update requiring authentication, successful update, username/phone conflicts; password-reset request token/outbox creation, the configured URL in the rendered email, inactive/unknown-account handling, rejection of Google-only accounts without token/outbox writes, and normal resets for Google-linked accounts with passwords; password reset with valid/used/unknown/expired/invalidated tokens, policy violations, and refresh-token/reset-token invalidation side effects.
