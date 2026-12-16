# DEV release controllers

Related issues: [#192](https://github.com/JStec0312/Tutoring-CRM-System/issues/192), [#204](https://github.com/JStec0312/Tutoring-CRM-System/issues/204).

API and web have independent Compose projects. **Deploy API** now deploys the API image together with `deployment/dev/compose.yaml` from the same commit. There is no separate configuration workflow. See [API workflows and VPS layout](../../docs/api-deployment.md).

- `dispatch.sh`: validates the restricted SSH command and routes `api` or `web`.
- `release-api.sh`: validates and deploys an API image/Compose pair, checks readiness, and restores the previous pair on failure.
- `release-client.sh`: web deployment, web readiness and web rollback only.
- `compose.yaml`: DEV API-stack template based on the existing VPS configuration. Secrets remain in `/opt/tutoringcrm/dev/web-api/.env`.
- `install.sh`: updates the installed controllers and their dedicated sudo rule. It does not bootstrap a fresh server or restart containers.

Both controllers share a server lock and preserve image metadata under `/var/lib/tutoringcrm-dev`. Neither deployment executes migrations. Images are selected by digest; database schema/data are never restored by rollback.

## Install an update

Upload `dispatch.sh`, `release-api.sh`, `release-client.sh` and `install.sh` together into a maintenance directory. Review the files, then run `sudo bash install.sh` there. The installer checks script syntax and sudoers, saves a root-only backup, installs root-owned controllers, and switches the dispatcher last. It does not replace the active Compose or deploy an image.

Install the controllers before using the updated Deploy API workflow. The API SSH command now requires a Compose checksum and receives that file on standard input. Old API deploy commands fail before changing services; web commands are unchanged. Existing image-only rollback history is not used without its matching Compose. The first successful combined deployment creates a complete rollback pair.

Installed paths:

```text
/usr/local/bin/tutoring-dev-dispatch
/usr/local/sbin/tutoring-dev-release-api
/usr/local/sbin/tutoring-dev-release-client
```

## API deployment and rollback

1. The workflow checks the exact selected commit, builds its API image, and sends its versioned Compose over the existing SSH connection with a SHA-256 checksum. No new GitHub secrets are needed.
2. Under the shared server lock, the controller verifies the bounded upload, resolves Compose against the real VPS `.env` and selected image, and validates deployment invariants. Expanded JSON stays in a root-only temporary directory and is never printed. The `tools` profile is enabled for validation only, so the migrator is checked too.
3. If the file content is unchanged, only API is reconciled. If it changed, the controller saves a backup, atomically replaces `/opt/tutoringcrm/dev/web-api/compose.yaml`, and reconciles all runtime services, including newly added ones. Compose recreates services whose effective configuration changed. Infrastructure changes can restart SQL/RabbitMQ/API, so schedule those deployments accordingly.
4. Services start with `up --no-deps --no-build --pull never --wait` after missing images have been fetched. The explicit runtime list excludes `migrations`. Readiness checks SQL, RabbitMQ and the API's authenticated profile endpoint (expected `401`). New services should define healthchecks if running alone is insufficient to establish readiness.
5. On success, the old image metadata and Compose are saved as `previous-api.env` and `previous-api-compose.yaml`. Identical redeploys preserve this history. A Compose-only change also creates a rollback pair. The API image fields in the VPS `.env` are updated; its other settings and secrets are retained.

**Rollback API** restores the previous image and matching Compose while preserving the current web image. Repeating rollback toggles between the two API pairs. Services introduced by the release being rolled back are stopped; their containers, networks and volumes are not deleted.

A startup/readiness failure restores the old Compose, API image, API `.env` and image history, then reconciles the previous runtime services. Backups are retained in root-only `api-backup.*` directories under `/var/lib/tutoringcrm-dev`. A failed recovery or forced process termination may require administrator recovery from that backup. Rollback does not undo data changes, migrations or external side effects.

## Configuration boundaries

Existing volume/network definitions, service storage mounts and SQL/RabbitMQ images must remain unchanged. New services, volumes and networks can be added; rollback can stop those services and stop referencing their resources without deleting data. Images of other services can change with Compose. Use explicit image versions/digests: the controller fetches missing images and does not refresh an already present mutable tag. API and migrator must use the selected API image. Services use prebuilt images; the migrator remains tools-only. Storage migrations, changes to existing mounts, or upgrades of existing database/broker images require an administrator maintenance operation.

Changes to Compose are privileged infrastructure changes, authorized by the deployment SSH key. Protect the `dev` branch/environment accordingly; validation preserves deployment invariants and is not a sandbox for untrusted Compose. Additional config files, secrets, TLS and firewall rules must be prepared separately on the VPS.

The initial template preserves the supplied VPS configuration. It does not provision LiveKit yet. Add its service and API settings once its public endpoint, credentials and network configuration are ready; Deploy API will then apply that Compose with its corresponding API image.

## Verify

```bash
for script in deployment/dev/*.sh; do bash -n "$script"; done
docker compose --profile tools --env-file deployment/dev/tests/compose.env.example -f deployment/dev/compose.yaml config --quiet
python3 -B -m unittest discover -s deployment/dev/tests -v
```

The fixture uses synthetic values. Tests use fake Docker and sudo in temporary directories, never live containers or databases. Administrator readiness checks after installation:

```bash
sudo /usr/local/sbin/tutoring-dev-release-api status
sudo /usr/local/sbin/tutoring-dev-release-client status
```
