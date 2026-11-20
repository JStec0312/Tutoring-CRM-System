-- Permanently removes all data from every table in the local development database while keeping its schema.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF N'$(CONFIRM_DATABASE_TRUNCATE)' <> N'TutoringDb'
    THROW 50000, 'Set CONFIRM_DATABASE_TRUNCATE to TutoringDb to confirm deletion.', 1;

IF DB_NAME() <> N'TutoringDb'
    THROW 50001, 'Run this script against the development TutoringDb database.', 1;

BEGIN TRANSACTION;

-- SQL Server refuses TRUNCATE TABLE on any table referenced by a foreign key, even a disabled
-- one, and almost every table here is referenced by another one. Disabling the foreign keys
-- first lets DELETE clear every table without resolving dependency order, which is the usual
-- workaround for clearing an entire schema.
EXEC sp_MSforeachtable @command1 = N'ALTER TABLE ? NOCHECK CONSTRAINT ALL';
EXEC sp_MSforeachtable @command1 = N'DELETE FROM ?';
EXEC sp_MSforeachtable @command1 = N'ALTER TABLE ? WITH CHECK CHECK CONSTRAINT ALL';

COMMIT TRANSACTION;
PRINT 'All tables truncated.';
