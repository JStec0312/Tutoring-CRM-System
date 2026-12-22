using Tutoring.Api.Features.Common.Authorization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Tutors.Exceptions;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Tutors.UpdateTutoringAgreementDetails;

public sealed class UpdateTutoringAgreementDetailsHandler(
    TutoringDbContext dbContext,
    ILogger<UpdateTutoringAgreementDetailsHandler> logger)
    : IRequestHandler<UpdateTutoringAgreementDetailsCommand>
{
    public async Task Handle(
        UpdateTutoringAgreementDetailsCommand request,
        CancellationToken cancellationToken)
    {
        var tutor = await dbContext.Tutors
            .SingleOrDefaultAsync(
                tutor => tutor.UserAccountId == request.UserAccountId,
                cancellationToken);

        if (tutor is null)
        {
            throw new TutorNotFoundException(request.UserAccountId.Value);
        }

        var agreement = await dbContext.TutoringAgreements
            .ForTutor(tutor.Id)
            .SingleOrDefaultAsync(
                agreement =>
                    agreement.Id == new TutoringAgreementId(request.TutoringAgreementId) &&
                    agreement.Status != AgreementStatus.Ended,
                cancellationToken);

        if (agreement is null)
        {
            throw new TutoringAgreementNotFoundByIdException(
                tutor.Id.Value,
                request.TutoringAgreementId);
        }

        var subject = request.Subject is null ? null : new Subject(request.Subject);
        agreement.UpdateTutoringAgreementDetails(
            subject,
            request.Notes);

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Tutoring agreement details updated. TutorId: {TutorId}, TutoringAgreementId: {TutoringAgreementId}, TraceId: {TraceId}",
            tutor.Id.Value,
            agreement.Id.Value,
            request.RequestMetadata.TraceId);
    }
}
