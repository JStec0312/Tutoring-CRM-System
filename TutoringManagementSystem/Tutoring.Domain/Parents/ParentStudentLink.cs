using Tutoring.Domain.Identity;
using Tutoring.Domain.Students;
namespace Tutoring.Domain.Parents;

public sealed class ParentStudentLink
{
    private ParentStudentLink() { }
    public UserAccountId ParentAccountId { get; private set; }
    public UserAccount ParentAccount { get; private set; } = null!;
    public StudentId StudentId { get; private set; }
    public Student Student { get; private set; } = null!;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public ParentStudentLink(UserAccountId parentAccountId, StudentId studentId, DateTimeOffset createdAtUtc)
    {
        ParentAccountId = parentAccountId;
        StudentId = studentId;
        CreatedAtUtc = createdAtUtc;
    }
}
