# Data security

These mechanisms support protection of CRM data through access control, database activity recording and encrypted database backups.

| Mechanism | Purpose | Level | Details |
| --- | --- | --- | --- |
| JWT | Authenticate requests and enforce endpoint roles | API | [JWT](jwt.md) |
| Least privilege | Separate application CRUD from migrations and restrict SQL networking | SQL Server | [Least privilege](least_privilege.md) |
| Encrypted backups | Protect backup files and support recovery | Backup files | [Backup scope](backups.md) |
| SQL Server Audit | Record configured database and security events | SQL Server and database | [Server audit](server_audit.md) |

JWT controls API access and SQL Server Audit records selected SQL activity. TDE was removed from the project scope because the VPS uses SQL Server Express and there is no budget for a paid TDE-capable edition. Backup encryption protects backup files; it does not encrypt the live database. See [the decision and remaining work](backups.md).

[Azure Blob Storage with SAS](azure_blob_storage.md) documents the optional storage provider, configuration and migration prerequisites.
