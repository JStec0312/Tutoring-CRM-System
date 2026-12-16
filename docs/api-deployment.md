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
4. `deploy` connects to the existing restricted VPS dispatcher with the DEV SSH secrets and sends `deploy api <commit> <digest> skip`.

The commit SHA is captured when the workflow is triggered. A later push does not change the version being tested or built by this run. The job summary records the deployed commit and image digest.

The API release controller remains responsible for pulling the image, replacing only API, readiness checks, automatic recovery on failure and storing rollback history. `skip` is a fixed protocol argument that forbids migrations for this deployment. The workflow does not upload source, Compose configuration or controller scripts to the server.

## Rollback API — manual

Select **Rollback API**, choose **dev**, then **Run workflow**. After checking the branch, it sends only `rollback api` through the same restricted SSH connection. No code checkout, tests or image build is needed. The selected branch authorizes execution; the previous image is selected from VPS history, not from that branch.

The API release controller swaps current/previous API images after a successful rollback. Repeated rollbacks therefore toggle between the two recorded versions. If no previous API image exists, rollback fails. Database schema and data are never restored by this operation.

## Permissions and concurrency

All jobs have read-only repository access. Only the image publishing job gets `packages: write`; it uses GitHub's built-in token. Publish, deploy and rollback use environment `dev`. SSH secrets are `DEV_SSH_HOST`, `DEV_SSH_KEY` and `DEV_SSH_KNOWN_HOSTS`; host-key verification stays enabled and the temporary private key is removed after use.

Deploy and rollback share `tutoring-dev-release` with `cancel-in-progress: false`. A running operation is not interrupted. GitHub may replace an older pending run with a newer pending run; this is not an unlimited queue. The existing server lock also prevents overlap with web deployment from the other repository.

## Independent VPS Compose projects

After the one-time layout migration, DEV uses only these two Compose files:

- `/opt/tutoringcrm/dev/web-api/compose.yaml`: API, SQL Server, RabbitMQ and the tools-profile migrator. Project `tutoring-dev` retains its existing containers and explicitly references existing external data volumes and networks.
- `/opt/tutoringcrm/dev/web-client/compose.yaml`: web only. Project `tutoring-web-dev` joins the existing edge network and preserves alias `tutoring-web-dev` for Caddy.

Each directory has its own `.env`, including its current verified image. Only the API directory contains database and runtime secrets. The dispatcher routes `api` to `release-api.sh` and `web` to `release-client.sh`. Each controller uses only its own Compose file, checks and `.env`. Both retain existing current/previous image metadata under `/var/lib/tutoringcrm-dev`. There is no parent Compose or override file after migration.

The one-time layout migration is complete on the VPS. Controller updates are installed through `deployment/dev/install.sh`; fresh-server provisioning is outside this installer. It installs the two root-owned controllers, replaces the dispatcher's routing and updates only the dedicated `crmdeploy` sudo rule. It backs up replaced scripts and permissions and restores them if installation fails. It does not restart containers or deploy images.

## Dispatcher routing

```text
SSH: deploy api REVISION DIGEST skip -> release-api.sh deploy REVISION DIGEST
SSH: rollback api                   -> release-api.sh rollback
SSH: deploy web REVISION DIGEST skip -> release-client.sh deploy REVISION DIGEST
SSH: rollback web                   -> release-client.sh rollback
```

The controllers accept only `deploy REVISION DIGEST`, `rollback` or administrator-only `status`. They do not accept a component or migration option. The dispatcher preserves the current SSH protocol so the API and client workflows need no simultaneous update. The two scripts deliberately keep their small deployment steps explicit, without a shared execution framework.
