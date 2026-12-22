-- Administrator-only permission setup for an existing monitoring login.
-- Does not create logins or change passwords. Safe to rerun.
USE master;
GO
IF DB_ID(N'TutoringDb') IS NULL
    THROW 51000, 'TutoringDb must already exist.', 1;

IF SUSER_ID(N'tutoring_monitoring') IS NULL
    THROW 51000, 'Create tutoring_monitoring separately before granting permissions.', 1;

IF EXISTS (
    SELECT 1 FROM sys.server_role_members
    WHERE member_principal_id = SUSER_ID(N'tutoring_monitoring')
) OR EXISTS (
    SELECT 1 FROM sys.server_permissions
    WHERE grantee_principal_id = SUSER_ID(N'tutoring_monitoring')
      AND state IN ('G', 'W')
      AND permission_name NOT IN ('CONNECT SQL', 'VIEW SERVER PERFORMANCE STATE')
)
    THROW 51000, 'Monitoring login has unexpected privileges. Review manually.', 1;

GRANT VIEW SERVER PERFORMANCE STATE TO tutoring_monitoring;
GO
USE TutoringDb;
GO
IF DATABASE_PRINCIPAL_ID(N'tutoring_monitoring') IS NULL
    CREATE USER tutoring_monitoring FOR LOGIN tutoring_monitoring;

IF EXISTS (
    SELECT 1 FROM sys.database_role_members
    WHERE member_principal_id = USER_ID(N'tutoring_monitoring')
) OR EXISTS (
    SELECT 1 FROM sys.database_permissions
    WHERE grantee_principal_id = USER_ID(N'tutoring_monitoring')
      AND state IN ('G', 'W') AND permission_name <> 'CONNECT'
)
    THROW 51000, 'Monitoring user has unexpected privileges. Review manually.', 1;

GRANT CONNECT TO tutoring_monitoring;
GO
