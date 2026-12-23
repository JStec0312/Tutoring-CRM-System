# Local monitoring

Related issue: [#211](https://github.com/JStec0312/Tutoring-CRM-System/issues/211).

For the manually deployed DEV VPS stack, see [VPS instructions](VPS.md).

Run the application stack first, with its normal local environment configured:

```powershell
# From the repository root. Start/rebuild only API; do not run migrations.
docker compose --profile full up -d --build --no-deps api
```

Before the first monitoring start, configure RabbitMQ metrics from the repository root:

```powershell
docker compose up -d --no-deps rabbitmq
```

RabbitMQ's versioned `enabled_plugins` file enables management and Prometheus;
its metrics port 15692 is available only inside Docker. Recreating RabbitMQ retains
the existing message volume and briefly reconnects application consumers.

SQL account creation, permission grants and exporter configuration are separate,
manual steps. Compose does not create accounts, generate secrets or change passwords.
The existing local account and secret files can continue to be used without changes.

1. Choose a strong monitoring password and save it in
   `.secrets/sql-monitoring-password.txt`, outside Git. Do not include line breaks
   or the sqlcmd expansion sequence `$(` in the password.
2. Create the login once with `sql-exporter/create-login.sql` as administrator.
   From the repository root in PowerShell 7:

   ```powershell
   $monitoringPassword = (Get-Content -Raw .secrets/sql-monitoring-password.txt).Trim()
   $loginSql = Get-Content -Raw deployment/monitoring/sql-exporter/create-login.sql
   $loginSql = $loginSql.Replace('$(MONITORING_PASSWORD_SQL)', $monitoringPassword.Replace("'", "''"))
   $loginSql | docker exec -i tutoring-sqlserver bash -c 'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -r 1'
   if ($LASTEXITCODE -ne 0) { throw 'Monitoring login creation failed.' }
   Remove-Variable monitoringPassword, loginSql
   ```

   Skip this step if `tutoring_monitoring` already exists. The SQL file refuses
   to replace an existing login or reset its password. The administrator password
   is read inside the existing SQL container, not passed on the command line.
3. Grant diagnostic permissions separately, as administrator:

   ```powershell
   Get-Content -Raw deployment/monitoring/sql-exporter/provision.sql |
       docker exec -i tutoring-sqlserver bash -c 'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -r 1'
   if ($LASTEXITCODE -ne 0) { throw 'Monitoring permission setup failed.' }
   ```

   This step can be rerun. It grants `VIEW SERVER PERFORMANCE STATE` and database
   `CONNECT`, refuses unexpected grants or role membership, and never creates
   a login, resets a password, runs migrations or alters application tables.
4. Copy `deployment/monitoring/sql-exporter/sql_exporter.example.yml` to
   `deployment/monitoring/sql-exporter/sql_exporter.local.yml`. Edit the local file and replace
   `MONITORING_PASSWORD` with the same password, URL-encoded for the connection URI.
   This is manual configuration; no startup script substitutes or generates it.
   Both the local YAML and password file are ignored by Git. Keep them private.
   Local SQL connections use encryption and trust the local self-signed certificate.

Then start monitoring from `deployment/monitoring`:

```powershell
docker compose -f compose.yaml -f compose.local.yaml up -d
```

If the SQL password is changed intentionally later, update the login and both local
secret files explicitly, then restart SQL Exporter. Running permission setup or
starting Compose does not synchronize or rotate passwords.

SQL Exporter 0.24.1 runs on the monitoring and application networks without a
published port. It executes the read-only collector queries every 30 seconds with
one connection and a five-second timeout. The Prometheus job has no target `name`
override, so database/collector failures fail the scrape instead of reporting a
healthy HTTP response. Short queries and locks between samples can be missed.
Session and batch metrics cover the instance; request and file metrics cover
TutoringDb. File sizes mean allocated capacity, not used/free space. Batch rate
includes monitoring and is not a count of individual SQL statements.

Prometheus joins the application's existing Docker network. Its default name is
`tutoring-crm-system_default`. If the application uses another Compose project name,
copy `.env.example` to `.env` and set `API_DOCKER_NETWORK` to the actual network name.

Open Grafana at http://localhost:3000. Dashboards are provisioned in the Monitoring
folder: Host resources, Container resources, API requests, RabbitMQ and SQL Server. Prometheus is available
at http://localhost:9090. Both published ports bind to loopback only.

API metrics are opt-in through `Metrics__Enabled=true`, with `Metrics__Port=9091`
(the default port). Local application Compose enables them. The dedicated listener
serves `/metrics` on port 9091 inside Docker; this port is not published to the host.
The regular API listener does not expose `/metrics`. Other launches leave metrics
disabled unless explicitly enabled. Do not publish the metrics port or proxy it
through the public API domain when preparing VPS deployment.

Request metrics include method, route template, controller, action and final status, not user IDs,
raw URL paths, query strings, tokens or request bodies. The dedicated metrics listener
does not pass through request instrumentation. Completed HTTP requests are measured;
individual SignalR messages are not. Latency percentiles are histogram estimates.
With no recent requests, latency can be empty and rates can be zero. After startup,
allow at least a minute for CPU and request rate calculations.
Allow two minutes for SQL batch rates (30-second scrape interval).

RabbitMQ dashboards show aggregated broker totals. Acknowledged messages do not
prove SMTP delivery. Queue depths and consumer counts should be read alongside
application logs when diagnosing email processing.

After changing `prometheus/prometheus.yaml`, reload it by restarting Prometheus:

```powershell
docker compose -f compose.yaml -f compose.local.yaml restart prometheus
```

Grafana checks dashboard JSON files every 30 seconds. Dashboards are maintained in
Git; UI changes cannot overwrite provisioned files. Docker volumes retain Grafana
settings and Prometheus history. Do not use `down -v` if you want to keep them.

Node Exporter reports the Docker Desktop Linux VM locally, not the Windows host.
Filesystem metrics are disabled locally. cAdvisor reports each Docker container's
CPU and memory working set; CPU 100% represents one logical CPU. cAdvisor may warn
that `/dev/kmsg` is unavailable; local CPU/RAM monitoring does not require OOM events.

The host dashboard includes root filesystem usage on VPS. This panel is empty
locally because the filesystem collector is disabled there. Availability probes,
VPS log collection and alerting remain pending; `up` only checks metric scraping.

## Local logs in Grafana (Alloy and Loki, #195)

Alloy and Loki are included only in `compose.local.yaml`. Before collecting API
logs, rebuild the local API with the logging changes from #212 (the API command
at the top of this document). This does not remove previously written Docker logs.
From this directory, start the log stack and apply Grafana's local data source:

