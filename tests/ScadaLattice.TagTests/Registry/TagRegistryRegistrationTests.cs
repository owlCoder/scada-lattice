using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Registry;

public class TagRegistryRegistrationTests
{
    [Fact]
    public void In_memory_registration_exposes_one_registry_through_both_ports()
    {
        using var provider = new ServiceCollection().AddInMemoryTagRegistry().BuildServiceProvider();

        var registry = provider.GetRequiredService<ITagRegistry>();

        Assert.IsType<InMemoryTagRegistry>(registry);
        Assert.Same(registry, provider.GetRequiredService<ITagLookup>());
    }

    [Fact]
    public void The_tags_section_needs_a_registry_registered_before_it()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddTagsConfigSection());

        Assert.Contains("AddInMemoryTagRegistry", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Registering_the_tags_section_twice_has_no_effect()
    {
        using var provider = new ServiceCollection()
            .AddInMemoryTagRegistry()
            .AddTagsConfigSection()
            .AddTagsConfigSection()
            .BuildServiceProvider();
        using var scope = provider.CreateScope();

        var section = Assert.Single(scope.ServiceProvider.GetServices<IProjectConfigSection>());
        Assert.IsType<TagsConfigSection>(section);
        _ = new ProjectTransferService(scope.ServiceProvider.GetServices<IProjectConfigSection>(), TimeProvider.System);
    }

    [Fact]
    public async Task The_project_unit_of_work_rolls_back_tags_when_both_are_registered()
    {
        using var provider = new ServiceCollection()
            .AddInMemoryProjectRepository()
            .AddInMemoryTagRegistry()
            .BuildServiceProvider();
        var unitOfWork = provider.GetRequiredService<IUnitOfWork>();
        var registry = provider.GetRequiredService<ITagRegistry>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteAsync(async token =>
        {
            await registry.AddAsync(TagExamples.Tank(), token);
            throw new InvalidOperationException("Copy failed.");
        }));

        Assert.Empty(await registry.ListAsync(TagExamples.ProjectId));
    }
}
