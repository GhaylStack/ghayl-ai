using GhaylAI.Framework.Storage.Local;
using Microsoft.AspNetCore.Hosting;
using NSubstitute;

namespace Framework.Tests.Storage;

public sealed class LocalPendingUploadTests : IDisposable
{
    private const string Key = "private/pending-public/synthetic.txt";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("ghayl-pending-file-");

    [Fact]
    public async Task Pending_content_is_written_only_after_the_last_access_check()
    {
        var ct = TestContext.Current.CancellationToken;
        using var body = new MemoryStream(new byte[] { 1, 2, 3 });
        var storage = CreateStorage();

        bool result = await storage.StorePendingUploadAsync(Key, body, 3, async token =>
        {
            (await storage.ExistsAsync(Key, token)).ShouldBeFalse();
        }, ct);

        result.ShouldBeTrue();
        (await storage.GetSizeAsync(Key, ct)).ShouldBe(3L);
        Directory.EnumerateFiles(_root.FullName, "*", SearchOption.AllDirectories).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Incorrect_byte_length_leaves_no_object_or_temporary_file(int actualBytes)
    {
        var ct = TestContext.Current.CancellationToken;
        using var body = new MemoryStream(new byte[actualBytes]);
        var storage = CreateStorage();

        bool result = await storage.StorePendingUploadAsync(Key, body, 3,
            _ => throw new InvalidOperationException("Incorrect bytes must not reach commit"), ct);
        result.ShouldBeFalse();
        Directory.EnumerateFiles(_root.FullName, "*", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public async Task Cancellation_at_commit_removes_temporary_bytes()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var body = new MemoryStream(new byte[3]);
        var storage = CreateStorage();

        await Should.ThrowAsync<OperationCanceledException>(() => storage.StorePendingUploadAsync(Key, body, 3,
            _ => { cancellation.Cancel(); return Task.CompletedTask; }, cancellation.Token));
        Directory.EnumerateFiles(_root.FullName, "*", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    private LocalStorageService CreateStorage()
    {
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.WebRootPath.Returns(_root.FullName);
        return new LocalStorageService(environment);
    }

    public void Dispose() => _root.Delete(recursive: true);
}
