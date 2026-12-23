# Database backup scope

Related issues: [#153](https://github.com/JStec0312/Tutoring-CRM-System/issues/153),
[#155](https://github.com/JStec0312/Tutoring-CRM-System/issues/155),
[#194](https://github.com/JStec0312/Tutoring-CRM-System/issues/194).

## Decision

The VPS stays on SQL Server 2022 Express. There is no budget for a paid SQL Server
edition supporting Transparent Data Encryption (TDE). Developer edition is for
development, testing and demonstration, not production use. TDE is therefore
removed from the project scope, initialization scripts, Compose mounts and
example secrets. Database creation, SQL Audit and least-privilege setup remain.
The local Compose still uses Developer for development; it no longer configures TDE.

A read-only VPS check on 2026-12-23 confirmed Express Edition, `TutoringDb` with
`is_encrypted = 0`, no database encryption key and no `TutoringTdeCert` certificate.
Removing the old setup does not decrypt databases or delete existing certificates,
private keys or real secret files. Retain recovery material for any older encrypted
database or backup until those copies are no longer needed.

## Encryption preparation verified (2026-12-23)

`age` 1.4.0 is installed for the Windows user through WinGet and on the VPS at
`/usr/local/bin/age`. The Linux binary came from the official release archive;
its SHA-256 was checked against the GitHub release asset digest before installation.
Windows and VPS use the same version and native default post-quantum recipient type.

The private identity is stored only on the user's Windows computer at
`%USERPROFILE%\.tutoringcrm\backup-keys\identity.txt`, outside OneDrive and the
repository. Directory inheritance is disabled; access is limited to the user and
SYSTEM. The corresponding public recipient is in `recipient.txt` beside it and
installed root-owned at `/etc/tutoringcrm/backups/recipient.txt` on the VPS
(directory mode `0700`, file mode `0600`). No private identity was sent to the VPS.
Only the user's machine currently holds the private identity; an additional
independent recovery copy has not been made. Losing that identity would prevent
decryption of backups encrypted to this recipient. Do not regenerate or replace
it while retained backups still depend on it.

A small test file was encrypted on the VPS, downloaded and decrypted on Windows
with the private identity. Exact plaintext comparison and matching SHA-256 hashes
passed. Remote temporary test files were removed. Local test artifacts remain in
`%USERPROFILE%\.tutoringcrm\backup-keys\encryption-test`.

This verifies file-encryption interoperability, not SQL backup creation or database
restoration. A real SQL backup is now verified as described below; database
decryption/restoration has not been demonstrated.

A standalone [backup script](../../deployment/backups/README.md) is now prepared
in the repository. It creates and verifies a full SQL backup, streams it to `age`,
cleans up plaintext and keeps two successful daily copies. Bash syntax and
ShellCheck checks passed.
The script was installed on the VPS at `/usr/local/sbin/tutoring-db-backup` on
2026-12-23, root-owned with mode `0750`. Upload SHA-256 and Bash syntax checks
passed, and the required tools, public recipient and active SQL container were
checked. A subsequent read-only VPS check confirmed the systemd timer is enabled
and active, with the next run at 05:00 Europe/Warsaw. The first manual service run
on 2026-12-23 completed with exit code 0, SQL reported the backup set valid, and
`TutoringDb-2026-12-23.bak.age` was present (8,842,971 bytes). The two-copy retention
is implemented in the script; multiple daily scheduled runs have not yet been
observed. Alerts and a real database decryption/restore drill remain pending;
instructions to reproduce the installed schedule are in the linked script README.

## Agreed backup requirements

- Run a full database backup daily at **05:00 Europe/Warsaw**, including daylight
  saving changes, independently of the API process.
- Store backups on the current VPS. A second VPS, replication and a dedicated
  off-site transfer are outside the current budget and scope.
- Keep the **two latest successful daily copies**, one per date. If a new backup
  fails, keep the earlier copies even when they are older than two days.
- Verify the SQL backup and encrypt the resulting file using an established tool
  before publishing it as a completed copy. Use the prepared `age` public recipient
  above; the private identity is not needed on the VPS. SQL Server Express does
  not provide native backup encryption.
- Restrict access to temporary plaintext files and remove them after successful
  encryption. Define cleanup for failed and interrupted operations.
- Keep a secured copy of the decryption key outside the VPS. For public-key
  encryption, the server only needs the public key for creating backups.
- Rotate older copies only after the new backup has completed verification and
  encryption. Handle low disk space, failures and overlapping runs, and configure
  failure/stale-backup alerts.
- Demonstrate decryption and restoration into an isolated database, check its
  integrity and record the result before marking #194 complete.

File encryption protects backup contents, not the live SQL data files. Copies on
the same VPS do not protect against loss of the server. Daily hosting backups
are reported as available in the provider portal; their scope, schedule and
ability to recover the future database backup directory still need verification.
User files and required recovery configuration must also be covered by the
hosting backup or a separately documented recovery procedure.

The backup job and two-copy rotation are implemented. Failure/stale-backup alerts,
an isolated SQL restore drill and confirmation of hosting backup coverage remain
pending. API deployment/rollback does not restore database data.

References: [SQL Server 2022 edition capabilities](https://learn.microsoft.com/en-us/sql/sql-server/editions-and-components-of-sql-server-2022?view=sql-server-ver16),
[Microsoft licensing guidance](https://www.microsoft.com/licensing/guidance/sql),
[age installation and usage](https://github.com/FiloSottile/age).
