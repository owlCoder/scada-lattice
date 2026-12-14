using System.Security.Cryptography;
using ScadaLattice.DatasetTests.Mapping;
using ScadaLattice.DatasetTests.Support;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.DatasetTests.Acceptance;

/// <summary>
/// SC-11 end to end: a real import, then a real replay of the stored file into a sink. These are the acceptance
/// checks of the module; the parts are tested on their own elsewhere.
/// </summary>
public sealed class DatasetAcceptanceTests : IDisposable
{
    private readonly DatasetReplayWorkbench _bench = new();

    public void Dispose() => _bench.Dispose();

    // AT-SC-09: a row with a bad timestamp never becomes a tag value. Row 3 of the file is reported by the import
    // and skipped by the replay, so the tag goes straight from the value of row 2 to the value of row 4.
    [Fact]
    public async Task AT_SC_09_ARowWithABadTimestamp_NeverOverwritesTheTagValue()
    {
        var datasetId = await _bench.ImportAsync("invalid-timestamp.csv");
        var level = await TagAsync(datasetId, "tank.level");

        // The freshness limit is longer than any gap in the file, so only the rows themselves are published.
        var replay = await _bench.OpenAsync(datasetId, staleAfter: TimeSpan.FromSeconds(10));
        replay.Start();
        _bench.Clock.AdvanceSeconds(2);
        replay.Tick();

        Assert.Equal(ReplayState.Finished, replay.State);
        Assert.DoesNotContain(_bench.Sink.Readings, reading => reading.Sequence == 3);

        var levelReadings = _bench.Sink.Readings.Where(reading => reading.TagId == level.Id).ToList();
        Assert.Equal(new[] { 2L, 4L }, levelReadings.Select(reading => reading.Sequence));
        Assert.Equal(new[] { 50.0, 51.0 }, levelReadings.Select(reading => reading.Value!.AsFloat()));
        Assert.All(levelReadings, reading => Assert.Equal(TagQuality.Good, reading.Quality));
    }

    // The source file is the record of the dataset: importing it and playing it back leave it byte for byte the same.
    [Fact]
    public async Task TheStoredFile_HasTheSameHashBeforeAndAfterAReplay()
    {
        var original = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(TestFile("valid.csv")))).ToLowerInvariant();
        var datasetId = await _bench.ImportAsync("valid.csv");
        var beforeReplay = _bench.StoredSha256(datasetId);

        var replay = await _bench.OpenAsync(datasetId);
        replay.Start();
        _bench.Clock.AdvanceSeconds(3);
        replay.Tick();
        Assert.Equal(ReplayState.Finished, replay.State);

        Assert.Equal(original, beforeReplay);
        Assert.Equal(beforeReplay, _bench.StoredSha256(datasetId));
    }

    // The definition of done for SC-11: one test goes the whole way, from a CSV file to tag readings in the sink,
    // on a real segment of the HAI data set.
    [Fact]
    public async Task HaiSegment_GoesFromTheCsvFileToTagReadingsInTheSink()
    {
        var datasetId = await _bench.ImportAsync("hai-segment.csv", new[]
        {
            Columns.Timestamp("time"),
            Columns.Float("P1_FT01", "p1.flow"),
            Columns.Float("P1_LIT01", "p1.level"),
            Columns.Float("P1_PIT01", "p1.pressure"),
            Columns.Float("P1_TIT01", "p1.temperature"),
            Columns.Label("attack")
        });
        var tags = await _bench.Tags.ListAsync(_bench.ProjectId, datasetId);

        // 299 seconds of data at 60 times real time take a little under five real seconds.
        var replay = await _bench.OpenAsync(datasetId, speed: ReplaySpeed.SixtyTimes);
        replay.Start();
        _bench.Clock.AdvanceSeconds(5);
        var published = replay.Tick();

        Assert.Equal(ReplayState.Finished, replay.State);
        Assert.Equal(300, published);

        // Four value columns become four tags; the attack label never becomes one.
        var readings = _bench.Sink.Readings;
        Assert.Equal(4, tags.Count);
        Assert.Equal(300 * 4, readings.Count);
        Assert.All(readings, reading => Assert.Contains(tags, tag => tag.Id == reading.TagId));
        Assert.All(readings, reading => Assert.Equal(TagQuality.Good, reading.Quality));

        // Every row of the file comes out once per tag, in the order of the file and on the time of the file.
        Assert.Equal(Enumerable.Range(2, 300).Select(row => (long)row), readings.Select(reading => reading.Sequence).Distinct());
        Assert.Equal(TimeSpan.Zero, readings[0].SimulatedAt);
        Assert.Equal(TimeSpan.FromSeconds(299), readings[^1].SimulatedAt);
    }

    private async Task<TagDefinition> TagAsync(Guid datasetId, string key) =>
        (await _bench.Tags.FindAsync(_bench.ProjectId, datasetId, key))!;

    private static string TestFile(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "TestData", fileName);
}
