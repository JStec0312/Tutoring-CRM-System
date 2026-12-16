# API workflows

These workflows target DEV. Migration execution is a separate operation and is not implemented by these workflows.

## API CI — automatic checks

`.github/workflows/CI_Pipeline.yaml` runs on pushes to `dev` and pull requests targeting `dev`. It restores dependencies, builds the solution, runs unit and integration tests, and checks the existing VPS release scripts with their isolated tests. Integration tests use disposable infrastructure on the runner, not the VPS database.

`workflow_call` lets Deploy API run the same checks for its selected commit. This deliberately reruns checks rather than querying old CI results. There is one definition of the checks and no additional status-lookup logic.

## Deploy API — manual

In Actions, select **Deploy API**, choose branch **dev**, then **Run workflow**. There are no component, action or migration inputs. The workflow must also be present on the default branch for its manual button to be available.

The jobs execute in order through `needs`:

1. `guard` rejects any branch other than `dev`.
2. `checks` calls API CI. Failure stops subsequent jobs.
3. `publish` builds the existing Dockerfile and pushes the image to `ghcr.io/jstec0312/tutoring-crm-system-api`. The tag records the selected commit SHA; its digest identifies the exact image to deploy.
4. `deploy` checks out that same commit, connects to the restricted VPS dispatcher with the DEV SSH secrets, and sends `deploy api <commit> <image-digest> skip <compose-checksum>`. The versioned `deployment/dev/compose.yaml` is sent on standard input.

The commit SHA is captured when the workflow is triggered. A later push does not change the version being tested or built by this run. The job summary records the deployed commit and image digest.

The API release controller validates the uploaded Compose with the real VPS environment before changing services. When file content is unchanged, it updates only API. When it changes, it atomically replaces the installed Compose and reconciles the runtime services, including new services. It checks readiness and restores the previous API image/Compose pair on failure. `skip` forbids migrations. The workflow uploads Compose, not application source, secrets or controller scripts. See [deployment details and controller installation](../deployment/dev/README.md).

## Rollback API — manual

Select **Rollback API**, choose **dev**, then **Run workflow**. After checking the branch, it sends only `rollback api` through the same restricted SSH connection. No code checkout, tests or image build is needed. The previous API image and matching Compose are selected from VPS history, not from that branch.

The API release controller swaps the current/previous API image and Compose pairs after a successful rollback, preserving the current web release. Repeated rollbacks toggle between those pairs. Services absent from the restored Compose are stopped, without deleting their data. If a complete previous pair is unavailable, rollback fails. The first combined deployment creates that pair; old image-only history is not treated as a matching configuration. Database schema and data are never restored.

## Permissions and concurrency

All jobs have read-only repository access. Only the image publishing job gets `packages: write`; it uses GitHub's built-in token. Publish, deploy and rollback use environment `dev`. SSH secrets are `DEV_SSH_HOST`, `DEV_SSH_KEY` and `DEV_SSH_KNOWN_HOSTS`; host-key verification stays enabled and the temporary private key is removed after use.

Deploy and rollback share `tutoring-dev-release` with `cancel-in-progress: false`. A running operation is not interrupted. GitHub may replace an older pending run with a newer pending run; this is not an unlimited queue. The existing server lock also prevents overlap with web deployment from the other repository.

## Independent VPS Compose projects

After the one-time layout migration, DEV uses these two active Compose files:

- `/opt/tutoringcrm/dev/web-api/compose.yaml`: API, SQL Server, RabbitMQ and the tools-profile migrator. Project `tutoring-dev` retains its existing containers and explicitly references existing external data volumes and networks.
- `/opt/tutoringcrm/dev/web-client/compose.yaml`: web only. Project `tutoring-web-dev` joins the existing edge network and preserves alias `tutoring-web-dev` for Caddy.

Each directory has its own `.env`, including its current verified image. Only the API directory contains database and runtime secrets. The dispatcher routes `api` to `release-api.sh` and `web` to `release-client.sh`. Each controller uses only its own Compose file, checks and `.env`. Both retain existing current/previous image metadata under `/var/lib/tutoringcrm-dev`. There is no parent Compose or override file after migration.

The API-stack template is versioned as `deployment/dev/compose.yaml` and deployed together with the API image from the same commit. Secrets stay in the VPS `.env`; deployment updates only its API image/revision fields. There is no separate configuration workflow. See [API/Compose deployment and controller installation](../deployment/dev/README.md). Web deployments remain independent.

The one-time layout migration is complete on the VPS. Controller updates are installed through `deployment/dev/install.sh`; fresh-server provisioning is outside this installer. It installs the two root-owned controllers, replaces the dispatcher's routing and updates only the dedicated `crmdeploy` sudo rule. It backs up replaced scripts and permissions and restores them if installation fails. It does not restart containers or deploy images.

## Dispatcher routing

```text
SSH: deploy api REVISION DIGEST skip COMPOSE_SHA256 -> release-api.sh deploy REVISION DIGEST COMPOSE_SHA256
SSH: rollback api                   -> release-api.sh rollback
SSH: deploy web REVISION DIGEST skip -> release-client.sh deploy REVISION DIGEST
SSH: rollback web                   -> release-client.sh rollback
```

The API controller accepts `deploy REVISION DIGEST COMPOSE_SHA256` with a bounded Compose upload on standard input, `rollback`, or administrator-only `status`. The web controller keeps its existing `deploy REVISION DIGEST`, `rollback`, and `status` commands. Neither controller can run migrations. Install the updated dispatcher and API controller before invoking the updated API workflow; old API commands without a Compose checksum are rejected.
