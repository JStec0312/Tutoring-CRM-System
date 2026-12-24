using Microsoft.EntityFrameworkCore;
using Tutoring.Domain.Billing;
using Tutoring.Domain.Identity;
using Tutoring.Domain.LearningMaterials;
using Tutoring.Domain.Lessons;
using Tutoring.Domain.LessonSeries;
using Tutoring.Domain.StudentInvitations;
using Tutoring.Domain.Students;
using Tutoring.Domain.TutoringAgreements;
using Tutoring.Domain.Tutors;
using Tutoring.Infrastructure.Authentication.EmailVerification;
using Tutoring.Infrastructure.Authentication.Google;
using Tutoring.Infrastructure.Authentication.Passwords;
using Tutoring.Infrastructure.Authentication.RefreshTokens;
using Tutoring.Infrastructure.Mailing;

namespace Tutoring.Infrastructure.Persistence;

public sealed class TutoringDbContext
    : DbContext
{
    public TutoringDbContext(
        DbContextOptions<TutoringDbContext> options)
        : base(options)
    {
    }

    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();
    public DbSet<Tutoring.Infrastructure.Authentication.ParentalConsent.ParentalConsentRequest> ParentalConsentRequests
        => Set<Tutoring.Infrastructure.Authentication.ParentalConsent.ParentalConsentRequest>();

    public DbSet<UserAccountRole> UserAccountRoles => Set<UserAccountRole>();

    public DbSet<Tutor> Tutors => Set<Tutor>();

    public DbSet<Student> Students => Set<Student>();

    public DbSet<TutoringAgreement> TutoringAgreements => Set<TutoringAgreement>();

    public DbSet<Tutoring.Domain.Parents.ParentInvitation> ParentInvitations => Set<Tutoring.Domain.Parents.ParentInvitation>();
    public DbSet<Tutoring.Domain.Parents.ParentStudentLink> ParentStudentLinks => Set<Tutoring.Domain.Parents.ParentStudentLink>();

    public DbSet<StudentInvitation> StudentInvitations => Set<StudentInvitation>();

    public DbSet<Lesson> Lessons => Set<Lesson>();

    public DbSet<LessonNote> LessonNotes => Set<LessonNote>();

    public DbSet<BillingAccount> BillingAccounts => Set<BillingAccount>();

    public DbSet<LessonCharge> LessonCharges => Set<LessonCharge>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<LearningMaterial> LearningMaterials => Set<LearningMaterial>();

    public DbSet<MaterialAssignment> MaterialAssignments => Set<MaterialAssignment>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<GoogleAuthenticationChallenge> GoogleAuthenticationChallenges => Set<GoogleAuthenticationChallenge>();
    public DbSet<GoogleSignInAccountLink> GoogleSignInAccountLinks => Set<GoogleSignInAccountLink>();
    public DbSet<GoogleSignInContinuation> GoogleSignInContinuations => Set<GoogleSignInContinuation>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<EmailVerificationToken> EmailVerificationTokens => Set<EmailVerificationToken>();
    public DbSet<LessonSeries> LessonSeries => Set<LessonSeries>();

    public DbSet<LessonWhiteboard> LessonWhiteboards => Set<LessonWhiteboard>();
    protected override void OnModelCreating(
        ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(TutoringDbContext).Assembly);
    }

    
}
