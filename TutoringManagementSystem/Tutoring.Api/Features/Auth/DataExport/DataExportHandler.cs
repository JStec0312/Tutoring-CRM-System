using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Common.Authorization;
using Tutoring.Api.Features.Users.Exceptions;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Auth.DataExport;

public sealed class DataExportHandler(TutoringDbContext db, TimeProvider timeProvider)
    : IRequestHandler<DataExportCommand, DataExportResponse>
{
    public async Task<DataExportResponse> Handle(DataExportCommand request, CancellationToken cancellationToken)
    {
        var exportedAtUtc = timeProvider.GetUtcNow();
        var account = await db.UserAccounts.AsNoTracking()
            .Where(x => x.Id == request.AccountId)
            .Select(x => new ExportAccount(x.Id.Value, x.Email.Value, x.Profile.UserName,
                x.Status.ToString(), x.CreatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new UserAccountNotFoundException(request.AccountId.Value);
        var roles = await db.UserAccountRoles.AsNoTracking()
            .Where(x => x.UserAccountId == request.AccountId)
            .Select(x => x.Role.ToString()).ToListAsync(cancellationToken);
        var agreements = db.TutoringAgreements.ForParticipant(request.AccountId);
        var agreementIds = agreements.Select(x => x.Id);
        var billingAccounts = db.BillingAccounts.Where(x => agreementIds.Contains(x.TutoringAgreementId));
        var billingIds = billingAccounts.Select(x => x.Id);

        var studentsExport = await db.Students.Where(x => x.UserAccountId == request.AccountId).AsNoTracking()
            .Select(x => new ExportStudent(
                x.Id.Value,
                x.DisplayName.Value,
                x.Status.ToString(),
                x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        var tutorsExport = await db.Tutors.Where(x => x.UserAccountId == request.AccountId).AsNoTracking()
            .Select(x => new ExportTutor(
                x.Id.Value,
                x.Status.ToString(),
                x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        var agreementsExport = await agreements.AsNoTracking()
            .Select(x => new ExportAgreement(
                x.Id.Value,
                x.TutorId.Value,
                x.StudentId.Value,
                x.Subject.Name,
                x.AgreementTitle.Value,
                (decimal?)x.HourlyRate!.PricePerHour.Amount,
                x.HourlyRate!.PricePerHour.Currency.Code,
                x.Status.ToString(),
                x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        var lessonsExport = await db.Lessons.Where(x => agreementIds.Contains(x.TutoringAgreementId)).AsNoTracking()
            .Select(x => new ExportLesson(
                x.Id.Value,
                x.TutoringAgreementId.Value,
                x.LessonSeriesId.HasValue ? x.LessonSeriesId.Value.Value : (Guid?)null,
                x.TimeSlot.StartsAtUtc,
                x.TimeSlot.EndsAtUtc,
                x.PlannedTopic,
                x.Status.ToString(),
                x.CancelledAtUtc,
                x.LessonCancellationParty.ToString(),
                x.CancellationReason!.Text,
                x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        var seriesExport = await db.LessonSeries.Where(x => agreementIds.Contains(x.TutoringAgreementId)).AsNoTracking()
            .Select(x => new ExportSeries(
                x.Id.Value,
                x.TutoringAgreementId.Value,
                x.DayOfWeek.ToString(),
                x.StartsAt,
                x.Duration,
                x.StartsOn,
                x.EndsOn,
                x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        var billingAccountsExport = await billingAccounts.AsNoTracking()
            .Select(x => new ExportBillingAccount(
                x.Id.Value,
                x.TutoringAgreementId.Value,
                x.Status.ToString(),
                x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        var chargesExport = await db.LessonCharges.Where(x => billingIds.Contains(x.BillingAccountId)).AsNoTracking()
            .Select(x => new ExportCharge(
                x.Id.Value,
                x.BillingAccountId.Value,
                x.LessonId.Value,
                x.Amount.Amount,
                x.Amount.Currency.Code,
                x.ChargedAtUtc,
                x.Status.ToString(),
                x.Description,
                x.PaymentId.HasValue ? x.PaymentId.Value.Value : (Guid?)null))
            .ToListAsync(cancellationToken);

        var paymentsExport = await db.Payments.Where(x => billingIds.Contains(x.BillingAccountId)).AsNoTracking()
            .Select(x => new ExportPayment(
                x.Id.Value,
                x.BillingAccountId.Value,
                x.Amount.Amount,
                x.Amount.Currency.Code,
                x.PaidAtUtc,
                x.Reference!.Value))
            .ToListAsync(cancellationToken);

        var invitationsExport = await db.StudentInvitations.Where(x => x.Tutor.UserAccountId == request.AccountId || x.Recipient.Value == account.Email).AsNoTracking()
            .Select(x => new ExportInvitation(
                x.Id.Value,
                x.Subject.Name,
                x.Title.Value,
                (decimal?)x.HourlyRate!.PricePerHour.Amount,
                x.HourlyRate!.PricePerHour.Currency.Code,
                x.Status.ToString(),
                x.CreatedAtUtc,
                x.ValidUntilUtc))
            .ToListAsync(cancellationToken);

        var materialsExport = await db.LearningMaterials.Where(x => x.UploadedByUserAccountId == request.AccountId).AsNoTracking()
            .Select(x => new ExportMaterial(
                x.Id.Value,
                x.TutoringAgreementId.Value,
                x.LessonId.HasValue ? x.LessonId.Value.Value : (Guid?)null,
                x.Title,
                x.File.FileName,
                x.File.ContentType,
                x.File.Size.Bytes,
                x.Status.ToString(),
                x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        var materialAssignmentsExport = await db.MaterialAssignments.Where(x => agreementIds.Contains(x.TutoringAgreementId)).AsNoTracking()
            .Select(x => new ExportMaterialAssignment(
                x.Id.Value,
                x.LearningMaterialId.Value,
                x.TutoringAgreementId.Value,
                x.LessonId.HasValue ? x.LessonId.Value.Value : (Guid?)null,
                x.Status.ToString(),
                x.AssignedAtUtc))
            .ToListAsync(cancellationToken);

        var sessionsExport = await db.RefreshTokens.Where(x => x.UserAccountId == request.AccountId).AsNoTracking()
            .Select(x => new ExportSession(
                x.CreatedAtUtc,
                x.ExpiresAtUtc,
                x.RevokedAtUtc,
                x.CreatedByIp,
                x.CreatedByUserAgent))
            .ToListAsync(cancellationToken);

        return new DataExportResponse(1, exportedAtUtc, account, roles,
            studentsExport, tutorsExport, agreementsExport, lessonsExport, seriesExport, billingAccountsExport, chargesExport, paymentsExport, invitationsExport, materialsExport, materialAssignmentsExport, sessionsExport);
    }
}
