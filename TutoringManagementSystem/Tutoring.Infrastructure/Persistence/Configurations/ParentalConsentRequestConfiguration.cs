using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tutoring.Domain.Identity;
using Tutoring.Infrastructure.Authentication.ParentalConsent;

namespace Tutoring.Infrastructure.Persistence.Configurations;

internal sealed class ParentalConsentRequestConfiguration : IEntityTypeConfiguration<ParentalConsentRequest>
{
    public void Configure(EntityTypeBuilder<ParentalConsentRequest> builder)
    {
        builder.ToTable("ParentalConsentRequests");
        builder.HasKey(request => request.UserAccountId);
        builder.Property(request => request.UserAccountId)
            .HasStronglyTypedId(value => new UserAccountId(value), "UserAccountId");
        builder.Property(request => request.DecisionTokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(request => request.DecisionTokenHash).IsUnique();
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(request => request.UserAccountId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
