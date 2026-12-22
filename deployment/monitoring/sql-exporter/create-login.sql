-- Administrator-only, one-time account creation.
-- Supply MONITORING_PASSWORD_SQL from a local secret file, never from committed configuration.
USE master;
GO
IF DB_ID(N'TutoringDb') IS NULL
    THROW 51000, 'TutoringDb must already exist.', 1;

IF SUSER_ID(N'tutoring_monitoring') IS NOT NULL
    THROW 51000, 'Monitoring login already exists. Skip creation; no password was changed.', 1;

CREATE LOGIN tutoring_monitoring WITH PASSWORD = '$(MONITORING_PASSWORD_SQL)',
    CHECK_POLICY = ON, CHECK_EXPIRATION = OFF, DEFAULT_DATABASE = TutoringDb;
GO
