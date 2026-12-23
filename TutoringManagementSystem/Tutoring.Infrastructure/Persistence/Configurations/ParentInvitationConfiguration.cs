using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Parents;
namespace Tutoring.Infrastructure.Persistence.Configurations;

internal sealed class ParentInvitationConfiguration : IEntityTypeConfiguration<ParentInvitation>
{
    public void Configure(EntityTypeBuilder<ParentInvitation> builder)
    {
        builder.ToTable("ParentInvitations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasStronglyTypedEntityId(value => new ParentInvitationId(value));
        builder.Property(x => x.ParentAccountId).HasStronglyTypedId(value => new UserAccountId(value), "ParentAccountId");
        builder.OwnsOne(x => x.Recipient, recipient =>
        {
            recipient.Property(x => x.Value).HasColumnName("RecipientEmail").HasMaxLength(320).IsRequired();
        });
        builder.Navigation(x => x.Recipient).IsRequired();
        builder.Property(x => x.TokenHash).HasMaxLength(256).IsRequired();
        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(50).IsConcurrencyToken();
        builder.HasOne(x => x.ParentAccount).WithMany().HasForeignKey(x => x.ParentAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
