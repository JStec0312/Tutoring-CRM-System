# US-001 — Account registration

> As a new user, I want to create an account as a tutor or student so that I can start using the system.

## Scope

A new user registers with email/password as a Student or Tutor. The account starts as `PendingActivation`; the account, role-specific entity (`Student`/`Tutor`), verification request and outbox event are saved together. Mail is sent asynchronously through the outbox/RabbitMQ pipeline.

Student registration requires an explicit `is16OrOlder` answer. Exactly one verification path is created:

| Registration | Recipient | Activation |
| --- | --- | --- |
| Student under 16 | Parent or legal guardian | Explicit acceptance of parental consent activates the student account. |
| Student aged 16 or older | Student | Confirmation of the student's email activates the account. |
| Tutor | Tutor | Confirmation of the tutor's email activates the account. |

The under-16 branch requires a valid `parentEmail` different from the student's email. It creates no student email verification token and sends no standard student confirmation email. Parent acceptance does not verify ownership of the student's email or create a parent account or access link. Related issue: [#214](https://github.com/JStec0312/Tutoring-CRM-System/issues/214). Parent account registration is documented in [US-075](../us_075/README.md); Google registration is documented separately in [US-073](../us_073/README.md).

## FILES

- API: [RegisterStudent](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/RegisterStudent/), [RegisterTutor](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/RegisterTutor/), [ConfirmEmail](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/ConfirmEmail/), [GetParentalConsent](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/GetParentalConsent/), [DecideParentalConsent](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/DecideParentalConsent/).
- Domain: [UserAccount](../../../../../TutoringManagementSystem/Tutoring.Domain/Identity/UserAccount.cs), [ParentalConsentStatus](../../../../../TutoringManagementSystem/Tutoring.Domain/Identity/ParentalConsentStatus.cs).
- Persistence and messaging: [ParentalConsent](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Authentication/ParentalConsent/), [token mapping](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Persistence/Configurations/ParentalConsentRequestConfiguration.cs), [email handler](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Mailing/Handlers/ParentalConsentRequestedEmailHandler.cs), [email template](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Mailing/Templates/ParentalConsentRequestedEmailTemplate.cs).
- Tests: [RegisterStudent](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/RegisterStudent/), [RegisterTutor](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/RegisterTutor/), [ConfirmEmail](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/ConfirmEmail/), [domain consent tests](../../../../../TutoringManagementSystem/Tutoring.UnitTest/Identity/StudentRegistrationConsentTests.cs).

## API

| Method | Endpoint | Auth | Result |
| --- | --- | --- | --- |
| POST | `/api/auth/register/student` | Anonymous | Creates a pending Student account, returns `201 Created`. |
| POST | `/api/auth/register/tutor` | Anonymous | Creates a pending Tutor account, returns `201 Created`. |
| GET | `/api/auth/email/confirm?token=...` | Anonymous | Confirms the email and activates the account. |
| GET | `/api/auth/parental-consent?token=...` | Anonymous, consent token | Returns the student email and versioned consent text without recording a decision. |
| POST | `/api/auth/parental-consent/decision` | Anonymous, consent token | Accepts or declines consent; accepting activates the student's account. Returns `204`. |

Student registration accepts `{ email, password, userName, is16OrOlder, parentEmail? }` and returns `{ userId, parentalConsentRequired }`. The response flag is true only for the under-16 branch. Tutor registration keeps its existing contract.

The consent GET response contains `{ studentEmail, consentText, consentVersion }` and uses `Cache-Control: no-store`. The parent decision body is `{ token, accepted, consentVersion }`; `accepted` must explicitly be true or false. The POST response also disables caching and does not issue login credentials.

| Rejection | Result |
| --- | --- |
| Missing age declaration; missing, same or over-320-character parent email for an under-16 student | `400 Request.Invalid` from handler/domain argument validation. |
| Malformed email address | `422` from the existing email value object. |
| Duplicate account email or username | Existing `409` conflict response. |
| Unknown, expired or consumed consent token; account no longer awaiting consent; outdated consent version | `400 Request.Invalid`. |
| Missing decision or invalid HTTP field lengths | `400`; request validation can return the framework validation response. |

An invalid consent decision does not consume the token or activate the account. Existing email confirmation keeps its `401 Auth.InvalidEmailVerificationToken` response for unknown, expired or used email tokens. A parent consent token cannot be used at that endpoint.

## Implementation

- Registration validates email and username uniqueness and the password policy before creating the account. Student age and parent email rules are enforced server-side in `DeclareStudentAge`; the declaration cannot be changed through that method after registration.
- One EF Core transaction saves the `UserAccount` (`PendingActivation`), the role-specific entity and exactly one verification path. Tutors and students aged 16 or older get an `EmailVerificationToken` (SHA-256 hash only) and a `UserRegistered` outbox message. Under-16 students get a `ParentalConsentRequest` (SHA-256 hash only, valid for 24 hours) and a `ParentalConsentRequestedEvent` outbox message sent to the parent.
- `AssignRole` is called with `UserRole.Student` or `UserRole.Tutor` on the new account.
- `OutboxProcessor` publishes the outbox event to RabbitMQ; `EmailConsumer` routes it through `EmailEventDispatcher`. `UserRegisteredEmailHandler` sends the standard confirmation email; `ParentalConsentRequestedEmailHandler` sends the consent request to the parent. Both use `SmtpMailer` (Mailpit locally). Raw tokens travel in the outbox/email payload; verification tables store their hashes.
- `GET /api/auth/email/confirm` looks up the token by hash; unknown, expired, or already-used tokens return `401 Auth.InvalidEmailVerificationToken`. A valid token activates the account and marks the token used.
- A pending account cannot log in — see [US-002](../us_002/README.md). For an under-16 student, accepting parental consent is sufficient for later password login; there is no second confirmation by the student.
- Parent acceptance records the consent version and UTC decision time, then activates the account. Refusal records the decision and leaves the account pending. The link can be consumed only once, including concurrent submissions. No parent account or parent/student access link is created. The student's own email is not verified by this flow.
- `ConfirmEmailHandler` and the existing activation method retain their original behavior. The under-16 branch never creates a token for that endpoint.
- The read-only GET and decision POST have separate controllers, contracts and handlers. The decision handler conditionally consumes an unused, unexpired token and saves the account decision in one transaction. Concurrent decisions can therefore commit only once; a later submission is rejected.

## Configuration and delivery status

`ParentalConsent:ConfirmationUrl` identifies the frontend consent page; the mail handler appends `?token=...`. Environment-specific settings and deployment overrides are listed in [Web API environments](../../../enviroments.md). The decision text and its version are defined by [ParentalConsentText](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Authentication/ParentalConsent/ParentalConsentText.cs).

The [AddStudentParentalConsent migration](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Persistence/Migrations/20261224125452_AddStudentParentalConsent.cs) adds the age declaration, parent email, consent decision fields and `ParentalConsentRequests` table. Existing accounts keep their status, receive `NotRequired` consent state and have no inferred age declaration. The migration has been generated but has not been applied during this work.

The backend implements the email/password student flow. The [mobile/web client](https://github.com/JStec0312/Tutoring-CRM-Mobile/blob/dev/docs/mobile/auth/README.md) now connects the age/parent fields, registration result handling and public `/parental-consent` page to these endpoints. The consent page uses TanStack Query for the read and explicit decision mutation. Local source changes do not deploy the migration/API or web client. Resend/email correction, age collection for existing users and Google registration changes remain outside this increment.

## Diagram

Standard confirmation for tutors and students aged 16 or older:

![Registration and email confirmation](diagrams/registration_email_confirmation.svg)

Under-16 student registration and the parent's explicit decision:

![Student registration with parental consent](diagrams/registration_parental_consent.svg)

## Tests

Existing `Tutoring.IntegrationTests` cover successful student/tutor registration, duplicate emails, tutor username conflicts and password-policy rejection, outbox persistence, and email confirmation with valid/unknown/expired/used tokens.

`StudentRegistrationConsentTests` covers age/parent validation, activation by parent consent alone, refusal and immutable declarations. `RegisterStudentParentalConsentTests` covers the two exclusive verification paths, login before/after consent, read-only link inspection, refusal, expiration, version checks, wrong endpoint and concurrent one-time decisions. Integration tests require the fixture's isolated SQL Server Docker container; outbox assertions do not prove SMTP delivery.

Local verification during implementation: the API and test projects compiled, all 200 unit tests passed, and EF reported no pending model changes after the generated migration. The attempted local integration test could not initialize its fixture because Docker was unavailable (`DockerUnavailableException`). Full HTTP integration verification runs in API CI against its isolated SQL Server container. Existing test helpers register established students with `Is16OrOlder = true`; tests of forbidden roles use persisted active accounts so they reach role authorization rather than failing identity validation first.
