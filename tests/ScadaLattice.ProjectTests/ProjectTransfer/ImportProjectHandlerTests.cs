using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.ProjectTransfer;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

public sealed class ImportProjectHandlerTests
{
    private static readonly Guid SourceProjectId = Guid.Parse("6f1c2b7e-1d2a-4c3b-9e8f-0a1b2c3d4e5f");

    [Fact]
    public async Task Import_creates_a_new_project_owned_by_the_caller_with_new_section_identifiers()
    {
        var context = new TestContext();
        var file = context.File(out var itemId);

        var result = await context.Handler.HandleAsync(new ImportProjectCommand(file, IdempotencyKey: "import-1"));

        Assert.NotEqual(SourceProjectId, result.ProjectId);
        Assert.Equal(1, result.ConfigVersion);
        var project = await context.Repository.GetAsync(result.ProjectId);
        Assert.NotNull(project);
        Assert.Equal("Postrojenje A", project.Name);
        Assert.Equal("importer-1", project.Ownership.UserId);
        var version = Assert.Single(project.Versions);
        Assert.Equal(ProjectConfigChangeReason.Imported, version.Reason);
        Assert.Equal("importer-1", version.ChangedBy);
        var item = Assert.Single(context.Store.Items);
        Assert.Equal(result.ProjectId, item.ProjectId);
        Assert.NotEqual(itemId, item.Id);
        Assert.Equal(item.Id, Assert.Single(context.Store.Links).ItemId);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("project.import", audit.Action);
        Assert.Equal("SUCCEEDED", audit.Outcome);
        Assert.Equal(result.ProjectId, audit.ResourceId);
        Assert.Equal("import-request-1", audit.CorrelationId);
    }

    [Fact]
    public async Task A_supplied_name_replaces_the_name_from_the_file()
    {
        var context = new TestContext();

        var result = await context.Handler.HandleAsync(new ImportProjectCommand(context.File(out _), "  Uvezeni projekat  ", "import-1"));

        Assert.Equal("Uvezeni projekat", (await context.Repository.GetAsync(result.ProjectId))!.Name);
    }

    [Fact]
    public async Task Import_checks_import_and_create_permissions_without_a_target_project()
    {
        var context = new TestContext();

        await context.Handler.HandleAsync(new ImportProjectCommand(context.File(out _), IdempotencyKey: "import-1"));

        Assert.Equal(
            new[] { (ProjectAction.Import, (Guid?)null), (ProjectAction.Create, (Guid?)null) },
            context.Authorization.Calls);
    }

