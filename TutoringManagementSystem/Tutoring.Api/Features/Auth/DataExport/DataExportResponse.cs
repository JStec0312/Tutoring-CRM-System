namespace Tutoring.Api.Features.Auth.DataExport;

public sealed record DataExportResponse(
    int SchemaVersion,
    DateTimeOffset ExportedAtUtc,
    ExportAccount Account,
    IReadOnlyList<string> Roles,
    IReadOnlyList<ExportStudent> Students,
    IReadOnlyList<ExportTutor> Tutors,
    IReadOnlyList<ExportAgreement> Agreements,
    IReadOnlyList<ExportLesson> Lessons,
    IReadOnlyList<ExportSeries> Series,
    IReadOnlyList<ExportBillingAccount> BillingAccounts,
    IReadOnlyList<ExportCharge> Charges,
    IReadOnlyList<ExportPayment> Payments,
    IReadOnlyList<ExportInvitation> Invitations,
    IReadOnlyList<ExportMaterial> Materials,
    IReadOnlyList<ExportMaterialAssignment> MaterialAssignments,
    IReadOnlyList<ExportSession> Sessions);

public sealed record ExportAccount(Guid Id, string Email, string UserName, string Status, DateTimeOffset CreatedAtUtc);

public sealed record ExportStudent(Guid Id, string DisplayName, string Status, DateTimeOffset CreatedAtUtc);

public sealed record ExportTutor(Guid Id, string Status, DateTimeOffset CreatedAtUtc);

public sealed record ExportAgreement(
    Guid Id,
    Guid TutorId,
    Guid StudentId,
    string Subject,
    string Title,
    decimal? HourlyRate,
    string? Currency,
    string Status,
    DateTimeOffset CreatedAtUtc);

public sealed record ExportLesson(
    Guid Id,
    Guid AgreementId,
    Guid? SeriesId,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    string? PlannedTopic,
    string Status,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationParty,
    string? CancellationReason,
    DateTimeOffset CreatedAtUtc);

public sealed record ExportSeries(
    Guid Id,
    Guid AgreementId,
    string DayOfWeek,
    TimeOnly StartsAt,
    TimeSpan Duration,
    DateOnly StartsOn,
    DateOnly? EndsOn,
    DateTimeOffset CreatedAtUtc);

public sealed record ExportBillingAccount(Guid Id, Guid AgreementId, string Status, DateTimeOffset CreatedAtUtc);

public sealed record ExportCharge(
    Guid Id,
    Guid BillingAccountId,
    Guid LessonId,
    decimal Amount,
    string Currency,
    DateTimeOffset ChargedAtUtc,
    string Status,
    string Description,
    Guid? PaymentId);

public sealed record ExportPayment(
    Guid Id,
    Guid BillingAccountId,
    decimal Amount,
    string Currency,
    DateTimeOffset PaidAtUtc,
    string? Reference);

public sealed record ExportInvitation(
    Guid Id,
    string Subject,
    string Title,
    decimal? HourlyRate,
    string? Currency,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ValidUntilUtc);

public sealed record ExportMaterial(
    Guid Id,
    Guid AgreementId,
    Guid? LessonId,
    string Title,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Status,
    DateTimeOffset CreatedAtUtc);

public sealed record ExportMaterialAssignment(
    Guid Id,
    Guid MaterialId,
    Guid AgreementId,
    Guid? LessonId,
    string Status,
    DateTimeOffset AssignedAtUtc);

public sealed record ExportSession(
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc,
    DateTime? RevokedAtUtc,
    string IpAddress,
    string UserAgent);
