-- Permanently removes all data from every table in the local development database while keeping its schema.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;


BEGIN TRANSACTION;

-- SQL Server refuses TRUNCATE TABLE on any table referenced by a foreign key, even a disabled
-- one, and almost every table here is referenced by another one. Disabling the foreign keys
-- first lets DELETE clear every table without resolving dependency order, which is the usual
-- workaround for clearing an entire schema.
EXEC sp_MSforeachtable @command1 = N'ALTER TABLE ? NOCHECK CONSTRAINT ALL';
EXEC sp_MSforeachtable @command1 = 
    N'SET QUOTED_IDENTIFIER ON; DELETE FROM ?';EXEC sp_MSforeachtable @command1 = N'ALTER TABLE ? WITH CHECK CHECK CONSTRAINT ALL';

COMMIT TRANSACTION;
PRINT 'All tables truncated.';
