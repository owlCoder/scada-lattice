using System.Text.Json;
using System.Text.Json.Nodes;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

/// <summary>
/// Neutral sections used to test transfer rules without depending on other modules: items, and links that point to items.
/// </summary>
internal sealed class TestSectionStore : IInMemoryTransactionParticipant
{
    public List<TestItem> Items { get; } = new();

    public List<TestLink> Links { get; } = new();

    public List<string> ImportOrder { get; } = new();

    public object Capture() => (Items.ToList(), Links.ToList());

    public void Restore(object snapshot)
    {
        var (items, links) = ((List<TestItem>, List<TestLink>))snapshot;
        Items.Clear();
        Items.AddRange(items);
        Links.Clear();
        Links.AddRange(links);
    }
}

internal sealed record TestItem(Guid ProjectId, Guid Id, string Label);

internal sealed record TestLink(Guid ProjectId, Guid Id, Guid ItemId);

internal sealed class ItemsSection : IProjectConfigSection
{
    private readonly TestSectionStore _store;

    public ItemsSection(TestSectionStore store, string version = "1.0")
    {
        _store = store;
        Version = version;
    }

    public string Name => "items";

    public string Version { get; }

    public bool FailOnImport { get; set; }

    public Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var items = new JsonArray();
        foreach (var item in _store.Items.Where(item => item.ProjectId == projectId))
        {
            items.Add(new JsonObject { ["id"] = item.Id.ToString(), ["label"] = item.Label });
        }

        return Task.FromResult(JsonSerializer.SerializeToElement(new JsonObject { ["items"] = items }));
    }

    public SectionManifest Describe(JsonElement data)
    {
        var declared = new List<ConfigReference>();
        var issues = new List<SectionIssue>();
        var index = 0;
        foreach (var item in data.GetProperty("items").EnumerateArray())
        {
            var path = $"$.items[{index++}]";
            if (!item.TryGetProperty("id", out var id) || !id.TryGetGuid(out _))
            {
                issues.Add(new SectionIssue($"{path}.id", "An item identifier is required."));
                continue;
            }

            if (!item.TryGetProperty("label", out var label) || string.IsNullOrWhiteSpace(label.GetString()))
            {
                issues.Add(new SectionIssue($"{path}.label", "A label is required."));
            }

            declared.Add(new ConfigReference("item", id.GetString()!));
        }

        return new SectionManifest(declared, Array.Empty<ConfigReference>(), Array.Empty<Guid>(), issues);
    }

    public Task ImportAsync(Guid destinationProjectId, JsonElement data, IIdMap idMap, CancellationToken cancellationToken = default)
    {
        _store.ImportOrder.Add(Name);
        foreach (var item in data.GetProperty("items").EnumerateArray())
        {
            _store.Items.Add(new TestItem(
                destinationProjectId,
                idMap.Map("item", item.GetProperty("id").GetGuid()),
                item.GetProperty("label").GetString()!));
        }

        if (FailOnImport)
        {
            throw new InvalidOperationException("Items section failed.");
        }

        return Task.CompletedTask;
    }
}

internal sealed class LinksSection : IProjectConfigSection
{
    private readonly TestSectionStore _store;

    public LinksSection(TestSectionStore store)
    {
        _store = store;
    }

    public string Name => "links";

    public string Version => "1.0";

    public bool FailOnImport { get; set; }

    public Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var links = new JsonArray();
        foreach (var link in _store.Links.Where(link => link.ProjectId == projectId))
        {
            links.Add(new JsonObject
            {
                ["id"] = link.Id.ToString(),
                ["itemId"] = link.ItemId.ToString(),
                ["projectId"] = link.ProjectId.ToString()
            });
        }

        return Task.FromResult(JsonSerializer.SerializeToElement(new JsonObject { ["links"] = links }));
    }

    public SectionManifest Describe(JsonElement data)
    {
        var declared = new List<ConfigReference>();
        var references = new List<ConfigReference>();
        var projects = new List<Guid>();
        foreach (var link in data.GetProperty("links").EnumerateArray())
        {
            declared.Add(new ConfigReference("link", link.GetProperty("id").GetString()!));
            references.Add(new ConfigReference("item", link.GetProperty("itemId").GetString()!));
            projects.Add(link.GetProperty("projectId").GetGuid());
        }

        return new SectionManifest(declared, references, projects, Array.Empty<SectionIssue>());
    }

    public Task ImportAsync(Guid destinationProjectId, JsonElement data, IIdMap idMap, CancellationToken cancellationToken = default)
    {
        _store.ImportOrder.Add(Name);
        if (FailOnImport)
        {
            throw new InvalidOperationException("Links section failed.");
        }

        foreach (var link in data.GetProperty("links").EnumerateArray())
        {
            _store.Links.Add(new TestLink(
                destinationProjectId,
                idMap.Map("link", link.GetProperty("id").GetGuid()),
                idMap.Map("item", link.GetProperty("itemId").GetGuid())));
        }

        return Task.CompletedTask;
    }
}
