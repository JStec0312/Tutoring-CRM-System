using Tutoring.Api.Features.Common.Authorization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Tutors.Exceptions;
using Tutoring.Domain.Billing;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Tutors.UpdateTutoringAgreementHourlyRate;

public sealed class UpdateTutoringAgreementHourlyRateHandler(
    TutoringDbContext dbContext,
    ILogger<UpdateTutoringAgreementHourlyRateHandler> logger)
    : IRequestHandler<UpdateTutoringAgreementHourlyRateCommand>
{
    public async Task Handle(
        UpdateTutoringAgreementHourlyRateCommand request,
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

        var hourlyRate =  request.HourlyRate is null ? null : new HourlyRate(
                new Money(
                    request.HourlyRate.Value,
                    new Currency("PLN")));

        agreement.UpdateHourlyRate(hourlyRate);

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Tutoring agreement hourly rate updated. TutorId: {TutorId}, TutoringAgreementId: {TutoringAgreementId}, TraceId: {TraceId}",
            tutor.Id.Value,
            agreement.Id.Value,
            request.RequestMetadata.TraceId);
    }
}
