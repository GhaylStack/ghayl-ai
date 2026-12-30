using System.Data.Common;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Persistence.Context;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Framework.Shared.Persistence;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Domain;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Knowledge.Data;

public sealed class KnowledgeDbContext(
    IMultiTenantContextAccessor<AppTenantInfo> accessor,
    DbContextOptions<KnowledgeDbContext> options,
    IOptions<DatabaseOptions> settings,
    IHostEnvironment environment) : BaseDbContext(accessor, options, settings, environment), IKnowledgeWorkflowSession
{
    void IKnowledgeWorkflowSession.RefreshReadState() => KnowledgeWorkflowSession.Refresh(this);

    ValueTask<IAsyncDisposable> IKnowledgeWorkflowSession.JoinImportAsync(DbTransaction transaction, CancellationToken ct)
        => KnowledgeWorkflowSession.EnlistAsync(this, transaction, ct);

    public const string Schema = "knowledge";
    public DbSet<KnowledgeCollectionRecord> Collections => Set<KnowledgeCollectionRecord>();
    public DbSet<KnowledgeCollectionMember> Members => Set<KnowledgeCollectionMember>();
    public DbSet<KnowledgeDocument> Documents => Set<KnowledgeDocument>();
    public DbSet<KnowledgeChunk> Chunks => Set<KnowledgeChunk>();
    public DbSet<KnowledgeConversation> Conversations => Set<KnowledgeConversation>();
    public DbSet<KnowledgeMessage> Messages => Set<KnowledgeMessage>();
    internal DbSet<KnowledgeSourceReview> SourceReviews => Set<KnowledgeSourceReview>();
    internal DbSet<KnowledgeIndexGeneration> IndexGenerations => Set<KnowledgeIndexGeneration>();
    internal DbSet<KnowledgeIndexHead> IndexHeads => Set<KnowledgeIndexHead>();
    internal DbSet<KnowledgeIndexPassage> IndexPassages => Set<KnowledgeIndexPassage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        var collections = modelBuilder.Entity<KnowledgeCollectionRecord>();
        collections.Property(c => c.Name).HasMaxLength(160);
        collections.Property(c => c.Description).HasMaxLength(2000);
        collections.Property(c => c.Visibility).HasMaxLength(16);
        collections.Property(c => c.Revision).IsConcurrencyToken();
        collections.HasIndex(c => new { c.TenantId, c.OwnerId });
        var members = modelBuilder.Entity<KnowledgeCollectionMember>();
        members.HasIndex(c => new { c.TenantId, c.CollectionId, c.UserId }).IsUnique();
        members.HasOne<KnowledgeCollectionRecord>().WithMany().HasForeignKey(c => new { c.TenantId, c.CollectionId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Cascade);
        var documents = modelBuilder.Entity<KnowledgeDocument>();
        documents.Property(d => d.Title).HasMaxLength(240);
        documents.Property(d => d.FileName).HasMaxLength(240);
        documents.Property(d => d.ContentType).HasMaxLength(120);
        documents.Property(d => d.ContentHash).HasMaxLength(64);
        documents.Property(d => d.Version).IsConcurrencyToken();
        documents.HasIndex(d => new { d.TenantId, d.CollectionId });
        documents.HasOne<KnowledgeCollectionRecord>().WithMany().HasForeignKey(d => new { d.TenantId, d.CollectionId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Cascade);
        var reviews = modelBuilder.Entity<KnowledgeSourceReview>().ToTable("SourceReviews");
        reviews.HasKey(r => new { r.TenantId, r.DocumentId, r.Version });
        reviews.Property(r => r.ContentHash).HasMaxLength(64);
        reviews.Property(r => r.Decision).HasMaxLength(16);
        reviews.HasOne<KnowledgeDocument>().WithMany().HasForeignKey(r => new { r.TenantId, r.DocumentId })
            .HasPrincipalKey(d => new { d.TenantId, d.Id }).OnDelete(DeleteBehavior.Cascade);
        var chunks = modelBuilder.Entity<KnowledgeChunk>();
        chunks.Property(c => c.Section).HasMaxLength(320);
        chunks.HasIndex(c => new { c.TenantId, c.DocumentId, c.DocumentVersion, c.Ordinal }).IsUnique();
        chunks.HasOne<KnowledgeDocument>().WithMany().HasForeignKey(c => new { c.TenantId, c.DocumentId })
            .HasPrincipalKey(d => new { d.TenantId, d.Id }).OnDelete(DeleteBehavior.Cascade);
        ConfigureIndex(modelBuilder);
        var conversations = modelBuilder.Entity<KnowledgeConversation>();
        conversations.Property(c => c.Title).HasMaxLength(160);
        conversations.HasIndex(c => new { c.TenantId, c.OwnerId });
        var messages = modelBuilder.Entity<KnowledgeMessage>();
        messages.Property(m => m.Task).HasMaxLength(20);
        messages.HasIndex(m => new { m.TenantId, m.ConversationId });
        messages.HasOne<KnowledgeConversation>().WithMany().HasForeignKey(m => new { m.TenantId, m.ConversationId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Cascade);
        base.OnModelCreating(modelBuilder);
    }

    private static void ConfigureIndex(ModelBuilder modelBuilder)
    {
        var generations = modelBuilder.Entity<KnowledgeIndexGeneration>().ToTable("IndexGenerations");
        generations.HasKey(row => new { row.TenantId, row.Id });
        generations.Property(row => row.Identity).HasMaxLength(120);
        generations.Property(row => row.ArtifactSha256).HasMaxLength(64);
        var heads = modelBuilder.Entity<KnowledgeIndexHead>().ToTable("IndexHeads");
        heads.HasKey(row => row.TenantId);
        heads.HasOne<KnowledgeIndexGeneration>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.GenerationId }).OnDelete(DeleteBehavior.Restrict);
        var passages = modelBuilder.Entity<KnowledgeIndexPassage>().ToTable("IndexPassages");
        passages.HasKey(row => new { row.TenantId, row.GenerationId, row.ChunkId });
        passages.HasOne<KnowledgeIndexGeneration>().WithMany()
            .HasForeignKey(row => new { row.TenantId, row.GenerationId }).OnDelete(DeleteBehavior.Cascade);
        passages.HasOne<KnowledgeChunk>().WithMany().HasForeignKey(row => new { row.TenantId, row.ChunkId })
            .HasPrincipalKey(chunk => new { chunk.TenantId, chunk.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}

