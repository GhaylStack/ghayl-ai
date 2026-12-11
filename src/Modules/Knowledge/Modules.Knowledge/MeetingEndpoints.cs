using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge;

internal static class MeetingEndpoints
{
    internal static void MapMeetings(RouteGroupBuilder group)
    {
        group.MapGet("/meetings/status", (KnowledgeMeetings meetings) => Results.Ok(meetings.GetStatus()))
            .WithName("GetKnowledgeMeetingsStatus").RequirePermission(KnowledgePermissions.Read);
        group.MapPost("/collections/{id:guid}/meetings/transcribe", TranscribeAsync)
            .WithName("TranscribeKnowledgeMeeting").RequirePermission(KnowledgePermissions.Manage)
            .WithMetadata(new RequestSizeLimitAttribute(MeetingOptions.HardMaxUploadBytes + 1024 * 1024));
    }

    private static async Task<IResult> TranscribeAsync(Guid id, HttpRequest request, KnowledgeMeetings meetings,
        KnowledgeAccess access, IOptions<MeetingOptions> options, CancellationToken ct)
    {
        // Multipart parsing itself can spill bytes to disk; reject unauthorized users before parsing it.
        await access.RequireCollectionAsync(id, true, ct).ConfigureAwait(false);
        var status = meetings.GetStatus();
        if (!status.Available)
            throw KnowledgeValidation.Unavailable("Local transcription is unavailable. Check meeting status and install the configured tool and model.");
        bool translate = request.Query.TryGetValue("translateTo", out var targets);
        if (translate && (targets.Count != 1 || targets[0] != "en"))
            throw KnowledgeValidation.Invalid("The supported recording translation target is English (en).");
        if (translate && !status.EnglishTranslationAvailable)
            throw KnowledgeValidation.Unavailable("Recorded translation is disabled by the administrator.");
        // Minimal endpoints must set Kestrel's body feature before the first read; MVC metadata alone
        // does not reliably raise the default 30 MB request limit for a streamed multipart upload.
        var bodyLimit = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (bodyLimit is { IsReadOnly: false }) bodyLimit.MaxRequestBodySize = options.Value.MaxUploadBytes + 1024 * 1024;
        if (request.ContentLength > options.Value.MaxUploadBytes + 1024 * 1024)
            throw KnowledgeValidation.Invalid("Upload one audio file within the configured size limit.");
        using var upload = await MeetingUpload.ReadAsync(request, options.Value.MaxUploadBytes, ct).ConfigureAwait(false);
        Guid? documentId = null;
        if (!string.IsNullOrWhiteSpace(upload.DocumentId))
        {
            if (!Guid.TryParse(upload.DocumentId, out Guid parsed)) throw KnowledgeValidation.Invalid("DocumentId must be a UUID.");
            documentId = parsed;
        }
        await using var stream = upload.OpenAudio();
        return Results.Ok(await meetings.TranscribeAsync(id, stream, upload.FileName, upload.Title, upload.Language,
            documentId, upload.ExpectedVersion, translate, ct).ConfigureAwait(false));
    }
}
