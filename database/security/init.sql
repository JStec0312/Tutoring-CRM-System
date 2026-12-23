USE master;
GO

IF DB_ID('TutoringDb') IS NULL
BEGIN
    EXEC('CREATE DATABASE TutoringDb');
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.server_audits
    WHERE name = 'TutoringSecurityAudit'
)
BEGIN
    EXEC('
        CREATE SERVER AUDIT TutoringSecurityAudit
        TO FILE (
            FILEPATH = ''/var/opt/mssql/audit/'',
            MAXSIZE = 500 MB,
            MAX_ROLLOVER_FILES = 5
        )
        WITH (
            QUEUE_DELAY = 1000,
            ON_FAILURE = CONTINUE
        )
    ');
END;
GO

IF EXISTS (
    SELECT 1
    FROM sys.server_audits
    WHERE name = 'TutoringSecurityAudit'
      AND is_state_enabled = 0
)
BEGIN
    ALTER SERVER AUDIT TutoringSecurityAudit
    WITH (STATE = ON);
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.server_audit_specifications
    WHERE name = 'TutoringAccessAudit'
)
BEGIN
    EXEC('
        CREATE SERVER AUDIT SPECIFICATION TutoringAccessAudit
        FOR SERVER AUDIT TutoringSecurityAudit
        ADD (FAILED_LOGIN_GROUP),
        ADD (SERVER_ROLE_MEMBER_CHANGE_GROUP),
        ADD (SERVER_PERMISSION_CHANGE_GROUP)
        WITH (STATE = ON)
    ');
END;
GO


USE TutoringDb;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.database_audit_specifications
    WHERE name = 'TutoringDataAudit'
)
BEGIN
    EXEC('
        CREATE DATABASE AUDIT SPECIFICATION TutoringDataAudit
        FOR SERVER AUDIT TutoringSecurityAudit
        ADD (
            SELECT, UPDATE, DELETE
            ON SCHEMA::dbo BY PUBLIC
        )
        WITH (STATE = ON)
    ');
END;
GO
