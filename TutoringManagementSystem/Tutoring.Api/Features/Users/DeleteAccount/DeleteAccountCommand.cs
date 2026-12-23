using MediatR;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Users.DeleteAccount;

public sealed record DeleteAccountCommand(UserAccountId AccountId, bool ConfirmDeletion)
    : IRequest<DeleteAccountResponse>;
