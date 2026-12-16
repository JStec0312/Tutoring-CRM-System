# API CI, builds and deployments

Related issue: [#207](https://github.com/JStec0312/Tutoring-CRM-System/issues/207).

These workflows target DEV. They never run database migrations. Web has separate workflows in Tutoring-CRM-Mobile.

## Build API

In Actions, select **Build API**, choose **dev**, then **Run workflow**. The workflow rejects other branches, calls API CI for that exact commit, then publishes the API image to `ghcr.io/jstec0312/tutoring-crm-system-api`.

The image tag is `build-<run-id>-<attempt>`. The workflow saves the commit, immutable image digest and Compose checksum in `build.json`, together with `deployment/dev/compose.yaml`, in the artifact `api-release-<attempt>`. Its summary shows **Build ID**, revision and image. Building does not connect to the VPS or deploy anything.

API CI also runs automatically on pushes to `dev` and pull requests targeting `dev`. It builds the solution, runs unit and integration tests, and checks deployment scripts and build selection. Integration tests use disposable runner infrastructure, not the VPS database.

## Deploy API

1. Open a successful **Build API** run and copy **Build ID** from its summary. Use the full `run-id-attempt` value, for example `123456789-1`.
2. Select **Deploy API**, choose **dev**, paste the ID into `build_id`, and run it.
3. Check the deployment summary for the selected build, commit, image digest and result.

Deploy accepts only a completed, successful Build API run from `dev` in this repository. It downloads metadata for that exact run attempt and verifies its revision, image digest and Compose checksum before connecting to the VPS. Failed, running, wrong-workflow and wrong-branch builds are rejected. Missing, deleted or expired metadata also stops deployment. No tests or image build run during deployment.

The selected image is deployed by digest through `deploy api <revision> <digest> skip <compose-checksum>`, with the saved Compose file on standard input. Compose comes from that build, even if the current `dev` branch has changed. A newer commit on `dev` does not change it. Checkout in the deployment workflow supplies the current selection helper; application code is not rebuilt or executed from the selected build. The VPS controller validates and applies that image/Compose pair, checks readiness, automatically restores the running image and Compose if deployment fails. Unchanged Compose updates only API; changed Compose reconciles the runtime services. See [controller details](../deployment/dev/README.md).

Artifacts are retained for 90 days, subject to repository retention settings. Preserve image tags in GHCR. The attempt is part of the build ID, so rerunning a build does not change an earlier selection. Builds created before this change have no release metadata and cannot be selected.

## Deploy an older build

Use **Deploy API** with the older build's `build_id`. This follows exactly the same validation, digest-based deployment and readiness checks as a newer build. The saved Compose is restored together with the image. Services absent from that build are stopped without deleting containers, volumes or data. Required services, existing storage mounts and SQL/RabbitMQ images remain protected.

There is no separate rollback workflow or manual rollback command. The controller does not choose a version from a previous-release history file. An older build must still have its metadata artifact and image available. Deploying an older build does not restore database schema or data.

Automatic failure recovery remains: if the attempted deployment fails, the controller restores the image, Compose and settings that were running before that attempt, and the workflow fails. Recovery uses a backup created for the current attempt, independently of any older build artifacts.

Install the updated controllers and dispatcher using [the controller installer](../deployment/dev/README.md#install-an-update) before using this version. Workflow files must also exist on the default branch for manual buttons to appear.

## Permissions and concurrency

Deploy also has `actions: read` to inspect the chosen build attempt and download its artifact. Only the image publishing job gets `packages: write`; it uses GitHub's built-in token. Publish and deploy use environment `dev`. SSH secrets are `DEV_SSH_HOST`, `DEV_SSH_KEY` and `DEV_SSH_KNOWN_HOSTS`; host-key verification stays enabled and the temporary private key is removed after use.

Builds run independently. Deploy uses `tutoring-dev-release` with `cancel-in-progress: false`. A running operation is not interrupted. GitHub may replace an older pending run with a newer pending run; this is not an unlimited queue. The existing server lock also prevents overlap with web deployment from the other repository.

## Independent VPS Compose projects

After the one-time layout migration, DEV uses these two active Compose files:

- `/opt/tutoringcrm/dev/web-api/compose.yaml`: API, SQL Server, RabbitMQ and the tools-profile migrator. Project `tutoring-dev` retains its existing containers and explicitly references existing external data volumes and networks.
- `/opt/tutoringcrm/dev/web-client/compose.yaml`: web only. Project `tutoring-web-dev` joins the existing edge network and preserves alias `tutoring-web-dev` for Caddy.

Each directory has its own `.env`, including its current verified image. Only the API directory contains database and runtime secrets. The dispatcher routes `api` to `release-api.sh` and `web` to `release-client.sh`. Each controller uses only its own Compose file, checks and `.env`. Both keep current image metadata under `/var/lib/tutoringcrm-dev/current.env`. Previous-release history is no longer used or updated. There is no parent Compose or override file after migration.

The API-stack template is versioned as `deployment/dev/compose.yaml` and deployed together with the API image from the same commit. Secrets stay in the VPS `.env`; deployment updates only its API image/revision fields. There is no separate configuration workflow. See [API/Compose deployment and controller installation](../deployment/dev/README.md). Web deployments remain independent.

The one-time layout migration is complete on the VPS. Controller updates are installed through `deployment/dev/install.sh`; fresh-server provisioning is outside this installer. It installs the two root-owned controllers, replaces the dispatcher's routing and updates only the dedicated `crmdeploy` sudo rule. It backs up replaced scripts and permissions and restores them if installation fails. It does not restart containers or deploy images.

## Dispatcher routing

```text
SSH: deploy api REVISION DIGEST skip COMPOSE_SHA256 -> release-api.sh deploy REVISION DIGEST COMPOSE_SHA256
SSH: deploy web REVISION DIGEST skip -> release-client.sh deploy REVISION DIGEST
```

The API controller accepts `deploy REVISION DIGEST COMPOSE_SHA256` with a bounded Compose upload on standard input, or administrator-only `status`. The web controller keeps its existing `deploy REVISION DIGEST` and administrator-only `status` commands. Neither controller can run migrations. Install the updated dispatcher and API controller before invoking the updated API workflow; old API commands without a Compose checksum are rejected.
