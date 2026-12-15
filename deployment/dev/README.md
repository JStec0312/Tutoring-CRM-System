# Deployment after repository split

API releases run here; web releases run in [Tutoring-CRM-Mobile](https://github.com/JStec0312/Tutoring-CRM-Mobile). The controller below still supports both components and retains independent rollback histories. Its bootstrap is for new installations only. The original combined workflow instructions below are historical; use the workflow for the corresponding repository.

# Manual DEV releases and rollback

Related issue: [#192 â€” Implement development CI/CD pipeline](https://github.com/JStec0312/Tutoring-CRM-System/issues/192).

Local branches are `dev` and `prod`. PROD deployment is intentionally not implemented.
Local development still uses the existing local Compose and Expo `.env.local`.
Recreating API/web can briefly interrupt requests; this is not a zero-downtime rollout.
Nothing here deploys on push: push/PR only runs CI. Deployment uses **Actions -> DEV
release -> Run workflow -> dev**, with `component=web` or `component=api`, and
`action=deploy` or `action=rollback`. There is no combined deployment mode.

| Selected component | Checks and image built | Container updated | Migrations |
| --- | --- | --- | --- |
| `web` | Client lint/typecheck/tests + deployment tests; web image only | `web` only | Must be `skip` |
| `api` | Backend build/unit/integration tests + deployment tests; API image only | `api` only | `skip` or explicitly reviewed `compatible` |

Push/PR CI still tests both applications. Manual web releases do not depend on backend
checks or API availability. The existing LiveKit integration failures therefore block
API deployments, but do not prevent an independent web deployment.

## Release behavior

- Deploy runs only the selected component checks plus the deployment-script tests.
  Backend integration tests create their own disposable SQL Testcontainer, never the VPS DB.
- Build only the selected image on GitHub runners; publish its SHA tag to GHCR. Deployment
  uses their immutable **digests**, not `latest` or a floating `dev` tag.
- Web uses the existing Expo production export and runs as a static Caddy container.
  The existing public Caddy routes `/api/*` to API and other paths to web, preserving
  the DEV IP restriction. No new public ports are opened.
- Root-owned controller updates ONLY the selected container in the existing `tutoring-dev`
  project. The other container is not pulled, rebuilt or restarted. SQL/RabbitMQ images, credentials, networks, volumes and data are preserved.
- API readiness verifies SQL can query `TutoringDb`, RabbitMQ is running and the
  unauthenticated profile returns 401. Web readiness checks HTML and `/release.json`
  against the web's own revision, without contacting API/SQL/RabbitMQ. These checks do not prove
  Google OAuth, email, LiveKit, whiteboard or an authenticated DB-backed flow works.
- Failed container startup/readiness restores only the selected running image and
  reports a failed workflow. An image download failure leaves services untouched.
- `current.env` under `/var/lib/tutoringcrm-dev` stores both images and their separate
  `DEV_API_REVISION` / `DEV_WEB_REVISION`. Rollback history is kept independently in
  `previous-api.env` and `previous-web.env`. A rollback changes only the chosen
  component; the other remains at its CURRENT version. For example, API A/web X ->
  API B/web X -> API B/web Y -> rollback API gives API A/web Y. Current/previous
  images of each component can be toggled by repeated rollback. The bootstrap saves
  existing deployed files as a real image, allowing the first web rollback too.
- A generated `/opt/tutoringcrm/dev/compose.override.yaml` pins normal manual
  `docker compose up -d` to the last verified images. It must not be edited by hand.
- Explicit `-f compose.yaml` commands also retain the verified API through a local
  `tutoring-api:dev-current` convenience tag. Actual releases/history always use digests.
- GitHub workflow concurrency and a server `flock` prevent overlapping releases.

## Migrations and rollback limits

`migrations=skip` is the default and is required for web deploys and all rollbacks.
The workflow rejects other combinations before build; the server also rejects web
migrations independently. Choose `compatible` ONLY for an API deploy after reviewing migrations
for backward compatibility with the **previous** API. Before migrations, the controller
makes a SQL COPY_ONLY/CHECKSUM backup, copies it to `/var/lib/tutoringcrm-dev/backups`
and then runs the existing tools-profile migrator with its existing restricted login.
The backup must succeed first. A failed migration does not replace running containers.

**Rollback restores images, never the database schema or data.** Backups are retained
on the VPS for manual recovery; they are not off-site backups and currently have no
retention cleanup. Check disk space and implement off-site backups before real users.
Do not use destructive migrations in this flow. Use an expand/contract change across
separate compatible releases, or schedule a separately reviewed maintenance procedure.
Do not prune current/previous images or remove their GHCR digests. Older releases beyond
`previous-api.env` / `previous-web.env` are not selectable through this initial rollback UI.

## One-time setup

### 1. Dedicated CI key

Create a separate key on your computer, not the personal SSH key:

```powershell
ssh-keygen -t ed25519 -f "$env:USERPROFILE\.ssh\tutoringcrm-ci-dev"
```

Leave its passphrase empty for noninteractive Actions; protect the private key in
GitHub environment secrets. Upload **only the `.pub` file** to the VPS. Do not paste
keys or tokens into chat, repo files or workflow YAML.

### 2. Upload and install the reviewed deployment bundle

From the repository root in PowerShell:

```powershell
tar -czf "$env:TEMP\tutoring-dev-cicd.tar.gz" deployment/dev
scp "$env:TEMP\tutoring-dev-cicd.tar.gz" crm-serwer-dev:/opt/tutoringcrm/dev/
scp "$env:USERPROFILE\.ssh\tutoringcrm-ci-dev.pub" crm-serwer-dev:/opt/tutoringcrm/dev/
```

On the VPS:

```bash
mkdir -p /opt/tutoringcrm/setup-dev-cicd
tar -xzf /opt/tutoringcrm/dev/tutoring-dev-cicd.tar.gz -C /opt/tutoringcrm/setup-dev-cicd
sudo bash /opt/tutoringcrm/setup-dev-cicd/deployment/dev/install.sh \
  jstec0312/tutoring-crm-system /opt/tutoringcrm/dev/tutoringcrm-ci-dev.pub
```

Review before running. The installer refuses a second bootstrap if current state
already exists. If installation stops midway, inspect the reported step and saved
state instead of blindly rerunning or deleting data.

The installer creates `crmdeploy` without Docker/sudo group membership. Its key is
restricted to the root-owned dispatcher (no shell, SFTP or forwarding). Sudo allows
only the root-owned release controller; the controller accepts validated image digests
from a fixed registry namespace. Actions cannot upload arbitrary Compose or root scripts.
Updates to these privileged scripts require manual review and administrator installation.

Public Caddy keeps its existing static directory mount for this first cutover; it
becomes unused. Remove it in a later reviewed proxy configuration cleanup.

### 3. GHCR access on VPS

For private images create a read-only GitHub token with `read:packages` and access to
both packages (organization SSO authorization if required). Run `sudo docker login
ghcr.io -u JStec0312` on VPS and enter it at the password prompt. Do not put the token
on the command line. GitHub Actions uses its built-in GITHUB_TOKEN to publish; do not
copy that token to the VPS. Refresh/revoke the registry read token separately.

### 4. GitHub setup

No commit, push, remote rename or default-branch change is performed by these files.
The workflow is published on the repository's default branch **main**, so the Run
workflow button can appear without changing the default branch. Also publish `dev`
before selecting it in that form. Deploys remain restricted to `dev`; `main` only
stores the workflow and runs CI. Do not rename/delete remote branches as part of setup.

Create environment **dev**. Allow only branch `dev` to deploy to it. Configure:

| Type | Name | Value |
| --- | --- | --- |
| Secret | `DEV_SSH_HOST` | `89.144.32.143` |
| Secret | `DEV_SSH_KEY` | Contents of the dedicated CI private key |
| Secret | `DEV_SSH_KNOWN_HOSTS` | Verified SSH host-key line for this IP |
| Variable | `DEV_GOOGLE_WEB_CLIENT_ID` | Same public client ID as API's `GOOGLE_WEB_CLIENT_ID` |

Use the already verified VPS host key, not an unchecked ssh-keyscan inside a workflow.
One way to obtain its public line over the trusted admin connection is:

```bash
printf '89.144.32.143 '; cat /etc/ssh/ssh_host_ed25519_key.pub
ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
```

Check this is the expected host fingerprint. Key rotation requires updating the secret.
Allow Actions to write packages. GHCR packages must permit the repository's GITHUB_TOKEN
and the VPS read-token account to access them. Keep them private if desired.

### 5. First deployment and rollback drill

1. Select the workflow on branch **dev**; choose `component=web`, `deploy`, `skip`.
2. Verify the page and its revision from an allowed IP. Confirm API was not restarted.
3. Deploy another web revision, then choose `component=web`, `rollback`, `skip`.
   Confirm only web reverted and API/database were untouched.
4. Repeat for `component=api` once backend checks pass. Confirm web was not restarted.
5. Deploy web after an API update, then roll back API. Web must stay at the newer
   revision. Check the same independence in the opposite order too.
6. Return to the desired component revision with another explicit deploy.

The current files provide implementation and isolated failure-path tests. A real GitHub
run and rollback drill remain necessary once repository secrets and VPS bootstrap exist.

## Verification

```bash
bash -n deployment/dev/*.sh
python3 -m unittest discover -s deployment/dev/tests -v
```

Tests use an isolated temporary directory and fake Docker/curl responses. They cover
independent component deployment, deployment with the other component unavailable,
failed downloads/startup/readiness, backup-before-migration, forbidden web migrations,
migration failure, component rollback after intervening changes to the other component,
separate histories, invalid arguments and rejection of arbitrary SSH commands. They never access real DBs.

References: [manual Actions workflows](https://docs.github.com/en/actions/how-tos/write-workflows/choose-when-workflows-run/trigger-a-workflow),
[GHCR publishing](https://docs.github.com/en/actions/tutorials/publish-packages/publish-docker-images),
[Compose readiness waiting](https://docs.docker.com/reference/cli/docker/compose/up/).
