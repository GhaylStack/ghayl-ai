using System.Net;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Localization;

namespace GhaylAI.Modules.Knowledge.Services;

internal static class KnowledgeValidation
{
    internal static string RequiredText(string? value, int maxLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength || value.Contains('\0', StringComparison.Ordinal))
            throw new CustomException($"{field} is required and must contain at most {maxLength} characters.", [], HttpStatusCode.BadRequest)
                .Localized<KnowledgeResources>(KnowledgeResources.RequiredText, maxLength);
        return value.Trim();
    }

    internal static CustomException Invalid(string message) => Create(message, HttpStatusCode.BadRequest);
    internal static CustomException Conflict(string message) => Create(message, HttpStatusCode.Conflict);
    internal static CustomException Unavailable(string message) => Create(message, HttpStatusCode.ServiceUnavailable);

    private static CustomException Create(string message, HttpStatusCode status) =>
        new CustomException(message, [], status).Localized<KnowledgeResources>(message);
}

