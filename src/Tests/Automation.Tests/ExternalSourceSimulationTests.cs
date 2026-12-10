using System.Text.Json;
using GhaylAI.Modules.Automation.ExternalSources;
using Shouldly;
using Xunit;

namespace Automation.Tests;

public sealed class ExternalSourceSimulationTests
{
    private static readonly ExternalSourceScope Orchard = new(ExternalSourceProvider.ErpFixture, "orchard", "forms");
    private static readonly ExternalSourceScope Coast = new(ExternalSourceProvider.ErpFixture, "coast", "forms");

    [Fact]
    public async Task Fixture_approval_and_documents_are_isolated_by_tenant_and_resource()
    {
        var ct = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        var simulation = new ExternalSourceSimulation(fixture, [new ErpFixtureAdapter()], [Orchard, Coast]);
        var otherResource = Orchard with { ResourceId = "unapproved" };
        (await simulation.SyncAsync("orchard", Coast, ct)).ShouldBe(ExternalSourceSyncStatus.Denied);
        (await simulation.SyncAsync("orchard", otherResource, ct)).ShouldBe(ExternalSourceSyncStatus.Denied);
        fixture.Calls.ShouldBeEmpty();

        fixture.Enqueue(Page(Orchard, "rev-1", "Orchard form", "o-1"));
        fixture.Enqueue(Page(Coast, "rev-1", "Coast form", "c-1"));
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.SyncAsync("coast", Coast, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldNotBeNull().Text.ShouldBe("Orchard form");
        (await simulation.ReadAsync("coast", Coast, "guide", ct)).ShouldNotBeNull().Text.ShouldBe("Coast form");
        (await simulation.ReadAsync("orchard", Coast, "guide", ct)).ShouldBeNull();

        fixture.Enqueue(Page(Coast, "rev-2", "Coast confidential", "c-2"), "o-1");
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.InvalidResponse);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldBeNull();
        (await simulation.ReadAsync("coast", Coast, "guide", ct)).ShouldNotBeNull().Text.ShouldBe("Coast form");
    }

