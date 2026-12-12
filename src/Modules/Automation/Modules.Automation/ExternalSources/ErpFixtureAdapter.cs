using System.Text.Json;

namespace GhaylAI.Modules.Automation.ExternalSources;

/// <summary>Parses a fictional ERP document feed so vendor selection is independent of the integration contract.</summary>
public sealed class ErpFixtureAdapter : IExternalSourceAdapter
{
    public ExternalSourceProvider Provider => ExternalSourceProvider.ErpFixture;

    public ExternalSourcePage ParsePage(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("documents", out var entries) ||
            entries.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("An ERP fixture page requires a documents array.");

        var changes = new List<ExternalSourceChange>();
        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || OptionalString(entry, "id") is not { } id)
                throw new InvalidDataException("An ERP fixture document requires an ID.");
            if (!entry.TryGetProperty("removed", out var removed) || removed.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("An ERP fixture document requires an explicit removal state.");
            bool isRemoved = removed.GetBoolean();
            changes.Add(new ExternalSourceChange(id, isRemoved ? null : OptionalString(entry, "title"),
                isRemoved ? null : OptionalString(entry, "revision"), isRemoved));
        }

        return new ExternalSourcePage(changes, OptionalString(root, "nextCursor"), OptionalString(root, "checkpoint"));
    }

    private static string? OptionalString(JsonElement element, string field)
    {
        if (!element.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"ERP fixture field '{field}' must be a string.");
        return value.GetString();
    }
}