```powershell
docker compose -f compose.yaml -f compose.local.yaml up -d --no-deps loki alloy grafana
```

Open http://localhost:12345 for the collector's component status. Alloy reads
container logs through the Docker API, selects containers on `API_DOCKER_NETWORK`
(the same setting as above), and adds `service` and `environment="local"` labels.
It excludes its own service to keep collector diagnostics separate.
The Docker socket grants powerful access to the Docker daemon even when mounted
read-only; this configuration is for a trusted local machine.

Alloy sends collected entries to Loki on the internal Docker network using
[`loki.write`](https://grafana.com/docs/alloy/latest/reference/components/loki/loki.write/).
Loki has no published host port and no authentication; this setup is only for a
trusted local Docker environment. Grafana's Loki data source is provisioned only
by the local Compose override. Prometheus remains the default data source.

Open http://localhost:3000, go to **Explore**, select **Loki**, choose the last
15 minutes and run:

```logql
{environment="local", service="api"}
```

Filter error entries in the current text logs with:

```logql
{environment="local", service="api"} |= "[ERR]"
```

Generate a request to the running API to see new entries. Alloy resumes from its
saved positions, so entries already consumed before Loki was added are not
automatically imported. For collector diagnostics (not application log content):

```powershell
docker compose -f compose.yaml -f compose.local.yaml logs --tail 50 -f alloy
```

The `loki_data` volume retains logs, indexes and Compactor state across restarts.
Retention is configured for seven days (`168h`) and Compactor deletion is enabled.
Deletion is asynchronous, not immediate at the seven-day boundary. Retention does
not impose a fixed disk size limit: monitor free space. Do not remove the volume
unless intentionally discarding the local log archive. This is not an audit store.

The `alloy_data` volume stores read positions, not a searchable archive. Removing
application containers or rotating their logs while Alloy is stopped can lose
unread entries. Collector-side sensitive-data masking remains pending; #212
reduces sensitive fields in API logs but does not sanitize third-party container
output. Use local development data only.

Validate configuration changes before restarting Alloy:

```powershell
docker compose -f compose.yaml -f compose.local.yaml config --quiet
docker compose -f compose.yaml -f compose.local.yaml run --rm --no-deps loki '-config.file=/etc/loki/config.yaml' '-verify-config=true'
docker compose -f compose.yaml -f compose.local.yaml run --rm --no-deps alloy validate /etc/alloy/config.alloy
docker compose -f compose.yaml -f compose.local.yaml restart loki alloy
```

Configuration follows the official
[Docker log source documentation](https://grafana.com/docs/alloy/latest/reference/components/loki/loki.source.docker/).
Loki uses the official [filesystem storage example](https://grafana.com/docs/loki/latest/configure/examples/configuration-examples/)
with [Compactor retention](https://grafana.com/docs/loki/latest/operations/storage/retention/).
The VPS configuration does not include Alloy or Loki yet.
