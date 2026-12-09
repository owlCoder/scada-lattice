using System.Security.Cryptography;
using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.Infrastructure.Datasets;

/// <summary>
/// Keeps dataset files in a local folder (SC-11). Staged files live in <c>staging/</c> and committed files in
/// <c>datasets/</c>, each named <c>&lt;datasetId&gt;.csv</c>. A committed file is read-only and is never
/// overwritten.
/// </summary>
public sealed class LocalDatasetFileStore : IDatasetFileStore
{
    private const int BufferSize = 81920;

    private readonly string _stagingDirectory;
    private readonly string _datasetsDirectory;

    public LocalDatasetFileStore(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);

        _stagingDirectory = Directory.CreateDirectory(Path.Combine(rootDirectory, "staging")).FullName;
        _datasetsDirectory = Directory.CreateDirectory(Path.Combine(rootDirectory, "datasets")).FullName;
    }

    public async Task<StagedDatasetFile> StageAsync(
        Guid datasetId,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        RequireId(datasetId);
        ArgumentNullException.ThrowIfNull(content);

        var path = StagingPath(datasetId);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferSize];
        long size = 0;

        // CreateNew fails before writing anything when the file exists, so that file is never ours to delete.
        await using var target = new FileStream(
            path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        try
        {
            int read;
            while ((read = await content.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                hash.AppendData(buffer, 0, read);
                size += read;
            }

            // Flush here, so a failed write to disk is caught below and not when the stream is closed.
            await target.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A failed stage leaves no partial file behind.
            try
            {
                await target.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                File.Delete(path);
            }

            throw;
        }

        return new StagedDatasetFile(datasetId, ToHex(hash.GetHashAndReset()), size);
    }

    public Stream OpenStaged(StagedDatasetFile staged)
    {
        ArgumentNullException.ThrowIfNull(staged);
        return OpenForReading(StagingPath(staged.DatasetId));
    }

    public Task CommitAsync(StagedDatasetFile staged, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(staged);
        cancellationToken.ThrowIfCancellationRequested();

        var storedPath = StoredPath(staged.DatasetId);
        if (File.Exists(storedPath))
        {
            throw new DuplicateDatasetException(staged.DatasetId);
        }

        File.Move(StagingPath(staged.DatasetId), storedPath, overwrite: false);
        File.SetAttributes(storedPath, File.GetAttributes(storedPath) | FileAttributes.ReadOnly);
        return Task.CompletedTask;
    }

    public Task DiscardAsync(StagedDatasetFile staged, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(staged);
        cancellationToken.ThrowIfCancellationRequested();

        // File.Delete does nothing when the file does not exist.
        File.Delete(StagingPath(staged.DatasetId));
        return Task.CompletedTask;
    }

    public Stream OpenRead(Guid datasetId)
    {
        RequireId(datasetId);
        return OpenForReading(StoredPath(datasetId));
    }

    public string ComputeSha256(Guid datasetId)
    {
        using var stream = OpenRead(datasetId);
        return ToHex(SHA256.HashData(stream));
    }

    private static Stream OpenForReading(string path) =>
        new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    private static string ToHex(byte[] hash) => Convert.ToHexString(hash).ToLowerInvariant();

    private static void RequireId(Guid datasetId)
    {
        if (datasetId == Guid.Empty)
        {
            throw new ArgumentException("A dataset id is required.", nameof(datasetId));
        }
    }

    private string StagingPath(Guid datasetId) => Path.Combine(_stagingDirectory, FileName(datasetId));

    private string StoredPath(Guid datasetId) => Path.Combine(_datasetsDirectory, FileName(datasetId));

    private static string FileName(Guid datasetId) => $"{datasetId:D}.csv";
}
