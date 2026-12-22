# Manual DEV VPS monitoring

Related issue: [#211](https://github.com/JStec0312/Tutoring-CRM-System/issues/211).

Monitoring is a separate Compose project at `/opt/tutoringcrm/dev/monitoring`.
The application remains at `/opt/tutoringcrm/dev/web-api`. API image releases use
Build API and Deploy API; monitoring files are uploaded manually. Neither operation
runs database migrations. Do not copy local passwords or local exporter configuration.

## Upload configuration

From the repository root in Windows CMD:

```cmd
tar -czf "%TEMP%\tutoring-monitoring.tar.gz" --exclude=sql_exporter.local.yml -C deployment/monitoring compose.yaml compose.vps.yaml README.md VPS.md prometheus grafana rabbitmq sql-exporter
scp "%TEMP%\tutoring-monitoring.tar.gz" crm-serwer-dev:~/tutoring-monitoring.tar.gz
```

On the VPS:

```bash
sudo install -d -m 750 /opt/tutoringcrm/dev/monitoring
sudo tar -xzf ~/tutoring-monitoring.tar.gz -C /opt/tutoringcrm/dev/monitoring --no-same-owner
sudo install -d -m 700 /opt/tutoringcrm/dev/monitoring/.secrets
```

Explicit archive members exclude the `.secrets` directory; the exclude flag also
omits `sql_exporter.local.yml`. Updating configuration preserves server secrets and
the existing Docker data volumes. Review changes before applying them.

## First-time secrets and SQL account

Use `sudo nano` to create two separate password files, one password per line:

- `/opt/tutoringcrm/dev/monitoring/.secrets/grafana-admin-password.txt`
- `/opt/tutoringcrm/dev/monitoring/.secrets/sql-monitoring-password.txt`

Keep the SQL password at least 24 characters, using letters, digits, `!`, `_` or `-`.
Set SQL password file permissions to 600. Set the Grafana password file to 444 so
the non-root container user can read the mounted file. Its parent directory remains
700 and is not mounted into the container. Grafana reads the secret when initially
creating the administrator; changing the file does not reset an existing account.

Create the SQL login once, separately from granting permissions. Skip login creation
if the account already exists; the script never resets its password:

```bash
sudo -v
set -o pipefail
sudo python3 - <<'PY' | sudo docker exec -i tutoring-dev-sqlserver-1 bash -c 'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -r 1'
from pathlib import Path
directory = Path('/opt/tutoringcrm/dev/monitoring')
password = (directory / '.secrets/sql-monitoring-password.txt').read_text().strip()
if not password or '$(' in password or '\n' in password or '\r' in password:
    raise SystemExit('Invalid SQL monitoring password format.')
sql = (directory / 'sql-exporter/create-login.sql').read_text()
print(sql.replace('$(MONITORING_PASSWORD_SQL)', password.replace("'", "''")))
PY
```

Only after successful account creation (or for the existing account), grant permissions:

```bash
sudo cat /opt/tutoringcrm/dev/monitoring/sql-exporter/provision.sql |
  sudo docker exec -i tutoring-dev-sqlserver-1 bash -c 'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -r 1'
```

Prepare the private exporter connection file separately:

```bash
sudo python3 - <<'PY'
from pathlib import Path
from urllib.parse import quote
directory = Path('/opt/tutoringcrm/dev/monitoring')
password = (directory / '.secrets/sql-monitoring-password.txt').read_text().strip()
template = (directory / 'sql-exporter/sql_exporter.example.yml').read_text()
destination = directory / 'sql-exporter/sql_exporter.local.yml'
destination.write_text(template.replace('MONITORING_PASSWORD', quote(password, safe='')))
destination.chmod(0o444)
PY
```

The private exporter file is readable at its individual read-only container mount;
the host monitoring directory is root-owned with mode 750. No passwords are printed
or stored in Git. These commands do not change application tables or migrations.

## Application integration

The API template `deployment/dev/compose.yaml` enables `Metrics__Enabled=true`
on port 9091 without publishing that port. Prometheus joins `tutoring-dev_default`
and scrapes `api:9091` and `rabbitmq:15692`.

RabbitMQ mounts this exact additional file:

```yaml
- /opt/tutoringcrm/dev/monitoring/rabbitmq/enabled_plugins:/etc/rabbitmq/enabled_plugins:ro
```

Before the first API build containing that mount, an administrator must add the
same mount to the active VPS API Compose and reconcile only RabbitMQ, preserving
`rabbitmq_data:/var/lib/rabbitmq`. This is a one-time maintenance step: release
controllers reject changes to existing service mounts. Subsequent builds preserve
the now-matching mount. Validate the active YAML with `config --quiet` first.

Then commit/push the API template, run Build API on dev, and deploy that successful
build's full `run-id-attempt` through Deploy API. Do not manually replace the API
image or overwrite its live `.env`. See [API deployment](../../docs/api-deployment.md).

## Start and verify

```bash
sudo docker compose -f /opt/tutoringcrm/dev/monitoring/compose.yaml -f /opt/tutoringcrm/dev/monitoring/compose.vps.yaml config --quiet
sudo docker compose -f /opt/tutoringcrm/dev/monitoring/compose.yaml -f /opt/tutoringcrm/dev/monitoring/compose.vps.yaml up -d
sudo docker compose -f /opt/tutoringcrm/dev/monitoring/compose.yaml -f /opt/tutoringcrm/dev/monitoring/compose.vps.yaml ps
```

Use full paths because the SSH user may not have permission to enter the root-owned
monitoring directory. Never use `down -v` to update this stack.

Grafana binds only to `127.0.0.1:3000`. Access it through the SSH forwarding configured
for this server (currently `ssh crm-tunel-dev`, local port 13000). Other monitoring
ports remain internal to Docker. Sign in as `admin` with the server's Grafana password.

Check Host resources, Container resources, API requests, RabbitMQ and SQL Server.
CPU and latency rates need multiple scrapes. SQL rate panels need at least two
minutes. Root filesystem usage is only available on VPS, where Node Exporter mounts
the host filesystem. `up=1` means successful metric scraping, not full service health.

Prometheus keeps data for 15 days or until size retention removes older blocks.
The configured 2GB size retention is not a filesystem quota; WAL and current head
data also need disk space. VPS memory/CPU limits are in `compose.vps.yaml`.

Dashboard JSON files are reloaded within 30 seconds; restart Prometheus after changing
its YAML. Monitoring updates do not deploy API or prepare accounts and passwords.

For a dashboard-only update, upload the JSON to the SSH user's home directory, then
use `sudo install -o root -g root -m 644` to replace the specific deployed JSON file.
Do not overwrite the live Grafana or Prometheus data directories.
