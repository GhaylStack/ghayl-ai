using System.Text.Json;
using GhaylAI.Modules.Automation.ExternalSources;
using Shouldly;
using Xunit;

namespace Automation.Tests;

public sealed class GraphDeltaTests
{
    [Fact]
    public void Library_preserves_order_and_opaque_paging_while_skipping_containers_and_remote_references()
    {
        var adapter = new GraphSharePointAdapter();
        adapter.Provider.ShouldBe(ExternalSourceProvider.SharePoint);
        var page = adapter.ParsePage("""
            {"value":[
              {"id":"root","folder":{}},
              {"id":"bundle","package":{}},
              {"id":"other","remoteItem":{}},
              {"id":"a","file":{},"name":"دليل.pdf","eTag":"v2"},
              {"id":"a","deleted":{}}
            ],"@odata.nextLink":"opaque%2Bnext=="}
            """);

        page.NextCursor.ShouldBe("opaque%2Bnext==");
        page.Checkpoint.ShouldBeNull();
        page.Changes.Count.ShouldBe(2);
        page.Changes[0].ShouldBe(new ExternalSourceChange("a", "دليل.pdf", "v2", false));
        page.Changes[1].ShouldBe(new ExternalSourceChange("a", null, null, true));

        var last = adapter.ParsePage("""{"value":[],"@odata.deltaLink":"end"}""");
        last.NextCursor.ShouldBeNull();
        last.Checkpoint.ShouldBe("end");
        last.Changes.ShouldBeEmpty();
    }

    [Fact]
    public void Mail_folder_projects_subject_and_change_key_and_preserves_removal_after_move()
    {
        var adapter = new GraphMailAdapter();
        adapter.Provider.ShouldBe(ExternalSourceProvider.Mail);
        var page = adapter.ParsePage("""
            {"value":[
              {"id":"a","subject":"Minutes","changeKey":"k2","body":{"content":"ignored"}},
              {"id":"b","subject":"","changeKey":"k1"},
              {"id":"c","@removed":{"reason":"deleted"}}
            ],"@odata.deltaLink":"mail-checkpoint"}
            """);

        page.NextCursor.ShouldBeNull();
        page.Checkpoint.ShouldBe("mail-checkpoint");
        page.Changes.Count.ShouldBe(3);
        page.Changes[0].ShouldBe(new ExternalSourceChange("a", "Minutes", "k2", false));
        page.Changes[1].ShouldBe(new ExternalSourceChange("b", "b", "k1", false));
        page.Changes[2].ShouldBe(new ExternalSourceChange("c", null, null, true));
    }

    [Theory]
    [InlineData("""{"value":[],"@odata.nextLink":"\uD800"}""")]
    [InlineData("""{"value":[]}""")]
    [InlineData("""{"value":[],"@odata.deltaLink":"a","@odata.nextLink":"b"}""")]
    [InlineData("""{"value":[],"@odata.deltaLink":"a","@odata.deltaLink":"b"}""")]
    [InlineData("""{"value":[],"@odata.nextLink":" "}""")]
    [InlineData("""{"value":[null],"@odata.nextLink":"a"}""")]
    [InlineData("""{"value":[{"id":"ok","deleted":{}},{"id":"bad","file":{},"name":"x"}],"@odata.deltaLink":"a"}""")]
    [InlineData("""{"value":[{"id":"bad","deleted":true}],"@odata.deltaLink":"a"}""")]
    public void Invalid_library_pages_cannot_return_a_partial_checkpoint(string json)
    {
        Should.Throw<JsonException>(() => new GraphSharePointAdapter().ParsePage(json));
    }

    [Theory]
    [InlineData("""{"value":[{"id":"a","subject":"Missing version"}],"@odata.deltaLink":"a"}""")]
    [InlineData("""{"value":[{"id":"a","@removed":{}}],"@odata.deltaLink":"a"}""")]
    public void Mail_requires_a_version_or_explicit_removal(string json)
    {
        Should.Throw<JsonException>(() => new GraphMailAdapter().ParsePage(json));
    }
}
