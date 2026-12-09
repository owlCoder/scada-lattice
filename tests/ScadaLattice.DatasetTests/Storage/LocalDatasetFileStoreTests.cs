using System.Security.Cryptography;
using System.Text;
using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Infrastructure.Datasets;

namespace ScadaLattice.DatasetTests.Storage;

public sealed class LocalDatasetFileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "scada-lattice-datasets-" + Guid.NewGuid().ToString("N"));
    private readonly LocalDatasetFileStore _store;

    public LocalDatasetFileStoreTests()
    {
        _store = new LocalDatasetFileStore(_root);
    }

    [Fact]
    public async Task StageAsync_ReturnsTheHashAndSizeOfTheContent()
    {
        var bytes = File.ReadAllBytes(TestFile("valid.csv"));

        var staged = await StageAsync(Guid.NewGuid(), bytes);

        Assert.Equal(Sha256(bytes), staged.Sha256);
        Assert.Equal(bytes.Length, staged.SizeBytes);
    }

    [Fact]
    public async Task OpenStaged_ReadsTheStagedContent()
    {
        var bytes = File.ReadAllBytes(TestFile("valid.csv"));
        var staged = await StageAsync(Guid.NewGuid(), bytes);

        using var stream = _store.OpenStaged(staged);

        Assert.False(stream.CanWrite);
        Assert.Equal(bytes, ReadAll(stream));
    }

    [Fact]
    public async Task CommitAsync_MovesTheFileToStorage_AndMakesItReadOnly()
    {
        var datasetId = Guid.NewGuid();
        var bytes = File.ReadAllBytes(TestFile("valid.csv"));
        var staged = await StageAsync(datasetId, bytes);

        await _store.CommitAsync(staged);

        Assert.False(File.Exists(StagingPath(datasetId)));
        Assert.True(File.GetAttributes(StoredPath(datasetId)).HasFlag(FileAttributes.ReadOnly));
        using var stream = _store.OpenRead(datasetId);
        Assert.False(stream.CanWrite);
        Assert.Equal(bytes, ReadAll(stream));
    }

    [Fact]
    public async Task ComputeSha256_AfterCommit_MatchesTheStagedHash()
    {
        var datasetId = Guid.NewGuid();
        var staged = await StageAsync(datasetId, File.ReadAllBytes(TestFile("valid.csv")));
        await _store.CommitAsync(staged);

        Assert.Equal(staged.Sha256, _store.ComputeSha256(datasetId));
    }

    [Fact]
    public async Task CommitAsync_WhenTheDatasetIsAlreadyStored_FailsAndKeepsTheStoredFile()
    {
        var datasetId = Guid.NewGuid();
        var first = await StageAsync(datasetId, File.ReadAllBytes(TestFile("valid.csv")));
        await _store.CommitAsync(first);
        var second = await StageAsync(datasetId, Encoding.UTF8.GetBytes("timestamp,level\n2026-01-01T10:00:00Z,1.0"));

        var error = await Assert.ThrowsAsync<DuplicateDatasetException>(() => _store.CommitAsync(second));

        Assert.Equal(datasetId, error.DatasetId);
        Assert.Equal(first.Sha256, _store.ComputeSha256(datasetId));
    }

    [Fact]
    public async Task DiscardAsync_DeletesTheStagedFile_AndCanBeCalledAgain()
    {
        var datasetId = Guid.NewGuid();
        var staged = await StageAsync(datasetId, File.ReadAllBytes(TestFile("valid.csv")));

        await _store.DiscardAsync(staged);
        await _store.DiscardAsync(staged);

        Assert.False(File.Exists(StagingPath(datasetId)));
        Assert.False(File.Exists(StoredPath(datasetId)));
    }

    [Fact]
    public async Task StageAsync_WithoutDatasetId_IsRejected()
    {
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("timestamp\n"));

        await Assert.ThrowsAsync<ArgumentException>(() => _store.StageAsync(Guid.Empty, content));
    }

    [Fact]
    public async Task StageAsync_WhenTheContentFailsMidway_LeavesNoPartialFile()
    {
        var datasetId = Guid.NewGuid();
        using var content = new FailingAfterFirstReadStream(File.ReadAllBytes(TestFile("valid.csv")));

        await Assert.ThrowsAsync<IOException>(() => _store.StageAsync(datasetId, content));

        Assert.False(File.Exists(StagingPath(datasetId)));
    }

    public void Dispose()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }

        // Stored files are read-only; Windows refuses to delete them until the attribute is cleared.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private async Task<StagedDatasetFile> StageAsync(Guid datasetId, byte[] bytes)
    {
        using var content = new MemoryStream(bytes);
        return await _store.StageAsync(datasetId, content);
    }

    private string StagingPath(Guid datasetId) => Path.Combine(_root, "staging", $"{datasetId:D}.csv");

    private string StoredPath(Guid datasetId) => Path.Combine(_root, "datasets", $"{datasetId:D}.csv");

    private static byte[] ReadAll(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string TestFile(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "TestData", fileName);

    /// <summary>Returns the first chunk of its content, then fails, like an upload that breaks off.</summary>
    private sealed class FailingAfterFirstReadStream(byte[] content) : MemoryStream(content)
    {
        private bool _readOnce;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_readOnce)
            {
                throw new IOException("The upload broke off.");
            }

            _readOnce = true;
            return base.ReadAsync(buffer[..Math.Min(buffer.Length, 16)], cancellationToken);
        }
    }
}