    [Fact]
    public async Task Apply_current_revision_then_hide_on_missing_read_permission_or_removal()
    {
        var ct = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        var simulation = new ExternalSourceSimulation(fixture, [new ErpFixtureAdapter()], [Orchard]);
        fixture.Enqueue(Page(Orchard, "rev-1", "Initial text", "one"));
        fixture.Enqueue(Page(Orchard, "rev-2", "Revised text", "two"), "one");
        fixture.Enqueue(Page(Orchard, "rev-3", null, "three"), "two");
        fixture.Enqueue(Page(Orchard, "rev-4", "Read access restored", "four"), "three");
        fixture.Enqueue(Page(Orchard, "rev-4", null, "five", removed: true), "four");

        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        var updated = (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldNotBeNull();
        updated.Revision.ShouldBe("rev-2");
        updated.Text.ShouldBe("Revised text");
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldBeNull();
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldNotBeNull();
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData(401, ExternalSourceSyncStatus.AuthorizationExpired)]
    [InlineData(403, ExternalSourceSyncStatus.Denied)]
    [InlineData(410, ExternalSourceSyncStatus.CheckpointExpired)]
    [InlineData(429, ExternalSourceSyncStatus.Unavailable)]
    [InlineData(503, ExternalSourceSyncStatus.Unavailable)]
    public async Task A_failed_later_page_hides_content_and_preserves_the_committed_checkpoint(int httpStatus,
        ExternalSourceSyncStatus expected)
    {
        var ct = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        var simulation = new ExternalSourceSimulation(fixture, [new ErpFixtureAdapter()], [Orchard]);
        fixture.Enqueue(Page(Orchard, "rev-1", "Known text", "checkpoint-1"));
        fixture.Enqueue(Page(Orchard, "rev-2", "Uncommitted text", null, next: "next"), "checkpoint-1");
        fixture.Enqueue(new ExternalSourceFixtureResponse(Orchard, httpStatus, string.Empty,
            new Dictionary<string, string>()), "next");
        fixture.Enqueue(Page(Orchard, "rev-3", "Recovered text", "checkpoint-3"), "checkpoint-1");

        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(expected);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldBeNull();
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldNotBeNull().Text.ShouldBe("Recovered text");
    }

    [Fact]
    public async Task Connection_failure_and_repeated_cursor_fail_closed()
    {
        var ct = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        var simulation = new ExternalSourceSimulation(fixture, [new ErpFixtureAdapter()], [Orchard]);
        fixture.Enqueue(Page(Orchard, "rev-1", "Known text", "checkpoint-1"));
        fixture.Respond(request => throw new IOException("Synthetic disconnection."));
        fixture.Enqueue(Page(Orchard, "rev-2", "Uncommitted text", null, next: "next"), "checkpoint-1");
        fixture.Enqueue(Page(Orchard, "rev-2", "Uncommitted text", null, next: "next"), "next");

        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.Unavailable);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldBeNull();
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.InvalidResponse);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Malformed_payload_cannot_create_readable_documents()
    {
        var ct = TestContext.Current.CancellationToken;
        var fixture = new Fixture();
        var simulation = new ExternalSourceSimulation(fixture, [new ErpFixtureAdapter()], [Orchard]);
        fixture.Enqueue(new ExternalSourceFixtureResponse(Orchard, 200, """
            {"documents":[{"id":"guide","title":"Fixture","revision":"rev-1"}],"checkpoint":"one"}
            """, new Dictionary<string, string> { ["guide"] = "Unapproved text" }));
        (await simulation.SyncAsync("orchard", Orchard, ct)).ShouldBe(ExternalSourceSyncStatus.InvalidResponse);
        (await simulation.ReadAsync("orchard", Orchard, "guide", ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData(ExternalSourceProvider.SharePoint)]
    [InlineData(ExternalSourceProvider.GoogleDrive)]
    [InlineData(ExternalSourceProvider.Mail)]
    public async Task Provider_fixture_updates_and_withdraws_only_the_approved_tenant_document(ExternalSourceProvider provider)
    {
        var ct = TestContext.Current.CancellationToken;
        var scope = new ExternalSourceScope(provider, "orchard", "approved-fixture");
        IExternalSourceAdapter adapter = provider switch
        {
            ExternalSourceProvider.SharePoint => new GraphSharePointAdapter(),
            ExternalSourceProvider.GoogleDrive => new GoogleDriveSourceAdapter(),
            ExternalSourceProvider.Mail => new GraphMailAdapter(),
            _ => throw new ArgumentOutOfRangeException(nameof(provider)),
        };
        var fixture = new Fixture();
        var simulation = new ExternalSourceSimulation(fixture, [adapter], [scope]);
        fixture.Enqueue(VendorPage(scope, "first", "1", "Original fixture text", removed: false));
        fixture.Enqueue(VendorPage(scope, "second", "2", "Updated fixture text", removed: false), "first");
        fixture.Enqueue(new ExternalSourceFixtureResponse(scope, 401, string.Empty,
            new Dictionary<string, string>()), "second");
        fixture.Enqueue(VendorPage(scope, "third", "2", null, removed: true), "second");

        (await simulation.SyncAsync("orchard", scope, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.SyncAsync("orchard", scope, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        var current = (await simulation.ReadAsync("orchard", scope, "guide", ct)).ShouldNotBeNull();
        current.Revision.ShouldBe("2");
        current.Text.ShouldBe("Updated fixture text");
        (await simulation.ReadAsync("coast", scope, "guide", ct)).ShouldBeNull();
        (await simulation.SyncAsync("orchard", scope, ct)).ShouldBe(ExternalSourceSyncStatus.AuthorizationExpired);
        (await simulation.ReadAsync("orchard", scope, "guide", ct)).ShouldBeNull();
        (await simulation.SyncAsync("orchard", scope, ct)).ShouldBe(ExternalSourceSyncStatus.Synchronized);
        (await simulation.ReadAsync("orchard", scope, "guide", ct)).ShouldBeNull();
    }

    private static ExternalSourceFixtureResponse VendorPage(ExternalSourceScope scope, string checkpoint,
        string revision, string? text, bool removed)
    {
        string json = scope.Provider switch
        {
            ExternalSourceProvider.SharePoint => JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["@odata.deltaLink"] = checkpoint,
                ["value"] = new object[] { removed ? new { id = "guide", deleted = new { } } :
                    (object)new { id = "guide", name = "Fixture", eTag = revision, file = new { } } },
            }),
            ExternalSourceProvider.GoogleDrive => JsonSerializer.Serialize(new
            {
                kind = "drive#changeList",
                newStartPageToken = checkpoint,
                changes = new object[] { removed ? new { changeType = "file", fileId = "guide", removed = true } :
                    (object)new { changeType = "file", fileId = "guide", file = new { id = "guide", name = "Fixture", version = revision } } },
            }),
            ExternalSourceProvider.Mail => JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["@odata.deltaLink"] = checkpoint,
                ["value"] = new object[] { removed ? new Dictionary<string, object>
                    { ["id"] = "guide", ["@removed"] = new { reason = "deleted" } } :
                    (object)new { id = "guide", subject = "Fixture", changeKey = revision } },
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(scope)),
        };
        return new ExternalSourceFixtureResponse(scope, 200, json,
            text is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["guide"] = text });
    }

    private static ExternalSourceFixtureResponse Page(ExternalSourceScope scope, string revision, string? text,
        string? checkpoint, string? next = null, bool removed = false) => new(scope, 200,
        JsonSerializer.Serialize(new
        {
            documents = new[] { new { id = "guide", title = "Fixture document", revision, removed } },
            nextCursor = next,
            checkpoint,
        }), text is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["guide"] = text });

    private sealed class Fixture : IExternalSourceFixtureTransport
    {
        private readonly Queue<Func<ExternalSourceRequest, ExternalSourceFixtureResponse>> responses = new();
        public List<ExternalSourceRequest> Calls { get; } = [];

        public void Enqueue(ExternalSourceFixtureResponse response, string? expectedCursor = null) => Respond(request =>
        {
            request.Cursor.ShouldBe(expectedCursor);
            return response;
        });

        public void Respond(Func<ExternalSourceRequest, ExternalSourceFixtureResponse> factory) => responses.Enqueue(factory);

        public ValueTask<ExternalSourceFixtureResponse> ReadAsync(ExternalSourceRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls.Add(request);
            return ValueTask.FromResult(responses.Dequeue()(request));
        }
    }
}
