# DEV release controllers

Related issue: [#192](https://github.com/JStec0312/Tutoring-CRM-System/issues/192).

API and web have independent Compose projects. See [API workflows and VPS layout](../../docs/api-deployment.md).

- `dispatch.sh`: validates the restricted SSH command and routes `api` or `web`.
- `release-api.sh`: API deployment, API readiness and API rollback only.
- `release-client.sh`: web deployment, web readiness and web rollback only.
- `install.sh`: updates the installed controllers and their dedicated sudo rule on an already configured VPS. It does not bootstrap a fresh server.

Both controllers share a server lock and preserve existing `current.env`, `previous-api.env` and `previous-web.env` under `/var/lib/tutoringcrm-dev`. A deployment or rollback changes only the selected component. Images are selected by digest. Failed readiness restores the running component image; it does not restore database schema or data. Deployments cannot run migrations.

## Install an update

Upload `dispatch.sh`, `release-api.sh`, `release-client.sh` and `install.sh` together into a maintenance directory. Review the files, then run `sudo bash install.sh` from that directory. The installer syntax-checks the scripts and sudoers, saves a root-only backup, installs root-owned scripts, and switches the dispatcher last. Existing deployment SSH keys and workflow commands stay unchanged. No containers are restarted.

Installed paths:

```text
/usr/local/bin/tutoring-dev-dispatch
/usr/local/sbin/tutoring-dev-release-api
/usr/local/sbin/tutoring-dev-release-client
```

The previous `tutoring-dev-release` binary may remain for recovery, but the new dispatcher and dedicated sudo rule do not expose it.

## Verify

```bash
bash -n deployment/dev/release-api.sh deployment/dev/release-client.sh deployment/dev/dispatch.sh deployment/dev/install.sh
python3 -m unittest discover -s deployment/dev/tests -v
```

Tests use fake Docker and sudo in temporary directories, never live containers or databases. Administrator readiness checks after installation:

```bash
sudo /usr/local/sbin/tutoring-dev-release-api status
sudo /usr/local/sbin/tutoring-dev-release-client status
```
