SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF DB_NAME() <> N'TutoringDb'
    THROW 50000, 'Run the bootstrap against the development TutoringDb database.', 1;

DECLARE @PasswordHash nvarchar(256) = N'$2a$11$wV6TEpWznbEWvbSl9JMOdufgIE0fJe/AUfDF8puaSe3pgzBv/MQ7K';
DECLARE @NowUtc datetimeoffset = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00');
DECLARE @CreatedAtUtc datetimeoffset = DATEADD(day, -30, @NowUtc);
DECLARE @PaymentId uniqueidentifier = NEWID();

BEGIN TRANSACTION;

-- Keep the parent account additive when the rest of the sample data already exists.
IF NOT EXISTS (SELECT 1 FROM dbo.UserAccounts WITH (UPDLOCK, HOLDLOCK)
               WHERE Id = '00000000-0000-0000-0000-000000000004')
BEGIN
    INSERT INTO dbo.UserAccounts (Id, Email, PasswordHash, UserName, Status, CreatedAtUtc)
    VALUES ('00000000-0000-0000-0000-000000000004', N'parent.dev@test.pl', @PasswordHash, N'dev-parent', N'Active', @CreatedAtUtc);
END;

IF NOT EXISTS (SELECT 1 FROM dbo.UserAccountRoles
               WHERE UserAccountId = '00000000-0000-0000-0000-000000000004' AND Role = N'Parent')
BEGIN
    INSERT INTO dbo.UserAccountRoles (UserAccountId, Role)
    VALUES ('00000000-0000-0000-0000-000000000004', N'Parent');
END;

IF EXISTS (SELECT 1 FROM dbo.UserAccounts WITH (UPDLOCK, HOLDLOCK)
           WHERE Id = '00000000-0000-0000-0000-000000000001')
BEGIN
    COMMIT TRANSACTION;
    PRINT 'Development data already bootstrapped.';
    RETURN;
END;

INSERT INTO dbo.UserAccounts (Id, Email, PasswordHash, UserName, Status, CreatedAtUtc)
VALUES
    ('00000000-0000-0000-0000-000000000001', N'stecu03@gmail.com', @PasswordHash, N'dev-tutor', N'Active', @CreatedAtUtc),
    ('00000000-0000-0000-0000-000000000002', N'student1.dev@test.pl', @PasswordHash, N'dev-student-1', N'Active', @CreatedAtUtc),
    ('00000000-0000-0000-0000-000000000003', N'student2.dev@test.pl', @PasswordHash, N'dev-student-2', N'Active', @CreatedAtUtc);

INSERT INTO dbo.UserAccountRoles (UserAccountId, Role)
VALUES
    ('00000000-0000-0000-0000-000000000001', N'Tutor'),
    ('00000000-0000-0000-0000-000000000002', N'Student'),
    ('00000000-0000-0000-0000-000000000003', N'Student');

INSERT INTO dbo.Tutors (Id, UserAccountId, Status, CreatedAtUtc)
VALUES ('00000000-0000-0000-0000-000000000101', '00000000-0000-0000-0000-000000000001', N'Active', @CreatedAtUtc);

INSERT INTO dbo.Students (Id, UserAccountId, DisplayName, Status, CreatedAtUtc)
VALUES
    ('00000000-0000-0000-0000-000000000201', '00000000-0000-0000-0000-000000000002', N'Anna Nowak', N'Active', @CreatedAtUtc),
    ('00000000-0000-0000-0000-000000000202', '00000000-0000-0000-0000-000000000003', N'Piotr Kowalski', N'Active', @CreatedAtUtc),
    ('00000000-0000-0000-0000-000000000203', NULL, N'Manual Student', N'Active', @CreatedAtUtc);

INSERT INTO dbo.TutoringAgreements (Id, TutorId, StudentId, SubjectName, AgreementTitle, HourlyRateAmount, HourlyRateCurrencyCode, HourlyRate_Discriminator, Status, CreatedAtUtc)
VALUES
    ('00000000-0000-0000-0000-000000000301', '00000000-0000-0000-0000-000000000101', '00000000-0000-0000-0000-000000000201', N'Mathematics', N'Mathematics - Anna', 100, 'PLN', N'HourlyRate', N'Active', @CreatedAtUtc),
    ('00000000-0000-0000-0000-000000000302', '00000000-0000-0000-0000-000000000101', '00000000-0000-0000-0000-000000000202', N'Physics', N'Physics - Piotr', 120, 'PLN', N'HourlyRate', N'Active', @CreatedAtUtc),
    ('00000000-0000-0000-0000-000000000303', '00000000-0000-0000-0000-000000000101', '00000000-0000-0000-0000-000000000203', N'Programming', N'Programming - Manual Student', NULL, NULL, NULL, N'Suspended', @CreatedAtUtc),
    ('00000000-0000-0000-0000-000000000304', '00000000-0000-0000-0000-000000000101', '00000000-0000-0000-0000-000000000201', N'English', N'English - Anna', 80, 'PLN', N'HourlyRate', N'Active', @CreatedAtUtc);

