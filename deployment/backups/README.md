# Encrypted database backup script

Related issue: [#194](https://github.com/JStec0312/Tutoring-CRM-System/issues/194).

`backup-db.sh` is a standalone root-only script for the existing DEV API stack.
It is installed on the VPS at `/usr/local/sbin/tutoring-db-backup` (root:root,
mode `0750`). Installation on 2026-12-23 verified the uploaded SHA-256 and Bash
syntax. A subsequent read-only check confirmed an enabled/active systemd timer
for 05:00 Europe/Warsaw and a successful first manual service run on 2026-12-23.
SQL reported the backup set valid; the encrypted output was 8,842,971 bytes.
Database decryption/restoration and provider backup coverage remain unverified.

1. Wait for the shared deployment/backup lock (up to 30 minutes).
2. Resolve the SQL container from the active Compose and check free space.
3. Create a full `COPY_ONLY` SQL backup with checksums and run `RESTORE VERIFYONLY`.
4. Stream that file from SQL storage into `age`, using only the public recipient.
5. Remove the SQL plaintext file and atomically publish the encrypted backup.
6. Keep the two latest successful daily copies. A same-day repeat skips an
   existing nonempty copy; a failure before publication keeps earlier copies.

Output: `/var/backups/tutoringcrm/TutoringDb-YYYY-MM-DD.bak.age`, dated using
`Europe/Warsaw`. The backup directory is mode `0700`; new files are mode `0600`.
Only matching dated backup files participate in retention. No private key or
plaintext backup is copied to the host filesystem outside the SQL volume.

## Prerequisites and use

The script uses Bash, GNU coreutils/findutils, util-linux `flock`, Docker Compose
and `age` 1.4.0 in the administrator's `PATH`. SQL Server must provide
`/opt/mssql-tools18/bin/sqlcmd` and its `MSSQL_SA_PASSWORD` environment variable.
The existing Compose and `.env` stay in `/opt/tutoringcrm/dev/web-api`; the public
recipient stays in `/etc/tutoringcrm/backups/recipient.txt`.

An administrator can run the installed script manually:

```bash
sudo /usr/local/sbin/tutoring-db-backup
```

This command creates a real backup and rotates existing dated backups; it is not
a dry run. Daily scheduling at **05:00 Europe/Warsaw** is enabled on the VPS.
Monitoring/alerts and an isolated database restore drill remain separate work. See the
[backup scope](../../docs/data_security/backups.md).

## Reproduce the installed daily schedule

On the VPS, create the service and timer:

```bash
sudo tee /etc/systemd/system/tutoring-db-backup.service >/dev/null <<'EOF'
[Unit]
Description=Tutoring CRM encrypted database backup
Requires=docker.service
After=docker.service

[Service]
Type=oneshot
User=root
Environment=PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
ExecStart=/usr/local/sbin/tutoring-db-backup
TimeoutStartSec=2h
EOF

sudo tee /etc/systemd/system/tutoring-db-backup.timer >/dev/null <<'EOF'
[Unit]
Description=Tutoring CRM daily database backup at 05:00 Polish time

[Timer]
OnCalendar=*-*-* 05:00:00 Europe/Warsaw
AccuracySec=1s
Persistent=true

[Install]
WantedBy=timers.target
EOF
```

Reload systemd and run the first backup manually through the service. Check the
result and journal before enabling the timer:

```bash
sudo systemctl daemon-reload
sudo systemctl start tutoring-db-backup.service
sudo journalctl -u tutoring-db-backup.service -n 50 --no-pager
sudo systemctl enable --now tutoring-db-backup.timer
systemctl list-timers tutoring-db-backup.timer
```

The timezone handles Polish daylight saving changes. `Persistent=true` catches up
on a missed scheduled backup when the timer becomes active again. The timer
survives reboots. Service failures are logged in the journal; no automatic alert
delivery is configured. A successful job is not a substitute for an isolated
decryption/restore drill.

## Failures and recovery

The free-space check requires allocated database and log size plus 1 GiB free on
both the SQL and output filesystems. This is conservative, not a guarantee against
concurrent disk use or database growth. A shared filesystem also needs room for
both plaintext and ciphertext at once. Errors from SQL, streaming or encryption
return a nonzero exit code and clean up this run's temporary files. SIGINT/SIGTERM
also trigger cleanup. If Docker is unavailable, the plaintext cleanup can fail;
the error is reported rather than silently ignored.

Power loss or SIGKILL can leave `.pending.*.age` files in the backup directory or
`tutoring-backup.*.bak` files in SQL's data directory. With no backup running,
inspect and remove only abandoned temporary files manually; never remove database
files. After an interrupted run, check SQL for an in-progress BACKUP before retrying.

SQL verification checks backup readability/checksums; it does not prove a full
database restore. The server cannot test decryption because it has no private key.
Download an encrypted copy, decrypt on the recovery machine, restore into an
isolated SQL instance and run `DBCC CHECKDB` before relying on recovery.

Check Bash syntax locally:

```bash
bash -n deployment/backups/backup-db.sh
```
