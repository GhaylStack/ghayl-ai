using Asp.Versioning;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Persistence;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Framework.Web.Modules;
using GhaylAI.Modules.Auditing.Contracts;
using GhaylAI.Modules.Files.Contracts;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

[assembly: GhaylModule(typeof(GhaylAI.Modules.Knowledge.KnowledgeModule), 960)]

namespace GhaylAI.Modules.Knowledge;

public sealed class KnowledgeModule : IModule
{
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        PermissionConstants.Register(KnowledgePermissions.All);
        builder.Services.AddOptions<KnowledgeOptions>()
            .Configure<IConfiguration>((options, configuration) =>
            {
                // The binder appends array entries to property initializers. An explicit
                // language list replaces the defaults, including invalid empty/null lists.
                if (configuration.GetSection("Knowledge:Ocr").GetChildren()
                    .Any(section => section.Key.Equals(nameof(OcrOptions.Languages), StringComparison.OrdinalIgnoreCase)))
                    options.Ocr.Languages = [];
            })
            .BindConfiguration("Knowledge");
        builder.Services.AddHeroDbContext<KnowledgeDbContext>();
        builder.Services.AddScoped<IDbInitializer, KnowledgeDbInitializer>();
        builder.Services.AddScoped<KnowledgeAccess>();
        builder.Services.AddScoped<KnowledgeCollections>();
        builder.Services.AddScoped<KnowledgeDocuments>();
        builder.Services.AddScoped<KnowledgeSourceReviews>();
        builder.Services.AddScoped<DocumentExtractor>();
        builder.Services.AddSingleton<IOcrProcessRunner, OcrProcessRunner>();
        builder.Services.AddSingleton<ILocalOcrService, LocalOcrService>();
        builder.Services.AddScoped<KnowledgeAssistant>();
        builder.Services.AddScoped<IKnowledgeCollectionGate>(services => services.GetRequiredService<KnowledgeCollections>());
        builder.Services.AddScoped<IKnowledgeDocumentOperations>(services => services.GetRequiredService<KnowledgeDocuments>());
        builder.Services.AddScoped<IKnowledgeConversationOperations>(services => services.GetRequiredService<KnowledgeAssistant>());
        builder.Services.AddScoped<IKnowledgeWorkflowSession, KnowledgeWorkflowSession>();
        builder.Services.AddSingleton<IOptions<IKnowledgeUploadLimit>, WorkflowUploadLimit>();
        builder.Services.AddOptions<MeetingOptions>().BindConfiguration("Knowledge:Meetings");
        builder.Services.AddSingleton<IMeetingProcessRunner, MeetingProcessRunner>();
        builder.Services.AddSingleton<IMeetingTranscriber, LocalWhisperTranscriber>();
        builder.Services.AddScoped<KnowledgeMeetings>();
        builder.Services.AddSingleton<KnowledgeEmbeddingCache>();
        builder.Services.AddSingleton<KnowledgeIndexAdmission>();
        builder.Services.AddHttpClient(KnowledgeIndexProfiles.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
        builder.Services.AddScoped<KnowledgeIndexProfiles>();
        builder.Services.AddScoped<KnowledgeIndexOperations>();
        builder.Services.AddScoped<IKnowledgeRetriever, HybridKnowledgeRetriever>();
        builder.Services.AddHttpClient<LocalEmbeddingClient>(client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        builder.Services.AddScoped<IKnowledgeEmbeddingClient>(provider => provider.GetRequiredService<LocalEmbeddingClient>());
        builder.Services.AddScoped<IFileAccessPolicy, KnowledgeFilePolicy>();
        builder.Services.AddSingleton<GenerationAdmission>();
        builder.Services.AddHttpClient<LocalModelChatClient>(client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        builder.Services.AddScoped<IChatClient>(provider => provider.GetRequiredService<LocalModelChatClient>());
        builder.Services.AddHealthChecks().AddDbContextCheck<KnowledgeDbContext>("db:knowledge");
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var versions = endpoints.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).ReportApiVersions().Build();
        var group = endpoints.MapGroup("api/v{version:apiVersion}/knowledge")
            .WithTags("Knowledge").WithApiVersionSet(versions).RequireAuthorization().NoAuditBody();
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context).ConfigureAwait(false);
        });
        MapReadEndpoints(group);
        KnowledgeIndexEndpoints.Map(group);
        KnowledgeSourceReviewEndpoints.Map(group);
        MapCollectionEndpoints(group);
        MapDocumentEndpoints(group);
        MeetingEndpoints.MapMeetings(group);
        group.MapPost("/ask", async (AskRequest request, KnowledgeAssistant assistant, CancellationToken ct) =>
            Results.Ok(await assistant.AskAsync(request, ct).ConfigureAwait(false)))
            .WithName("AskKnowledge").RequirePermission(KnowledgePermissions.Ask);
    }

    private static void MapReadEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/status", async (KnowledgeAccess access, LocalModelChatClient model, IKnowledgeRetriever retriever,
            IKnowledgeEmbeddingClient embeddings, ILocalOcrService ocr, IOptions<KnowledgeOptions> options,
            KnowledgeDbContext db, KnowledgeIndexProfiles profiles, CancellationToken ct) =>
        {
            string tenant = access.RequireTenant();
            var active = await KnowledgeIndexProfiles.ReadActiveAsync(db, tenant, ct).ConfigureAwait(false);
            string embeddingModel = active is null ? options.Value.Embedding.Model : "ghayl-embed-" + active.ArtifactSha256;
            var generationAvailability = model.IsAvailableAsync(ct);
            var embeddingAvailability = CheckEmbeddingAsync(active, embeddings, profiles, ct);
            var ocrAvailability = ocr.GetCapabilitiesAsync(ct);
            await Task.WhenAll(generationAvailability, embeddingAvailability, ocrAvailability).ConfigureAwait(false);
            bool available = await generationAvailability.ConfigureAwait(false);
            bool embeddingAvailable = await embeddingAvailability.ConfigureAwait(false);
            var ocrCapability = await ocrAvailability.ConfigureAwait(false);
            string ocrLimitation = ocrCapability.ScannedPdfAvailable
                ? "OCR runs locally for images and scanned PDF pages. Recognition may contain errors; OCR sources are labelled by page."
                : "Image and scanned PDF OCR depend on the local OCR capability status and installed language data.";
            return Results.Ok(new KnowledgeStatusDto(retriever.Mode, options.Value.Generation.Provider, options.Value.Generation.Model,
                available, ocrCapability.ImagesAvailable ? DocumentExtractor.FormatsWithOcr : DocumentExtractor.SupportedFormats, options.Value.MaxUploadBytes,
                ["Semantic retrieval uses the tenant's active generation when configured. Tenants without one embed authorized current documents on demand.",
                    "Semantic service failures are explicit. Lexical search remains separately selectable.",
                    ocrLimitation,
                    "Each question is grounded independently; previous answers are not used as evidence.",
                    "Source text is stored privately in the database. Uploaded original binaries are not retained by this ingestion endpoint."],
                embeddingModel, embeddingAvailable, ocrCapability));
        }).WithName("GetKnowledgeStatus").RequirePermission(KnowledgePermissions.Read);

        group.MapPost("/search", async (SearchRequest request, IKnowledgeRetriever retriever, CancellationToken ct) =>
            Results.Ok(await retriever.RetrieveAsync(request, ct).ConfigureAwait(false)))
            .WithName("SearchKnowledge").RequirePermission(KnowledgePermissions.Read);
        group.MapGet("/conversations", async (KnowledgeAssistant assistant, CancellationToken ct) =>
            Results.Ok(await assistant.ListConversationsAsync(ct).ConfigureAwait(false)))
            .WithName("ListKnowledgeConversations").RequirePermission(KnowledgePermissions.Read);
        group.MapGet("/conversations/{id:guid}", async (Guid id, KnowledgeAssistant assistant, CancellationToken ct) =>
            Results.Ok(await assistant.ReadConversationAsync(id, ct).ConfigureAwait(false)))
            .WithName("GetKnowledgeConversation").RequirePermission(KnowledgePermissions.Read);
    }

    private static async Task<bool> CheckEmbeddingAsync(Domain.KnowledgeIndexGeneration? active,
        IKnowledgeEmbeddingClient embeddings, KnowledgeIndexProfiles profiles, CancellationToken ct)
    {
        try
        {
            var selected = active is null ? embeddings : profiles.Resolve(active).Client;
            return await selected.IsAvailableAsync(ct).ConfigureAwait(false);
        }
        catch (CustomException) when (active is not null)
        {
            return false;
        }
    }

    private static void MapCollectionEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/collections", async (KnowledgeCollections collections, CancellationToken ct) =>
            Results.Ok(await collections.ListAsync(ct).ConfigureAwait(false)))
            .WithName("ListKnowledgeCollections").RequirePermission(KnowledgePermissions.Read);
        group.MapPost("/collections", async (CollectionRequest request, KnowledgeCollections collections, CancellationToken ct) =>
            Results.Ok(await collections.CreateAsync(request, ct).ConfigureAwait(false)))
            .WithName("CreateKnowledgeCollection").RequirePermission(KnowledgePermissions.Manage);
        group.MapPut("/collections/{id:guid}", async (Guid id, CollectionRequest request, KnowledgeCollections collections, CancellationToken ct) =>
            Results.Ok(await collections.UpdateAsync(id, request, ct).ConfigureAwait(false)))
            .WithName("UpdateKnowledgeCollection").RequirePermission(KnowledgePermissions.Manage);
        group.MapDelete("/collections/{id:guid}", async (Guid id, KnowledgeCollections collections, CancellationToken ct) =>
        {
            await collections.DeleteAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        }).WithName("DeleteKnowledgeCollection").RequirePermission(KnowledgePermissions.Manage);
    }

    private static void MapDocumentEndpoints(RouteGroupBuilder group)
    {
        group.MapGet("/collections/{id:guid}/documents", async (Guid id, KnowledgeDocuments documents, CancellationToken ct) =>
            Results.Ok(await documents.ListAsync(id, ct).ConfigureAwait(false)))
            .WithName("ListKnowledgeDocuments").RequirePermission(KnowledgePermissions.Read);
        group.MapGet("/documents/{id:guid}", async (Guid id, [FromQuery] int? version, KnowledgeDocuments documents, CancellationToken ct) =>
            Results.Ok(await documents.ReadAsync(id, version, ct).ConfigureAwait(false)))
            .WithName("GetKnowledgeDocument").RequirePermission(KnowledgePermissions.Read);
        group.MapPost("/collections/{id:guid}/documents/text", async (Guid id, TextDocumentRequest request, KnowledgeDocuments documents, CancellationToken ct) =>
            Results.Ok(await documents.AddTextAsync(id, request, ct).ConfigureAwait(false)))
            .WithName("AddKnowledgeText").RequirePermission(KnowledgePermissions.Manage);
        // A distinct route fails closed on older servers that do not enforce the private import guard.
        group.MapPost("/collections/{id:guid}/documents/owner-only-text", async (Guid id, [FromQuery] int revision, TextDocumentRequest request, KnowledgeDocuments documents, CancellationToken ct) =>
            Results.Ok(await documents.ImportOwnerOnlyTextAsync(id, revision, request, ct).ConfigureAwait(false)))
            .WithName("ImportOwnerOnlyKnowledgeText").RequirePermission(KnowledgePermissions.Manage);
        group.MapPost("/collections/{id:guid}/documents/upload", UploadAsync)
            .WithName("UploadKnowledgeDocument").RequirePermission(KnowledgePermissions.Manage)
            .WithMetadata(new RequestSizeLimitAttribute(9 * 1024 * 1024));
        group.MapDelete("/documents/{id:guid}", async (Guid id, KnowledgeDocuments documents, CancellationToken ct) =>
        {
            await documents.DeleteAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        }).WithName("DeleteKnowledgeDocument").RequirePermission(KnowledgePermissions.Manage);
    }

    private static async Task<IResult> UploadAsync(Guid id, HttpRequest request, KnowledgeDocuments documents,
        IOptions<KnowledgeOptions> options, CancellationToken ct)
    {
        if (!request.HasFormContentType) throw KnowledgeFaults.MultipartRequired();
        var form = await request.ReadFormAsync(ct).ConfigureAwait(false);
        var file = form.Files.GetFile("file") ?? throw KnowledgeFaults.FileRequired();
        if (form.Files.Count != 1 || file.Length > options.Value.MaxUploadBytes) throw KnowledgeFaults.FileUpload();
        Guid? documentId = null;
        if (!string.IsNullOrWhiteSpace(form["documentId"]))
        {
            if (!Guid.TryParse(form["documentId"], out Guid parsed)) throw KnowledgeFaults.DocumentId();
            documentId = parsed;
        }
        int? expectedVersion = null;
        if (!string.IsNullOrWhiteSpace(form["expectedVersion"]))
        {
            if (!int.TryParse(form["expectedVersion"], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int parsed) || parsed < 1)
                throw KnowledgeFaults.ExpectedVersion();
            expectedVersion = parsed;
        }
        await using var stream = file.OpenReadStream();
        return Results.Ok(await documents.UploadAsync(id, stream, file.FileName, form["title"], documentId, expectedVersion, ct).ConfigureAwait(false));
    }
}

