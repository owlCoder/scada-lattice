using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Datasets;

/// <summary>
/// Imports a CSV file as a dataset (SC-11): stores the file, reads and checks its rows, checks the column mapping,
/// registers a tag for each value column and saves the dataset.
/// </summary>
/// <remarks>
/// Like simulator registration (SC-02), everything is checked before the first lasting write, and the writes run in
/// one unit of work, all or nothing. The file is staged first and committed last, so a failed import leaves neither
/// a dataset, nor tags, nor a stored file behind.
/// </remarks>
public sealed class ImportDatasetHandler
{
    private readonly IDatasetFileStore _files;
    private readonly IDatasetRowReader _reader;
    private readonly IDatasetRepository _datasets;
    private readonly DatasetTagRegistrar _tags;
    private readonly IProjectLookup _projects;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public ImportDatasetHandler(
        IDatasetFileStore files,
        IDatasetRowReader reader,
        IDatasetRepository datasets,
        DatasetTagRegistrar tags,
        IProjectLookup projects,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _datasets = datasets ?? throw new ArgumentNullException(nameof(datasets));
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
        _projects = projects ?? throw new ArgumentNullException(nameof(projects));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<ImportDatasetResult> HandleAsync(
        ImportDatasetCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Content);
        ArgumentNullException.ThrowIfNull(command.Mappings);
        var fileName = FileNameWithoutPath(command.FileName);

        // 1. The reader needs the timestamp column before the file can be read.
        var timestampColumn = RequireTimestampColumn(command.Mappings);
        var now = _timeProvider.GetUtcNow();

        // 2. The project must exist.
        var configVersion = await _projects
            .GetConfigVersionAsync(command.ProjectId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new ProjectNotFoundException(command.ProjectId);

        // 3. Stage the file; from here on a failed import discards it.
        var datasetId = Guid.NewGuid();
        var staged = await _files.StageAsync(datasetId, command.Content, cancellationToken).ConfigureAwait(false);
        var committed = false;
        try
        {
            // 4. Read the staged copy, so the hash and the rows describe the same bytes.
            var read = Read(staged, timestampColumn);
            var mapping = RequireValidMapping(command.Mappings, read.Columns);
            if (read.Rows.Count == 0)
            {
                throw new DatasetEmptyException(read.Issues.ToList().AsReadOnly());
            }

            var dataset = new Dataset(
                datasetId,
                command.ProjectId,
                fileName,
                staged.Sha256,
                staged.SizeBytes,
                timestampColumn,
                read.Columns,
                command.Mappings,
                read.Rows.Count,
                read.Rows[0].Timestamp,
                read.Rows[^1].Timestamp,
                now);

            // 5. Only now write, all or nothing. The file goes last: it is the one write that cannot be rolled back.
            var newConfigVersion = configVersion;
            await _unitOfWork.ExecuteAsync(
                async token =>
                {
                    newConfigVersion = await _projects
                        .RecordConfigurationChangeAsync(command.ProjectId, configVersion, command.RequestedBy, now, token)
                        .ConfigureAwait(false);
                    await _tags.RegisterAsync(command.ProjectId, datasetId, mapping.Mapping!, token).ConfigureAwait(false);
                    await _datasets.AddAsync(dataset, token).ConfigureAwait(false);
                    await _files.CommitAsync(staged, token).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);
            committed = true;

            return new ImportDatasetResult(datasetId, newConfigVersion, Report(read, mapping, staged));
        }
        finally
        {
            if (!committed)
            {
                await _files.DiscardAsync(staged, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    // Browsers may send a full path; only the name is kept. Both separators are handled, whatever the server OS.
    private static string FileNameWithoutPath(string? fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        var name = fileName[(fileName.LastIndexOfAny(new[] { '/', '\\' }) + 1)..].Trim();
        if (name.Length == 0)
        {
            throw new ArgumentException("The file name is required.", nameof(fileName));
        }

        return name;
    }

    private static string RequireTimestampColumn(IReadOnlyList<ColumnMapping> mappings)
    {
        var timestampColumns = mappings
            .Where(mapping => mapping?.Role == ColumnRole.Timestamp && !string.IsNullOrEmpty(mapping.Column))
            .Select(mapping => mapping.Column)
            .ToList();

        if (timestampColumns.Count == 1)
        {
            return timestampColumns[0];
        }

        // Same code as the mapping check, so the user gets one kind of error for one kind of mistake.
        throw new DatasetMappingException(new[]
        {
            new MappingIssue(
                MappingIssueSeverity.Error,
                MappingIssueCodes.TimestampColumnRequired,
                null,
                "columns",
                "Exactly one column must have the timestamp role.")
        });
    }

    private DatasetReadResult Read(StagedDatasetFile staged, string timestampColumn)
    {
        // Disposed before the commit: Windows cannot move a file that is still open.
        using var stream = _files.OpenStaged(staged);
        return _reader.Read(stream, timestampColumn);
    }

    private static DatasetMappingResult RequireValidMapping(IReadOnlyList<ColumnMapping> mappings, IReadOnlyList<string> header)
    {
        var result = DatasetMapping.Create(mappings, header);
        if (!result.IsValid)
        {
            throw new DatasetMappingException(result.Errors.ToList().AsReadOnly());
        }

        return result;
    }

    private static ImportDatasetReport Report(
        DatasetReadResult read,
        DatasetMappingResult mapping,
        StagedDatasetFile staged) =>
        new(
            read.Rows.Count,
            read.Issues.Select(issue => issue.RowNumber).Distinct().Count(),
            read.Issues.ToList().AsReadOnly(),
            mapping.Warnings.ToList().AsReadOnly(),
            staged.Sha256);
}
