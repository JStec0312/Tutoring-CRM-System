using Tutoring.Domain.Identity;
using Tutoring.Domain.Lessons;
using Tutoring.Domain.TutoringAgreements;

namespace Tutoring.UnitTest.Lessons;

public sealed class LessonWhiteboardTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NewWhiteboard_IsEmptyAndBelongsToItsLesson()
    {
        var lessonId = LessonId.New();
        var whiteboard = new LessonWhiteboard(lessonId, Now);

        Assert.Equal(lessonId, whiteboard.LessonId);
        Assert.Equal("""{"elements":[],"files":{}}""", whiteboard.SceneJson);
        Assert.Equal(0L, whiteboard.Version);
        Assert.Equal(Now, whiteboard.UpdatedAtUtc);
        Assert.Throws<ArgumentException>(() => new LessonWhiteboard(new LessonId(Guid.Empty), Now));
    }

    [Fact]
    public void UpdatingScene_AdvancesTheVersionAndTimestamp()
    {
        var whiteboard = new LessonWhiteboard(LessonId.New(), Now);
        const string scene = """{"elements":[{"id":"shape"}],"files":{}}""";

        whiteboard.UpdateScene(scene, Now.AddMinutes(1));
        whiteboard.UpdateScene(scene, Now.AddMinutes(2));

        Assert.Equal(scene, whiteboard.SceneJson);
        Assert.Equal(2L, whiteboard.Version);
        Assert.Equal(Now.AddMinutes(2), whiteboard.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void InvalidScene_DoesNotChangeTheWhiteboard(string? scene)
    {
        var whiteboard = new LessonWhiteboard(LessonId.New(), Now);

        Assert.Throws<ArgumentException>(() => whiteboard.UpdateScene(scene!, Now.AddMinutes(1)));
        Assert.Equal(0L, whiteboard.Version);
        Assert.Equal(Now, whiteboard.UpdatedAtUtc);
    }

    [Fact]
    public void OversizedScene_DoesNotChangeTheWhiteboard()
    {
        var whiteboard = new LessonWhiteboard(LessonId.New(), Now);

        Assert.Throws<ArgumentException>(() => whiteboard.UpdateScene(
            new string('x', LessonWhiteboard.MaxSceneLength + 1), Now.AddMinutes(1)));
        Assert.Equal(0L, whiteboard.Version);
        Assert.Equal(Now, whiteboard.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(LessonStatus.Scheduled)]
    [InlineData(LessonStatus.Completed)]
    [InlineData(LessonStatus.Cancelled)]
    [InlineData(LessonStatus.Missed)]
    public void OnlyInProgressLessons_AllowEditing(LessonStatus status)
    {
        var lesson = new Lesson(TutoringAgreementId.New(), new TimeSlot(Now, Now.AddHours(1)), Now);
        switch (status)
        {
            case LessonStatus.Completed:
                lesson.Start(Now);
                lesson.Complete(Now.AddMinutes(1));
                break;
            case LessonStatus.Cancelled:
                lesson.Cancel(LessonCancellationParty.Tutor, null, UserAccountId.New(), Now);
                break;
            case LessonStatus.Missed:
                lesson.MarkAsMissed(Now.AddHours(1));
                break;
        }

        var error = Assert.Throws<LessonWhiteboardReadOnlyException>(lesson.EnsureWhiteboardCanBeEdited);
        Assert.Equal("Lessons.WhiteboardReadOnly", error.Code);
    }

    [Fact]
    public void InProgressLesson_CanBeEditedUntilCompletion()
    {
        var lesson = new Lesson(TutoringAgreementId.New(), new TimeSlot(Now, Now.AddHours(1)), Now);
        lesson.Start(Now);

        lesson.EnsureWhiteboardCanBeEdited();
        lesson.Complete(Now.AddMinutes(1));

        Assert.Throws<LessonWhiteboardReadOnlyException>(lesson.EnsureWhiteboardCanBeEdited);
    }
}
