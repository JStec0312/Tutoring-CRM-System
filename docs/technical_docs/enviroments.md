# Web API environments

| Environment | Runtime | Uploads |
| --- | --- | --- |
| Local | IDE / local Docker | TutoringManagementSystem/storage / Docker volume api-storage |
| Dev | VPS | api_storage mounted at /app/storage |

Only Local enables Scalar, OpenAPI and Expo localhost CORS. R2 migration is tracked in #187.

## Student invitation links

Related issue: [#200](https://github.com/JStec0312/Tutoring-CRM-System/issues/200).

Set `StudentInvitations__FrontendBaseUrl` to the public frontend origin, including its scheme and port. The local default is `http://localhost:8081` (Expo web). For Dev/Production, set the deployed HTTPS web origin in the API environment; localhost points to the recipient's computer and must not be used there. The Dev release overlay requires this setting.

On the existing Dev VPS, add this value to `/opt/tutoringcrm/dev/web-api/.env` and map it into the API service's `environment` in `/opt/tutoringcrm/dev/web-api/compose.yaml`. API deployment only replaces the image; it does not upload Compose or runtime settings. Use the web client's public origin, rather than the API's `dev.tutoringcrm.pl` origin.

The email and invitation response link to `/invitations/{token}` in the [mobile/web client](https://github.com/JStec0312/Tutoring-CRM-Mobile). That page preserves the invitation during sign-in or registration and sends `POST /api/student-invitations/{token}/accept` only after a student confirms acceptance. Opening the email link alone does not accept an invitation.
