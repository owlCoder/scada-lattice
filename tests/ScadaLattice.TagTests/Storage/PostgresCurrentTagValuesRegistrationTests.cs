using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ScadaLattice.Application.Tags.Quality;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.AuditRepository;
using ScadaLattice.Infrastructure.CurrentTagValues;

namespace ScadaLattice.TagTests.Storage;

public sealed class PostgresCurrentTagValuesRegistrationTests
{
    private const string Connection = "Host=localhost;Database=unused;Username=unused";

    [Fact]
    public async Task The_registration_provides_the_store_the_recorder_and_the_stale_check()
    {
        // No connection is opened: only the composition is checked.
        await using var provider = new ServiceCollection()
            .AddOptions()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddInMemoryAuditRepository()
            .AddSingleton<ITagReadingHistory, HistoryStub>()
            .AddPostgresCurrentTagValues(Connection)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = provider.CreateAsyncScope();

        Assert.IsType<AuditedCurrentTagValueStore>(provider.GetRequiredService<ICurrentTagValueStore>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<TagReadingRecorder>());
        Assert.IsType<StaleTagMonitor>(Assert.Single(provider.GetServices<IHostedService>()));
    }

    [Fact]
    public void The_registration_needs_the_history_first()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddPostgresCurrentTagValues(Connection));

        Assert.Contains("SC-07", exception.Message, StringComparison.Ordinal);
    }

    private sealed class HistoryStub : ITagReadingHistory
    {
        public Task AppendAsync(TagReading reading, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