    [Theory]
    [InlineData(ProjectAction.Import)]
    [InlineData(ProjectAction.Create)]
    public async Task Missing_permission_is_forbidden_and_writes_nothing(ProjectAction denied)
    {
        var context = new TestContext();
        context.Authorization.Denied = denied;

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(context.File(out _), IdempotencyKey: "import-1")));

        await context.AssertNothingWrittenAsync();
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("DENIED", audit.Outcome);
        Assert.Null(audit.ResourceId);
    }

    [Fact]
    public async Task Anonymous_request_is_rejected_without_checking_permissions()
    {
        var context = new TestContext(userId: null);

        await Assert.ThrowsAsync<UnauthenticatedException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(context.File(out _), IdempotencyKey: "import-1")));

        Assert.Empty(context.Authorization.Calls);
        await context.AssertNothingWrittenAsync();
        Assert.Equal("UNAUTHENTICATED", Assert.Single(context.Audit.Events).Reason);
    }

    [Fact]
    public async Task Unsupported_schema_version_is_rejected_without_a_partial_write()
    {
        var context = new TestContext();
        var json = context.Json(out _);
        json["schemaVersion"] = "9.9";

        var error = await Assert.ThrowsAsync<UnsupportedSchemaVersionException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(Bytes(json), IdempotencyKey: "import-1")));

        Assert.Equal("UNSUPPORTED_SCHEMA_VERSION", error.Code);
        await context.AssertNothingWrittenAsync();
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("FAILED", audit.Outcome);
        Assert.Equal("UNSUPPORTED_SCHEMA_VERSION", audit.Reason);
        Assert.Null(audit.ResourceId);
    }

    [Fact]
    public async Task Invalid_file_format_is_rejected_without_a_write()
    {
        var context = new TestContext();

        await Assert.ThrowsAsync<ImportFormatException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(Encoding.UTF8.GetBytes("not json"), IdempotencyKey: "import-1")));

        await context.AssertNothingWrittenAsync();
        Assert.Equal("IMPORT_FORMAT_INVALID", Assert.Single(context.Audit.Events).Reason);
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_rejected_before_it_is_read()
    {
        var context = new TestContext();
        var content = new byte[ImportProjectHandler.MaxContentBytes + 1];

        await Assert.ThrowsAsync<ImportTooLargeException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(content, IdempotencyKey: "import-1")));

        await context.AssertNothingWrittenAsync();
        Assert.Equal("IMPORT_TOO_LARGE", Assert.Single(context.Audit.Events).Reason);
    }

    [Fact]
    public async Task A_file_changed_after_export_is_rejected_by_its_checksum_without_a_write()
    {
        var context = new TestContext();
        var text = Encoding.UTF8.GetString(context.File(out _)).Replace("\"Pumpa\"", "\"Ventil\"", StringComparison.Ordinal);

        await Assert.ThrowsAsync<ChecksumMismatchException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(Encoding.UTF8.GetBytes(text), IdempotencyKey: "import-1")));

        await context.AssertNothingWrittenAsync();
        Assert.Equal("CHECKSUM_MISMATCH", Assert.Single(context.Audit.Events).Reason);
    }

    [Fact]
    public async Task A_reference_to_another_project_is_rejected_without_a_write()
    {
        var context = new TestContext();
        var json = context.Json(out _);
        json["sections"]![1]!["data"]!["links"]![0]!["projectId"] = Guid.NewGuid().ToString();

        await Assert.ThrowsAsync<ForeignProjectReferenceException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(Bytes(json), IdempotencyKey: "import-1")));

        await context.AssertNothingWrittenAsync();
        Assert.Equal("FOREIGN_PROJECT_REFERENCE", Assert.Single(context.Audit.Events).Reason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ab")]
    public async Task An_invalid_name_is_rejected_without_a_write(string? fileName)
    {
        var context = new TestContext();
        var json = context.Json(out _);
        json["source"]!["name"] = fileName is null ? "Postrojenje A" : fileName;
        var command = new ImportProjectCommand(Bytes(json), fileName is null ? "x" : null, "import-1");

        await Assert.ThrowsAsync<InvalidProjectNameException>(() => context.Handler.HandleAsync(command));

        await context.AssertNothingWrittenAsync();
    }

    [Fact]
    public async Task A_name_already_used_by_the_owner_conflicts_without_a_partial_write()
    {
        var context = new TestContext();
        await context.Repository.SaveAsync(ProjectExamples.Create(name: "Postrojenje A", ownerId: "importer-1"), 0);

        await Assert.ThrowsAsync<DuplicateProjectNameException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(context.File(out _), IdempotencyKey: "import-1")));

        Assert.Single(await context.Repository.ListAsync());
        Assert.Empty(context.Store.Items);
        Assert.Equal("DUPLICATE_PROJECT_NAME", Assert.Single(context.Audit.Events).Reason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("bad key")]
    public async Task An_invalid_idempotency_key_is_rejected_without_a_write(string? key)
    {
        var context = new TestContext();

        await Assert.ThrowsAsync<InvalidIdempotencyKeyException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(context.File(out _), IdempotencyKey: key)));

        await context.AssertNothingWrittenAsync();
    }

    [Fact]
    public async Task Repeating_the_request_returns_the_first_project_without_importing_again()
    {
        var context = new TestContext();
        var command = new ImportProjectCommand(context.File(out _), IdempotencyKey: "import-1");

        var first = await context.Handler.HandleAsync(command);
        var replay = await context.Handler.HandleAsync(command);

        Assert.Equal(first, replay);
        Assert.Single(await context.Repository.ListAsync());
        Assert.Single(context.Store.Items);
        Assert.Equal(new[] { "items", "links" }, context.Store.ImportOrder);
    }

    [Fact]
    public async Task Reusing_the_key_with_another_file_or_name_conflicts()
    {
        var context = new TestContext();
        var file = context.File(out _);
        await context.Handler.HandleAsync(new ImportProjectCommand(file, IdempotencyKey: "import-1"));

        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(context.File(out _), IdempotencyKey: "import-1")));
        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            context.Handler.HandleAsync(new ImportProjectCommand(file, "Drugi naziv", "import-1")));

        Assert.Single(await context.Repository.ListAsync());
    }

    [Fact]
    public async Task A_failure_in_the_last_section_removes_the_project_and_earlier_sections_and_the_key_can_be_retried()
    {
        var context = new TestContext();
        var command = new ImportProjectCommand(context.File(out _), IdempotencyKey: "import-1");
        context.Links.FailOnImport = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Handler.HandleAsync(command));

        Assert.Equal(new[] { "items", "links" }, context.Store.ImportOrder);
        Assert.Empty(await context.Repository.ListAsync());
        Assert.Empty(context.Store.Items);
        Assert.Empty(context.Store.Links);
        context.Links.FailOnImport = false;
        var retry = await context.Handler.HandleAsync(command);
        Assert.NotNull(await context.Repository.GetAsync(retry.ProjectId));
    }

    [Fact]
    public async Task Controller_reads_the_body_and_returns_201_with_the_new_project()
    {
        var context = new TestContext();
        var controller = context.Controller(context.File(out _), "import-1");

        var action = await controller.ImportAsync(context.Handler, CancellationToken.None, name: null, idempotencyKey: "import-1");

        var created = Assert.IsType<CreatedResult>(action.Result);
        var response = Assert.IsType<ImportProjectResponse>(created.Value);
        Assert.Equal($"/api/v1/projects/{response.ProjectId:D}", created.Location);
        Assert.Equal(1, response.ConfigVersion);
        Assert.Equal("CREATED", response.Status);
    }

    [Fact]
    public async Task Controller_reports_a_body_over_the_size_limit_to_the_use_case_which_rejects_and_audits_it()
    {
        var context = new TestContext();
        var controller = context.Controller(new byte[ImportProjectHandler.MaxContentBytes + 1], "import-1");

        await Assert.ThrowsAsync<ImportTooLargeException>(() =>
            controller.ImportAsync(context.Handler, CancellationToken.None, idempotencyKey: "import-1"));

        await context.AssertNothingWrittenAsync();
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal(("FAILED", "IMPORT_TOO_LARGE"), (audit.Outcome, audit.Reason));
    }

    [Fact]
    public async Task A_transport_flag_for_an_oversized_body_is_rejected_even_with_partial_content()
    {
        var context = new TestContext();

        await Assert.ThrowsAsync<ImportTooLargeException>(() => context.Handler.HandleAsync(
            new ImportProjectCommand(context.File(out _), IdempotencyKey: "import-1", ContentTooLarge: true)));

        await context.AssertNothingWrittenAsync();
    }

    [Fact]
    public async Task Controller_treats_repeated_idempotency_headers_as_a_missing_key()
    {
        var context = new TestContext();
        var controller = context.Controller(context.File(out _), "import-1", "import-2");

        await Assert.ThrowsAsync<InvalidIdempotencyKeyException>(() =>
            controller.ImportAsync(context.Handler, CancellationToken.None, idempotencyKey: "import-1"));

        await context.AssertNothingWrittenAsync();
    }

    private static byte[] Bytes(JsonObject json) => ExportFiles.Signed(json);

    private sealed class TestContext
    {
        public TestContext(string? userId = "importer-1")
        {
            var store = new InMemoryProjectStore();
            Repository = new InMemoryProjectRepository(store);
            Links = new LinksSection(Store);
            var transfer = new ProjectTransferService(
                new IProjectConfigSection[] { new ItemsSection(Store), Links },
                TimeProvider.System);
            Handler = new ImportProjectHandler(
                Repository,
                new UserStub(userId),
                Authorization,
                Audit,
                new CorrelationStub(),
                TimeProvider.System,
                new InMemoryProjectIdempotencyPort(new InMemoryUnitOfWork(store, new IInMemoryTransactionParticipant[] { Store })),
                new AcceptingMembershipRepository(),
                transfer);
        }

        public TestSectionStore Store { get; } = new();

        public LinksSection Links { get; }

        public InMemoryProjectRepository Repository { get; }

        public AuthorizationStub Authorization { get; } = new();

        public DevelopmentProjectAuditPort Audit { get; } = new();

        public ImportProjectHandler Handler { get; }

        public JsonObject Json(out Guid itemId)
        {
            itemId = Guid.NewGuid();
            return new JsonObject
            {
                ["format"] = "scadalattice-project",
                ["schemaVersion"] = "1.0",
                ["exportedAt"] = "2026-12-01T12:00:00Z",
                ["source"] = new JsonObject
                {
                    ["projectId"] = SourceProjectId.ToString(),
                    ["name"] = "Postrojenje A",
                    ["configVersion"] = 3
                },
                ["sections"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["name"] = "items",
                        ["version"] = "1.0",
                        ["data"] = new JsonObject
                        {
                            ["items"] = new JsonArray { new JsonObject { ["id"] = itemId.ToString(), ["label"] = "Pumpa" } }
                        }
                    },
                    new JsonObject
                    {
                        ["name"] = "links",
                        ["version"] = "1.0",
                        ["data"] = new JsonObject
                        {
                            ["links"] = new JsonArray
                            {
                                new JsonObject
                                {
                                    ["id"] = Guid.NewGuid().ToString(),
                                    ["itemId"] = itemId.ToString(),
                                    ["projectId"] = SourceProjectId.ToString()
                                }
                            }
                        }
                    }
                }
            };
        }

        public byte[] File(out Guid itemId) => Bytes(Json(out itemId));

        public ProjectTransferController Controller(byte[] body, params string[] keys)
        {
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Body = new MemoryStream(body);
            httpContext.Request.Headers["Idempotency-Key"] = keys;
            return new ProjectTransferController { ControllerContext = new ControllerContext { HttpContext = httpContext } };
        }

        public async Task AssertNothingWrittenAsync()
        {
            Assert.Empty(await Repository.ListAsync());
            Assert.Empty(Store.Items);
            Assert.Empty(Store.Links);
            Assert.Empty(Store.ImportOrder);
        }
    }

    private sealed record UserStub(string? UserId) : ICurrentUser;

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => "import-request-1";
    }

    private sealed class AuthorizationStub : IProjectAuthorizationPort
    {
        public List<(ProjectAction Action, Guid? ProjectId)> Calls { get; } = new();

        public ProjectAction? Denied { get; set; }

        public Task<bool> IsAllowedAsync(string userId, ProjectAction action, Guid? projectId,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((action, projectId));
            return Task.FromResult(action != Denied);
        }
    }
}
