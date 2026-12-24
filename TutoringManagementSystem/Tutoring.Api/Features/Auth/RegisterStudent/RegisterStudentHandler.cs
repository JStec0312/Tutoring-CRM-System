using Tutoring.Domain.Common;
using Tutoring.Domain.Identity;
using MediatR;
using Tutoring.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Auth.Exceptions;
using Tutoring.Domain.Students;
using Tutoring.Infrastructure.Authentication.EmailVerification;
using Tutoring.Infrastructure.Authentication.Passwords;
using Tutoring.Infrastructure.Authentication.ParentalConsent;
using Tutoring.Infrastructure.Messaging.Contracts;
using Tutoring.Infrastructure.Mailing;
using System.Text.Json;

namespace Tutoring.Api.Features.Auth.RegisterStudent;

public sealed class RegisterStudentHandler(
    TutoringDbContext dbContext,
    IPasswordHasher passwordHasher,
    IPasswordPolicyValidator passwordPolicyValidator,
    IEmailVerificationTokenGenerator emailVerificationTokenGenerator,
    TimeProvider timeProvider,
    ILogger<RegisterStudentHandler> logger
) : IRequestHandler<RegisterStudentCommand, RegisterStudentResponse>
{
    public async Task<RegisterStudentResponse> Handle(
        RegisterStudentCommand request,
        CancellationToken cancellationToken
        )
    {
        var email = new EmailAddress(request.Email);

        var emailAlreadyExists = await dbContext.UserAccounts.AnyAsync(
            user => user.Email.Value == email.Value,
            cancellationToken);

        var userNameAlreadyExists = await dbContext.UserAccounts.AnyAsync(
            user => user.Profile.UserName == request.UserName,
            cancellationToken);

        if (userNameAlreadyExists)
        {
            throw new UsernameAlreadyTakenException(request.UserName);
        }

        if (emailAlreadyExists)
        {
            throw new EmailAlreadyTakenException(request.Email);
        }

        passwordPolicyValidator.Validate(request.Password);

        var passwordHash = new PasswordHash(
            passwordHasher.Hash(request.Password));

        var profile = new PersonalProfile(request.UserName);
        var createdAtUtc = timeProvider.GetUtcNow();

        var userAccount = new UserAccount(
            email: email,
            passwordHash: passwordHash,
            profile: profile,
            createdAtUtc: createdAtUtc);

        userAccount.AssignRole(UserRole.Student);
        userAccount.DeclareStudentAge(request.Is16OrOlder, request.ParentEmail, createdAtUtc);
        var studentDisplayname = new StudentDisplayName(request.UserName);
        var student = new Student(
            userAccountId: userAccount.Id,
            createdAtUtc: createdAtUtc,
            displayName: studentDisplayname);

        dbContext.UserAccounts.Add(userAccount);
        dbContext.Students.Add(student);

        if (userAccount.Is16OrOlder == false)
        {
            ParentalConsentRegistration.Create(dbContext, userAccount, createdAtUtc);
        }
        else
        {
            CreateStudentEmailVerification(userAccount, createdAtUtc);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Registration succeeded. UserId: {UserId}, TraceId: {TraceId}",
            userAccount.Id.Value,
            request.Metadata.TraceId);

        return new RegisterStudentResponse(
            UserId: userAccount.Id.Value,
            ParentalConsentRequired: userAccount.Is16OrOlder == false);
    }

    private void CreateStudentEmailVerification(UserAccount userAccount, DateTimeOffset createdAtUtc)
    {
        var emailVerificationToken = emailVerificationTokenGenerator.Generate(userAccount.Id, createdAtUtc);
        var registrationEvent = new UserRegisteredIntegrationEvent(
            UserId: userAccount.Id.Value,
            Email: userAccount.Email.Value,
            VerificationToken: emailVerificationToken.Value);
        var outboxMessage = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Type = UserRegisteredIntegrationEvent.EventType,
            Payload = JsonSerializer.Serialize(registrationEvent),
            OccurredAtUtc = createdAtUtc,
            RetryCount = 0
        };
        dbContext.EmailVerificationTokens.Add(emailVerificationToken.Token);

        dbContext.OutboxMessages.Add(outboxMessage);
    }
}
