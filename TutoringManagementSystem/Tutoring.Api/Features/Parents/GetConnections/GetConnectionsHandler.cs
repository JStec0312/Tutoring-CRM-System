using MediatR;
using Microsoft.EntityFrameworkCore;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Students;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Parents.GetConnections;

public sealed class GetConnectionsHandler(TutoringDbContext db)
    : IRequestHandler<GetConnectionsQuery, IReadOnlyList<LinkedStudentResponse>>
{
    public async Task<IReadOnlyList<LinkedStudentResponse>> Handle(GetConnectionsQuery request, CancellationToken cancellationToken)
    {
        return await db.ParentStudentLinks.AsNoTracking()
            .Where(link => link.ParentAccountId == request.ParentAccountId &&
                link.Student.Status == StudentStatus.Active && link.Student.Account != null &&
                link.Student.Account.Status == AccountStatus.Active)
            .OrderBy(link => link.Student.DisplayName.Value)
            .Select(link => new LinkedStudentResponse(link.StudentId.Value, link.Student.DisplayName.Value))
            .ToListAsync(cancellationToken);
    }
}
