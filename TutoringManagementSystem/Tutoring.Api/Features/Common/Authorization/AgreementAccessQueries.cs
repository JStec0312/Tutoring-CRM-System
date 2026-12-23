using Tutoring.Domain.Identity;
using Tutoring.Domain.Parents;
using Tutoring.Domain.Students;
using Tutoring.Domain.Lessons;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.Domain.Tutors;

namespace Tutoring.Api.Features.Common.Authorization;

public static class AgreementAccessQueries
{
    public static IQueryable<TutoringAgreement> ForParticipant(
        this IQueryable<TutoringAgreement> agreements, UserAccountId accountId) =>
        agreements.Where(agreement => agreement.Tutor.UserAccountId == accountId ||
                                      agreement.Student.UserAccountId == accountId);

    // Read-only access: mutation handlers must continue to use ForParticipant or ForTutor.
    public static IQueryable<TutoringAgreement> ForReader(
        this IQueryable<TutoringAgreement> agreements, UserAccountId accountId,
        IQueryable<ParentStudentLink> parentLinks) =>
        agreements.Where(agreement => agreement.Tutor.UserAccountId == accountId ||
            agreement.Student.UserAccountId == accountId ||
            parentLinks.Any(link => link.ParentAccountId == accountId && link.StudentId == agreement.StudentId &&
                link.ParentAccount.Status == AccountStatus.Active && link.Student.Status == StudentStatus.Active &&
                link.Student.Account != null && link.Student.Account.Status == AccountStatus.Active));

    public static IQueryable<Lesson> ForParticipant(
        this IQueryable<Lesson> lessons, UserAccountId accountId) =>
        lessons.Where(lesson => lesson.Agreement.Tutor.UserAccountId == accountId ||
                                lesson.Agreement.Student.UserAccountId == accountId);

    public static IQueryable<TutoringAgreement> ForTutor(
        this IQueryable<TutoringAgreement> agreements, UserAccountId accountId) =>
        agreements.Where(agreement => agreement.Tutor.UserAccountId == accountId);

    public static IQueryable<TutoringAgreement> ForTutor(
        this IQueryable<TutoringAgreement> agreements, TutorId tutorId) =>
        agreements.Where(agreement => agreement.TutorId == tutorId);
}
