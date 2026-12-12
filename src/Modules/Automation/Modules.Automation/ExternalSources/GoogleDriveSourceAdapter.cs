using System.Globalization;
using System.Text.Json;

namespace GhaylAI.Modules.Automation.ExternalSources;

/// <summary>Parses offline fixtures matching Google Drive v3 changes.list.</summary>
public sealed class GoogleDriveSourceAdapter : IExternalSourceAdapter
{
    private const string PageKind = "drive#changeList";
    private const int MaximumPageCharacters = 1_048_576;

    public ExternalSourceProvider Provider => ExternalSourceProvider.GoogleDrive;

    public ExternalSourcePage ParsePage(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaximumPageCharacters)
            throw new JsonException("Google Drive change page exceeds the parser limit.");

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var page = document.RootElement;
        if (page.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected a Google Drive change page.");
        string? kind = ReadString(page, "kind");
        if (kind is not (null or PageKind))
            throw new JsonException("Unexpected Google Drive response kind.");

        string? nextCursor = ReadString(page, "nextPageToken");
        string? checkpoint = ReadString(page, "newStartPageToken");
        if ((nextCursor is null) == (checkpoint is null))
            throw new JsonException("Expected one Google Drive continuation or checkpoint token.");

        if (!page.TryGetProperty("changes", out var changes))
        {
            if (kind == PageKind) return new([], nextCursor, checkpoint);
            throw new JsonException("Expected a Google Drive changes array.");
        }
        if (changes.ValueKind != JsonValueKind.Array)
            throw new JsonException("Expected a Google Drive changes array.");

        var parsed = new List<ExternalSourceChange>(changes.GetArrayLength());
        foreach (var change in changes.EnumerateArray())
            parsed.Add(ParseChange(change));
        return new(parsed, nextCursor, checkpoint);
    }

    private static ExternalSourceChange ParseChange(JsonElement change)
    {
        // A whole-drive access change cannot be represented by a file tombstone.
        if (change.ValueKind != JsonValueKind.Object || ReadString(change, "changeType") != "file")
            throw new JsonException("Expected a Google Drive file change.");

        string id = RequireString(change, "fileId");
        if (ReadFlag(change, "removed"))
            return new(id, null, null, true);

        if (!change.TryGetProperty("file", out var file) || file.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected Google Drive file metadata.");
        if (ReadString(file, "id") is { } nestedId && !string.Equals(id, nestedId, StringComparison.Ordinal))
            throw new JsonException("Google Drive file identifiers disagree.");
        if (ReadFlag(file, "trashed"))
            return new(id, null, null, true);

        string name = RequireString(file, "name");
        string version = RequireString(file, "version");
        if (!long.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            throw new JsonException("Expected a Google Drive file version in int64 string format.");
        return new(id, name, version, false);
    }

    private static bool ReadFlag(JsonElement item, string property)
    {
        if (!item.TryGetProperty(property, out var value))
            return false;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new JsonException("Expected a boolean Google Drive change field."),
        };
    }

    private static string RequireString(JsonElement item, string property) =>
        ReadString(item, property) ?? throw new JsonException("Missing required Google Drive change field.");

    private static string? ReadString(JsonElement item, string property)
    {
        if (!item.TryGetProperty(property, out var value))
            return null;
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new JsonException("Expected a nonempty Google Drive change field.");
        return value.GetString();
    }
}
