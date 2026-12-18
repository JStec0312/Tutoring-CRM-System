# DEV release controllers

Related issues: [#192](https://github.com/JStec0312/Tutoring-CRM-System/issues/192), [#204](https://github.com/JStec0312/Tutoring-CRM-System/issues/204).

API and web have independent Compose projects. **Build API** checks a commit and publishes its image and Compose metadata. **Deploy API** accepts that build ID and deploys its image and saved Compose without rebuilding. There is no separate configuration workflow. See [API workflows and VPS layout](../../docs/api-deployment.md).

- `dispatch.sh`: validates the restricted SSH command and routes `api` or `web`.
- `release-api.sh`: validates and deploys an API image/Compose pair, checks readiness, and restores the previous pair on failure.
- `release-client.sh`: web deployment, web readiness and automatic recovery on failure.
- `compose.yaml`: DEV API-stack template based on the existing VPS configuration. Secrets remain in `/opt/tutoringcrm/dev/web-api/.env`.
- `install.sh`: updates the installed controllers and their dedicated sudo rule. It does not bootstrap a fresh server or restart containers.

Both controllers share a server lock and store current image metadata under `/var/lib/tutoringcrm-dev`. Neither deployment executes migrations. Images are selected by digest. To return to an older version, deploy its build ID through the normal workflow. Database schema and data are not restored.

## Install an update

Upload `dispatch.sh`, `release-api.sh`, `release-client.sh` and `install.sh` together into a maintenance directory. Review the files, then run `sudo bash install.sh` there. The installer checks script syntax and sudoers, saves a root-only backup, installs root-owned controllers, and switches the dispatcher last. It does not replace the active Compose or deploy an image.

Install the controllers and dispatcher before using this version. Manual rollback commands are rejected. Deploy API still requires a Compose checksum and receives that file on standard input; web deployment commands are unchanged. Existing `previous-api.env`, `previous-api-compose.yaml` and `previous-web.env` files are left untouched and are no longer used or updated.

Installed paths:

```text
/usr/local/bin/tutoring-dev-dispatch
/usr/local/sbin/tutoring-dev-release-api
/usr/local/sbin/tutoring-dev-release-client
```

## API deployment and automatic recovery

1. Build API checks the selected commit, publishes its image and saves its Compose and checksum as an artifact. Deploy API accepts a `run-id-attempt` build ID, verifies that successful DEV build and sends its exact digest and saved Compose over SSH with the checksum. No new GitHub secrets are needed.
2. Under the shared server lock, the controller verifies the bounded upload, resolves Compose against the real VPS `.env` and selected image, and validates deployment invariants. Expanded JSON stays in a root-only temporary directory and is never printed. The `tools` profile is enabled for validation only, so the migrator is checked too.
3. If the file content is unchanged, only API is reconciled. If it changed, the controller saves a backup, atomically replaces `/opt/tutoringcrm/dev/web-api/compose.yaml`, and reconciles all runtime services, including new services and services absent from the selected build. Removed services are stopped without deleting containers, networks or volumes. Compose recreates services whose effective configuration changed. Infrastructure changes can restart SQL/RabbitMQ/API, so schedule those deployments accordingly.
4. Services start with `up --no-deps --no-build --pull never --wait` after missing images have been fetched. The explicit runtime list excludes `migrations`. Readiness checks SQL, RabbitMQ and the API's authenticated profile endpoint (expected `401`). New services should define healthchecks if running alone is insufficient to establish readiness.
5. On success, current image metadata is updated. The API image fields in the VPS `.env` are updated; its other settings and secrets are retained. The root-only backup of the pre-deployment image metadata, Compose and API settings remains available for administrator recovery.

To deploy an older version, select its build ID in **Deploy API**. The saved image and Compose go through the same checks as any other deployment, preserving the current web version. No previous-release history lookup or separate action is needed.

A startup/readiness failure restores the pre-deployment Compose, API image and API `.env`, then reconciles the previous runtime services. Backups are retained in root-only `api-backup.*` directories under `/var/lib/tutoringcrm-dev`. A failed recovery or forced process termination may require administrator recovery from that backup. Neither older builds nor automatic recovery undo data changes, migrations or external side effects.

## Configuration boundaries

Existing volume/network definitions, service storage mounts and SQL/RabbitMQ images must remain unchanged. New services, volumes and networks can be added. Deploying a build that does not contain them stops those services and stops referencing their resources without deleting data. Images of other services can change with Compose. Use explicit image versions/digests: the controller fetches missing images and does not refresh an already present mutable tag. API and migrator must use the selected API image. Services use prebuilt images; the migrator remains tools-only. Storage migrations, changes to existing mounts, or upgrades of existing database/broker images require an administrator maintenance operation.

Changes to Compose are privileged infrastructure changes, authorized by the deployment SSH key. Protect the `dev` branch/environment accordingly; validation preserves deployment invariants and is not a sandbox for untrusted Compose. Additional config files, secrets, TLS and firewall rules must be prepared separately on the VPS.

## LiveKit on DEV

The API stack includes LiveKit at `wss://livekit-dev.tutoringcrm.pl`. API uses `http://livekit:7880` internally. Both services receive the same credentials from the VPS `.env`; credentials are never sent to the frontend. LiveKit configuration is embedded in Compose, so it requires no additional mounted config file.

Before deploying the first build with LiveKit, prepare the VPS:

1. Point the DNS A record for `livekit-dev.tutoringcrm.pl` to the VPS public IPv4 address. Use DNS-only mode if the DNS provider offers HTTP proxying. Do not add an AAAA record unless IPv6 is configured too.
2. Add `LIVEKIT_API_KEY`, `LIVEKIT_API_SECRET` and `LIVEKIT_NODE_IP` to `/opt/tutoringcrm/dev/web-api/.env`. Use a unique key and a random secret of at least 32 characters. `LIVEKIT_NODE_IP` must be the VPS public IPv4 address, not a Docker address. Generate values with `openssl rand -hex 12` (key) and `openssl rand -hex 32` (secret). Do not use the test fixture credentials.
3. Add the site block from [livekit.Caddyfile](livekit.Caddyfile) to the existing edge Caddy configuration, validate it and reload Caddy. Caddy must join `tutoring-dev-edge`; it terminates TLS and forwards WebSocket traffic to `tutoring-livekit-dev:7880`. This file is a snippet, not a replacement for the existing Caddyfile. API deployment does not install it.
4. Allow inbound `7881/tcp` and `7882/udp` in the VPS and provider firewalls. Existing HTTP/HTTPS ports must remain reachable for Caddy and certificate issuance. Port 7880 stays internal to Docker.
5. Run **Build API**, then **Deploy API** using that new build ID. Deploying an earlier build will not add LiveKit. The release controller starts the new service and waits for its HTTP healthcheck.

After deployment, check `docker compose ps livekit api` from the API directory, open `https://livekit-dev.tutoringcrm.pl` (expected HTTP 200), and join a lesson from two devices on different networks. Check audio/video in both directions. An issued token alone does not verify media connectivity.

TURN is disabled in this initial setup. Networks that block direct UDP and TCP media may require a separate TURN configuration. See the [LiveKit deployment guide](https://docs.livekit.io/transport/self-hosting/deployment/) and [port reference](https://docs.livekit.io/transport/self-hosting/ports-firewall/).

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
