using System.Text.Json;
using Tutoring.Domain.Lessons;

namespace Tutoring.Api.Features.LiveLessons.SaveLessonWhiteboard;

internal static class WhiteboardSceneValidator
{
    public static void Validate(string? sceneJson)
    {
        if (string.IsNullOrWhiteSpace(sceneJson) || sceneJson.Length > LessonWhiteboard.MaxSceneLength)
        {
            throw new InvalidWhiteboardSceneException();
        }

        try
        {
            using var document = JsonDocument.Parse(sceneJson);
            var scene = document.RootElement;
            if (scene.ValueKind != JsonValueKind.Object || scene.EnumerateObject().Count() != 2 ||
                !scene.TryGetProperty("elements", out var elements) || elements.ValueKind != JsonValueKind.Array ||
                !scene.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidWhiteboardSceneException();
            }

            var elementIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var element in elements.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object ||
                    !TryGetString(element, "id", out var id) || !elementIds.Add(id) ||
                    !TryGetString(element, "type", out var type) ||
                    !element.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number ||
                    !version.TryGetInt64(out var versionNumber) || versionNumber < 1)
                {
                    throw new InvalidWhiteboardSceneException();
                }

                var isDeleted = false;
                if (element.TryGetProperty("isDeleted", out var deleted))
                {
                    if (deleted.ValueKind != JsonValueKind.True && deleted.ValueKind != JsonValueKind.False)
                    {
                        throw new InvalidWhiteboardSceneException();
                    }
                    isDeleted = deleted.GetBoolean();
                }

                if (type == "image" && !isDeleted &&
                    (!TryGetString(element, "fileId", out var fileId) || !files.TryGetProperty(fileId, out _)))
                {
                    throw new InvalidWhiteboardSceneException();
                }
            }

            var fileIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in files.EnumerateObject())
            {
                if (!fileIds.Add(file.Name) || file.Value.ValueKind != JsonValueKind.Object ||
                    !TryGetString(file.Value, "id", out var id) || id != file.Name ||
                    !TryGetString(file.Value, "mimeType", out var mimeType) ||
                    !mimeType.StartsWith("image/", StringComparison.Ordinal) ||
                    !TryGetString(file.Value, "dataURL", out var dataUrl))
                {
                    throw new InvalidWhiteboardSceneException();
                }

                var prefix = $"data:{mimeType};base64,";
                if (!dataUrl.StartsWith(prefix, StringComparison.Ordinal) ||
                    Convert.FromBase64String(dataUrl[prefix.Length..]).Length == 0)
                {
                    throw new InvalidWhiteboardSceneException();
                }
            }
        }
        catch (JsonException)
        {
            throw new InvalidWhiteboardSceneException();
        }
        catch (FormatException)
        {
            throw new InvalidWhiteboardSceneException();
        }
    }

    private static bool TryGetString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString()!;
        return !string.IsNullOrWhiteSpace(value);
    }
}