INSERT INTO dbo.Lessons (Id, TutoringAgreementId, StartsAtUtc, EndsAtUtc, Status, CreatedAtUtc, LessonCancellationParty, CancellationReason, CancelledByUserAccountId, CancelledAtUtc, PlannedTopic)
VALUES
    ('00000000-0000-0000-0000-000000000401', '00000000-0000-0000-0000-000000000301', DATEADD(day, -7, @NowUtc), DATEADD(hour, 1, DATEADD(day, -7, @NowUtc)), N'Completed', @CreatedAtUtc, NULL, NULL, NULL, NULL, NULL),
    ('00000000-0000-0000-0000-000000000402', '00000000-0000-0000-0000-000000000301', DATEADD(day, -4, @NowUtc), DATEADD(hour, 1, DATEADD(day, -4, @NowUtc)), N'Missed', @CreatedAtUtc, NULL, NULL, NULL, NULL, NULL),
    ('00000000-0000-0000-0000-000000000403', '00000000-0000-0000-0000-000000000301', DATEADD(day, -2, @NowUtc), DATEADD(hour, 1, DATEADD(day, -2, @NowUtc)), N'Cancelled', @CreatedAtUtc, N'Student', N'Development sample cancellation', '00000000-0000-0000-0000-000000000002', DATEADD(day, -3, @NowUtc), NULL),
    ('00000000-0000-0000-0000-000000000404', '00000000-0000-0000-0000-000000000301', DATEADD(day, 2, @NowUtc), DATEADD(hour, 1, DATEADD(day, 2, @NowUtc)), N'Scheduled', @CreatedAtUtc, NULL, NULL, NULL, NULL, NULL),
    ('00000000-0000-0000-0000-000000000405', '00000000-0000-0000-0000-000000000302', DATEADD(day, 3, @NowUtc), DATEADD(minute, 90, DATEADD(day, 3, @NowUtc)), N'Scheduled', @CreatedAtUtc, NULL, NULL, NULL, NULL, NULL),
    ('00000000-0000-0000-0000-000000000406', '00000000-0000-0000-0000-000000000301', DATEADD(day, -14, @NowUtc), DATEADD(hour, 1, DATEADD(day, -14, @NowUtc)), N'Completed', @CreatedAtUtc, NULL, NULL, NULL, NULL, NULL),
    ('00000000-0000-0000-0000-000000000407', '00000000-0000-0000-0000-000000000301', DATEADD(day, -1, @NowUtc), DATEADD(minute, 45, DATEADD(day, -1, @NowUtc)), N'Completed', @CreatedAtUtc, NULL, NULL, NULL, NULL, NULL),
    ('00000000-0000-0000-0000-000000000408', '00000000-0000-0000-0000-000000000302', DATEADD(day, -5, @NowUtc), DATEADD(minute, 90, DATEADD(day, -5, @NowUtc)), N'Completed', @CreatedAtUtc, NULL, NULL, NULL, NULL, NULL),
    ('00000000-0000-0000-0000-000000000409', '00000000-0000-0000-0000-000000000302', DATEADD(day, -9, @NowUtc), DATEADD(hour, 1, DATEADD(day, -9, @NowUtc)), N'Cancelled', @CreatedAtUtc, N'Tutor', N'Tutor was unavailable', '00000000-0000-0000-0000-000000000001', DATEADD(day, -10, @NowUtc), NULL),
    ('00000000-0000-0000-0000-000000000410', '00000000-0000-0000-0000-000000000304', DATEADD(day, 5, @NowUtc), DATEADD(hour, 1, DATEADD(day, 5, @NowUtc)), N'Scheduled', @CreatedAtUtc, NULL, NULL, NULL, NULL, N'Past simple vs present perfect');

INSERT INTO dbo.LessonNotes (Id, LessonId, Topic, CoveredTopics, StudentProgress)
VALUES ('00000000-0000-0000-0000-000000000701', '00000000-0000-0000-0000-000000000401', N'Quadratic equations', N'Discriminant, Vieta''s formulas', N'Anna solves standard exercises without help');

INSERT INTO dbo.BillingAccounts (Id, TutoringAgreementId, Status, CreatedAtUtc)
VALUES
    ('00000000-0000-0000-0000-000000000501', '00000000-0000-0000-0000-000000000301', N'Active', @CreatedAtUtc),
    ('00000000-0000-0000-0000-000000000505', '00000000-0000-0000-0000-000000000302', N'Active', @CreatedAtUtc);

INSERT INTO dbo.Payments (Id, BillingAccountId, Amount, CurrencyCode, PaidAtUtc, Reference)
VALUES (@PaymentId, '00000000-0000-0000-0000-000000000501', 200, 'PLN', DATEADD(day, -6, @NowUtc), N'DEV-TRANSFER-001');

INSERT INTO dbo.LessonCharges (Id, BillingAccountId, LessonId, Amount, CurrencyCode, ChargedAtUtc, Status, Description, PaymentId)
VALUES
    ('00000000-0000-0000-0000-000000000502', '00000000-0000-0000-0000-000000000501', '00000000-0000-0000-0000-000000000401', 100, 'PLN', DATEADD(hour, 1, DATEADD(day, -7, @NowUtc)), N'Active', N'Lesson charge', @PaymentId),
    ('00000000-0000-0000-0000-000000000503', '00000000-0000-0000-0000-000000000501', '00000000-0000-0000-0000-000000000406', 100, 'PLN', DATEADD(hour, 1, DATEADD(day, -14, @NowUtc)), N'Active', N'Lesson charge', @PaymentId),
    ('00000000-0000-0000-0000-000000000504', '00000000-0000-0000-0000-000000000501', '00000000-0000-0000-0000-000000000407', 75, 'PLN', DATEADD(minute, 45, DATEADD(day, -1, @NowUtc)), N'Active', N'Lesson charge', NULL),
    ('00000000-0000-0000-0000-000000000506', '00000000-0000-0000-0000-000000000505', '00000000-0000-0000-0000-000000000408', 180, 'PLN', DATEADD(minute, 90, DATEADD(day, -5, @NowUtc)), N'Active', N'Lesson charge', NULL);

COMMIT TRANSACTION;
PRINT 'Development data bootstrap completed.';
