using System.Text.Json;
using GhaylAI.Modules.Automation.ExternalSources;
using Shouldly;
using Xunit;

namespace Automation.Tests;

public sealed class GoogleDriveSourceAdapterTests
{
    private readonly GoogleDriveSourceAdapter _adapter = new();

    [Fact]
    public void Parses_v3_intermediate_page_with_exact_version_and_ordered_tombstones()
    {
        var page = _adapter.ParsePage("""
            {
              "kind": "drive#changeList",
              "nextPageToken": "opaque-next+/==",
              "changes": [
                {
                  "kind": "drive#change",
                  "changeType": "file",
                  "fileId": "file-a",
                  "removed": false,
                  "file": { "id": "file-a", "version": "9007199254740993", "name": "سياسة.txt", "trashed": false }
                },
                { "changeType": "file", "fileId": "file-b", "removed": true },
                {
                  "changeType": "file",
                  "fileId": "file-c",
                  "removed": true,
                  "file": { "id": "file-c", "name": "Previous name", "version": "28" }
                },
                { "changeType": "file", "fileId": "file-d", "file": { "trashed": true } }
              ]
            }
            """);

        _adapter.Provider.ShouldBe(ExternalSourceProvider.GoogleDrive);
        page.NextCursor.ShouldBe("opaque-next+/==");
        page.Checkpoint.ShouldBeNull();
        page.Changes.ShouldBe(
        [
            new("file-a", "سياسة.txt", "9007199254740993", false),
            new("file-b", null, null, true),
            new("file-c", null, null, true),
            new("file-d", null, null, true),
        ]);
    }

    [Theory]
    [InlineData("""{"kind":"drive#changeList","newStartPageToken":"stable","changes":[]}""")]
    [InlineData("""{"kind":"drive#changeList","newStartPageToken":"stable"}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[]}""")]
    public void Parses_terminal_empty_page_and_keeps_checkpoint_distinct(string json)
    {
        var page = _adapter.ParsePage(json);

        page.Changes.ShouldBeEmpty();
        page.NextCursor.ShouldBeNull();
        page.Checkpoint.ShouldBe("stable");
    }

    [Theory]
    [InlineData("""{"nextPageToken":"a","newStartPageToken":"b","changes":[]}""")]
    [InlineData("""{"changes":[]}""")]
    [InlineData("""{"nextPageToken":" ","changes":[]}""")]
    [InlineData("""{"nextPageToken":"a","nextPageToken":"b","changes":[]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":{}}""")]
    [InlineData("""{"newStartPageToken":"stable","error":{"code":403}}""")]
    [InlineData("""{"kind":"drive#fileList","newStartPageToken":"stable","changes":[]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[{"changeType":"drive","driveId":"drive-a","removed":true}]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[{"fileId":"file-a","removed":true}]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[{"changeType":"file","removed":true}]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[{"changeType":"file","fileId":"file-a","removed":"true"}]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[{"changeType":"file","fileId":"file-a"}]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[{"changeType":"file","fileId":"a","file":{"id":"b","trashed":true}}]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[{"changeType":"file","fileId":"a","file":{"name":"file"}}]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[{"changeType":"file","fileId":"a","file":{"name":"file","version":1}}]}""")]
    [InlineData("""{"newStartPageToken":"stable","changes":[{"changeType":"file","fileId":"a","file":{"name":"file","version":"9223372036854775808"}}]}""")]
    public void Rejects_ambiguous_unsupported_or_malformed_pages(string json) =>
        Should.Throw<JsonException>(() => _adapter.ParsePage(json));

    [Fact]
    public void Rejects_page_over_the_parser_budget() =>
        Should.Throw<JsonException>(() => _adapter.ParsePage(new string(' ', 1_048_577)));
}
