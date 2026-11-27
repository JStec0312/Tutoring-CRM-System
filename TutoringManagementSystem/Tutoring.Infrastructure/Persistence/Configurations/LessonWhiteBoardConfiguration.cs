using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tutoring.Domain.Lessons;

namespace Tutoring.Infrastructure.Persistence.Configurations;

internal sealed class LessonWhiteboardConfiguration
    : IEntityTypeConfiguration<LessonWhiteboard>
{
    public void Configure(EntityTypeBuilder<LessonWhiteboard> builder)
    {
        builder.ToTable("LessonWhiteboards");

        builder.HasKey(whiteboard => whiteboard.Id);

        builder.Property(whiteboard => whiteboard.Id)
            .HasStronglyTypedEntityId(
                value => new LessonWhiteboardId(value));

        builder.Property(whiteboard => whiteboard.LessonId)
            .HasStronglyTypedId(
                value => new LessonId(value),
                "LessonId")
            .IsRequired();

        builder.Property(whiteboard => whiteboard.SceneJson)
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(whiteboard => whiteboard.Version)
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(whiteboard => whiteboard.UpdatedAtUtc)
            .HasColumnType("datetimeoffset")
            .IsRequired();

        builder.HasOne<Lesson>()
            .WithOne()
            .HasForeignKey<LessonWhiteboard>(
                whiteboard => whiteboard.LessonId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(whiteboard => whiteboard.LessonId)
            .IsUnique();
    }
}