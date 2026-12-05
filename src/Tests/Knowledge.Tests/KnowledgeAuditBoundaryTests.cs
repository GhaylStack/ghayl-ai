using GhaylAI.Modules.Auditing.Contracts;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Domain;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class KnowledgeAuditBoundaryTests
{
    [Fact]
    public void Every_persisted_knowledge_entity_is_exempt_from_copied_value_auditing()
    {
        using var database = new KnowledgeTestDatabase();
        using var db = database.Create("tenant-a");
        var entities = db.Model.GetEntityTypes().Where(type => type.ClrType.Namespace == typeof(KnowledgeDocument).Namespace).ToArray();
        entities.ShouldNotBeEmpty();
        foreach (var entity in entities)
            typeof(IAuditExempt).IsAssignableFrom(entity.ClrType).ShouldBeTrue(entity.ClrType.Name);
    }

    [Fact]
    public async Task Every_knowledge_endpoint_retains_activity_audit_but_excludes_body_previews()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Services.AddApiVersioning();
        builder.Services.AddAuthorization();
        builder.Services.AddOptions<KnowledgeOptions>();
        builder.Services.AddOptions<MeetingOptions>();
        builder.Services.AddScoped<KnowledgeAccess>();
        builder.Services.AddScoped<KnowledgeCollections>();
        builder.Services.AddScoped<KnowledgeDocuments>();
        builder.Services.AddScoped<KnowledgeAssistant>();
        builder.Services.AddScoped<KnowledgeMeetings>();
        builder.Services.AddSingleton<GenerationAdmission>();
        builder.Services.AddScoped<LocalModelChatClient>();
        builder.Services.AddScoped<IKnowledgeEmbeddingClient, LocalEmbeddingClient>();
        builder.Services.AddScoped<IKnowledgeRetriever, LexicalKnowledgeRetriever>();
        builder.Services.AddSingleton<ILocalOcrService, LocalOcrService>();
        await using var app = builder.Build();
        new KnowledgeModule().MapEndpoints(app);
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).ToArray();
        endpoints.ShouldNotBeEmpty();
        foreach (var endpoint in endpoints)
        {
            var metadata = endpoint.Metadata.GetMetadata<NoAuditAttribute>();
            metadata.ShouldNotBeNull(endpoint.DisplayName);
            metadata.BodyOnly.ShouldBeTrue(endpoint.DisplayName);
        }
    }
}

