using ScadaLattice.Domain.Tags;

namespace ScadaLattice.TagTests.Registry;

/// <summary>
/// Two registries over the same storage, so a test can check that what one writes the other reads.
/// </summary>
public sealed record TagRegistrySet(ITagRegistry Primary, ITagRegistry Secondary);

/// <summary>
/// Base for running <see cref="TagRegistryContractTests"/> against any <see cref="ITagRegistry"/> implementation.
/// </summary>
public abstract class TagRegistryContract : IAsyncLifetime
{
    private TagRegistrySet _set = null!;

    protected ITagRegistry Registry => _set.Primary;

    protected ITagRegistry SecondRegistry => _set.Secondary;

    public async Task InitializeAsync() => _set = await CreateAsync();

    public Task DisposeAsync() => DisposeCreatedAsync();

    protected abstract Task<TagRegistrySet> CreateAsync();

    protected virtual Task DisposeCreatedAsync() => Task.CompletedTask;
}
