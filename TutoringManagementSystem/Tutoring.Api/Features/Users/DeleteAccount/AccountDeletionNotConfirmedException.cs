using Tutoring.Domain.Common.Exceptions;

namespace Tutoring.Api.Features.Users.DeleteAccount;

public sealed class AccountDeletionNotConfirmedException()
    : UseCaseException("Users.AccountDeletionNotConfirmed", "Account deletion must be explicitly confirmed.");
