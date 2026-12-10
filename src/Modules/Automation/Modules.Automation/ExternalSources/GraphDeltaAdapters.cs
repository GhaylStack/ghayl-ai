using System.Text.Json;

namespace GhaylAI.Modules.Automation.ExternalSources;

/// <summary>Fixture projection of driveItem delta for one selected SharePoint library drive.</summary>
public sealed class GraphSharePointAdapter : IExternalSourceAdapter
{
    public ExternalSourceProvider Provider => ExternalSourceProvider.SharePoint;

    public ExternalSourcePage ParsePage(string json) => GraphDelta.Parse(json, ReadItem);

    private static ExternalSourceChange? ReadItem(JsonElement item, string id)
    {
        // Deletions may carry only the ID and deleted facet. Preserve their position in the feed.
        if (GraphDelta.Facet(item, "deleted"))
            return new(id, null, null, true);

        if (GraphDelta.Facet(item, "remoteItem"))
            return null;

        bool file = GraphDelta.Facet(item, "file");
        bool container = GraphDelta.Facet(item, "folder") || GraphDelta.Facet(item, "package");
        if (file == container)
            throw new JsonException("Expected a file or container facet.");

        return file
            ? new(id, GraphDelta.Text(item, "name"), GraphDelta.Text(item, "eTag"), false)
            : null;
    }
}

/// <summary>
/// Read-only fixture projection of Microsoft Graph message delta for one mailbox folder.
/// Moving a message out of the selected folder removes it from that scope. Require the
/// subject and changeKey projection for live rows. Bodies and attachments are ignored.
/// </summary>
public sealed class GraphMailAdapter : IExternalSourceAdapter
{
    public ExternalSourceProvider Provider => ExternalSourceProvider.Mail;

    public ExternalSourcePage ParsePage(string json) => GraphDelta.Parse(json, ReadMessage);

    private static ExternalSourceChange ReadMessage(JsonElement item, string id)
    {
        if (!GraphDelta.Facet(item, "@removed"))
        {
            if (!item.TryGetProperty("subject", out var subject) || subject.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                throw new JsonException("Expected the message subject projection.");

            string? title = subject.GetString();
            return new(id, string.IsNullOrWhiteSpace(title) ? id : title, GraphDelta.Text(item, "changeKey"), false);
        }

        if (GraphDelta.Text(item.GetProperty("@removed"), "reason") != "deleted")
            throw new JsonException("Unexpected message removal reason.");

        return new(id, null, null, true);
    }
}

internal static class GraphDelta
{
    public static ExternalSourcePage Parse(string json, Func<JsonElement, string, ExternalSourceChange?> read)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 1_048_576)
            throw new JsonException("Invalid Graph fixture size.");

        try
        {
            return ParsePage(json, read);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            // System.Text.Json can defer Unicode decoding until a projected field is read.
            throw new JsonException("Invalid Graph fixture encoding.", exception);
        }
    }

    private static ExternalSourcePage ParsePage(string json, Func<JsonElement, string, ExternalSourceChange?> read)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 32 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("error", out _)
            || !root.TryGetProperty("value", out var items) || items.ValueKind != JsonValueKind.Array
            || items.GetArrayLength() > 1000)
            throw new JsonException("Expected a bounded Graph delta page.");

        // Both link values are opaque fixture state. Never resolve them as network destinations.
        bool more = root.TryGetProperty("@odata.nextLink", out _);
        if (more == root.TryGetProperty("@odata.deltaLink", out _))
            throw new JsonException("Expected exactly one Graph continuation or checkpoint.");

        string cursor = Text(root, more ? "@odata.nextLink" : "@odata.deltaLink");
        var changes = new List<ExternalSourceChange>();
        foreach (var item in items.EnumerateArray())
        {
            if (read(item, Text(item, "id")) is { } change)
                changes.Add(change);
        }

        return new(changes, more ? cursor : null, more ? null : cursor);
    }

    public static bool Facet(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value))
            return false;

        if (value.ValueKind != JsonValueKind.Object)
            throw new JsonException("Invalid Graph facet.");

        return true;
    }

    public static string Text(JsonElement item, string name)
    {
        if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var field)
            && field.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(field.GetString()))
            return field.GetString()!;

        throw new JsonException("Missing or invalid Graph delta field.");
    }
}
