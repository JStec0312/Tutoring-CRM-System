using Tutoring.Domain.Common;

namespace Tutoring.Domain.Lessons;

public sealed class LessonWhiteboard : Entity<LessonWhiteboardId>
{
    public const int MaxSceneLength = 2_000_000;

    private LessonWhiteboard()
    {
    }

    public LessonId LessonId { get; private set; }

    public string SceneJson { get; private set; } =
        """{"elements":[],"files":{}}""";

    public long Version { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public LessonWhiteboard(
        LessonId lessonId,
        DateTimeOffset createdAtUtc)
    {
        if (lessonId.Value == Guid.Empty)
        {
            throw new ArgumentException(
                "A lesson ID is required.",
                nameof(lessonId));
        }

        LessonId = lessonId;
        UpdatedAtUtc = createdAtUtc;
    }

    public void UpdateScene(
        string sceneJson,
        DateTimeOffset updatedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(sceneJson))
        {
            throw new ArgumentException(
                "The whiteboard scene is required.",
                nameof(sceneJson));
        }

        if (sceneJson.Length > MaxSceneLength)
        {
            throw new ArgumentException(
                $"The whiteboard scene cannot exceed {MaxSceneLength} characters.",
                nameof(sceneJson));
        }

        SceneJson = sceneJson;
        Version++;
        UpdatedAtUtc = updatedAtUtc;
    }
}