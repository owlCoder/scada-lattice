using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ScadaLattice.Application.Tags.Quality;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.AuditRepository;
using ScadaLattice.Infrastructure.CurrentTagValues;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Storage;

public sealed class CurrentTagValuesRegistrationTests
{
    [Fact]
    public async Task A_reading_recorded_in_one_scope_is_current_in_another()
    {
        await using var provider = Build(HostServices().AddInMemoryCurrentTagValues());
        var level = TagExamples.Level();
        await provider.GetRequiredService<ITagRegistry>().AddAsync(new[] { level });
        var reading = TagExamples.Reading(level, TagValue.Float(52.5));

        using (var scope = provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<TagReadingRecorder>().RecordAsync(reading);
        }

        using var other = provider.CreateScope();
        var current = await other.ServiceProvider.GetRequiredService<ICurrentTagValueStore>()
            .GetAsync(TagExamples.ProjectId, level.Id);
        Assert.Equal(reading, current!.Reading);
        Assert.IsType<AuditedCurrentTagValueStore>(provider.GetRequiredService<ICurrentTagValueStore>());
    }

    [Fact]
    public async Task Registering_twice_starts_one_stale_check()
    {
        await using var provider = Build(HostServices().AddInMemoryCurrentTagValues().AddInMemoryCurrentTagValues());

        Assert.IsType<StaleTagMonitor>(Assert.Single(provider.GetServices<IHostedService>()));
    }

    [Fact]
    public async Task A_history_registered_earlier_is_kept()
    {
        var history = new HistoryStub();
        await using var provider = Build(
            HostServices().AddSingleton<ITagReadingHistory>(history).AddInMemoryCurrentTagValues());

        Assert.Same(history, provider.GetRequiredService<ITagReadingHistory>());
    }

    [Fact]
    public async Task A_limit_of_thirty_days_written_by_mistake_stops_the_application()
    {
        await using var provider = Build(HostServices()
            .AddInMemoryCurrentTagValues()
            .Configure<StaleTagOptions>(options => options.FreshnessLimit = TimeSpan.Parse("30")));

        Assert.Throws<OptionsValidationException>(() => provider.GetServices<IHostedService>().ToList());
    }

    /// <summary>What the web host registers itself.</summary>
    private static IServiceCollection HostServices() =>
        new ServiceCollection()
            .AddOptions()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddInMemoryAuditRepository()
            .AddInMemoryTagRegistry();

    private static ServiceProvider Build(IServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    private sealed class HistoryStub : ITagReadingHistory
    {
        public Task AppendAsync(TagReading reading, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
