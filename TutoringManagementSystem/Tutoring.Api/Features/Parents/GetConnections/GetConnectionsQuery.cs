using MediatR;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Parents.GetConnections;

public sealed record GetConnectionsQuery(UserAccountId ParentAccountId) : IRequest<IReadOnlyList<LinkedStudentResponse>>;
