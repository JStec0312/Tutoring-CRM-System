using Microsoft.EntityFrameworkCore;
using Tutoring.Api.Features.Students.Exceptions;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Students;
using Tutoring.Infrastructure.Persistence;

namespace Tutoring.Api.Features.Parents.Common;

internal static class ParentStudentAccess
{
    public static async Task<UserAccountId> GetStudentAccountIdAsync(
        TutoringDbContext db, UserAccountId parentAccountId, Guid studentId, CancellationToken cancellationToken)
    {
        var id = new StudentId(studentId);
        var accountId = await db.ParentStudentLinks.AsNoTracking()
            .Where(link => link.ParentAccountId == parentAccountId && link.StudentId == id &&
                link.ParentAccount.Status == AccountStatus.Active && link.Student.Status == StudentStatus.Active &&
                link.Student.Account != null && link.Student.Account.Status == AccountStatus.Active)
            .Select(link => link.Student.UserAccountId)
            .SingleOrDefaultAsync(cancellationToken);

        if (accountId is null)
        {
            throw new StudentNotFoundException(studentId);
        }

        return accountId.Value;
    }
}
