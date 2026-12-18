namespace Tutoring.Api.Features.Tutors.GetAssignedStudents;

public sealed record AssignedStudentResponse(
    Guid StudentId,
    string DisplayName,
    string? Email,
    string Status,
    IReadOnlyCollection<StudentAgreementResponse> Agreements);
