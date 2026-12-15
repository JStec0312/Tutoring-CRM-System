# Repository split — issue #197

Source revision: `610c6c2b3ba93d10c55c9c100781e477cd593b4f` on `dev`.
Backend history is preserved without rewriting. The client repository contains the filtered history of `mobile/`, `docs/mobile/` and `docs/technical_docs/frontend_docs/`. The `mobile/` prefix was removed from application files. Shared backend contracts, security, database and domain docs remain here, including server-side mobile authentication endpoints.

This branch is the final removal/API-only stage. **Do not merge until the new web deployment and rollback drill have passed.** The current backend default/deployment branches retain the old deployment during preparation.

The existing server controller and Compose overlay continue managing both API and web with their existing names and image namespace. Its first-install helper now includes its own bootstrap Caddyfile, so it no longer requires client source. Do not rerun the bootstrap on an installed server.

Prerequisites still requiring verification: new repository linked to the same GitHub Project, package Write access for the new repository, environment secrets and branch restrictions, administrator inspection/backups of VPS state, successful mobile CI, web deployment and rollback. See the [client cutover checklist](https://github.com/JStec0312/Tutoring-CRM-Mobile/blob/dev/docs/deployment.md).
