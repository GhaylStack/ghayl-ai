namespace GhaylAI.Modules.Knowledge.Services;

internal static class KnowledgeValidation
{
    internal static string RequiredText(string? value, int maxLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength || value.Contains('\0', StringComparison.Ordinal))
            throw KnowledgeFaults.RequiredText(field, maxLength);
        return value.Trim();
    }
}
