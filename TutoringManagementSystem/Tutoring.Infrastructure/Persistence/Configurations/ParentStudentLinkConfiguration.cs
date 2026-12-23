using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tutoring.Domain.Identity;
using Tutoring.Domain.Parents;
using Tutoring.Domain.Students;
namespace Tutoring.Infrastructure.Persistence.Configurations;

internal sealed class ParentStudentLinkConfiguration : IEntityTypeConfiguration<ParentStudentLink>
{
    public void Configure(EntityTypeBuilder<ParentStudentLink> builder)
    {
        builder.ToTable("ParentStudentLinks");
        builder.HasKey(x => new { x.ParentAccountId, x.StudentId });
        builder.Property(x => x.ParentAccountId).HasStronglyTypedId(value => new UserAccountId(value), "ParentAccountId");
        builder.Property(x => x.StudentId).HasStronglyTypedId(value => new StudentId(value), "StudentId");
        builder.HasOne(x => x.ParentAccount).WithMany().HasForeignKey(x => x.ParentAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
    }
}
