using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.HMI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.HmiTests.Infrastructure.Postgres
{
    public abstract class HmiRepositoryContractTests
    {
        protected static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

        /// <summary>Repozitorijum za jedan "zahtjev". Postgres vraća novi kontekst pri svakom pozivu.</summary>
        protected abstract IHmiRepository Repo();

        /// <summary>Projekat koji postoji (Postgres ima strani ključ ka projektima).</summary>
        protected abstract Task<Guid> NewProjectAsync();

        // ---------- pomoćne metode (samo pripremaju podatke kroz javni API domena) ----------

        protected static HmiScreen NewScreen(Guid projectId, string name = "Main") =>
            HmiScreen.Create(projectId, name, 1280, 720, "engineer-1", Now);

        protected static ScreenDefinition Def(string elementId) => new()
        {
            SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
            Elements =
        {
            new ScreenElement { ElementId = elementId, Kind = "pump", W = 80, H = 80 }
        }
        };

        private async Task<HmiScreen> LoadAsync(Guid projectId, Guid screenId) =>
            (await Repo().GetScreenAsync(projectId, screenId))!;

        private async Task MutateAsync(Guid projectId, Guid screenId, Action<HmiScreen> change)
        {
            var screen = await LoadAsync(projectId, screenId);
            var expected = screen.EditVersion;
            change(screen);
            await Repo().UpdateScreenAsync(screen, expected);
        }

        // ---------- čitanje i izolacija projekata (SC-S4, 404) ----------

        [Fact]
        public async Task Add_then_get_returns_the_screen()
        {
            var projectId = await NewProjectAsync();
            var screen = NewScreen(projectId, "Glavni");
            await Repo().AddScreenAsync(screen);

            var loaded = await Repo().GetScreenAsync(projectId, screen.Id);

            Assert.NotNull(loaded);
            Assert.Equal(screen.Id, loaded!.Id);
            Assert.Equal("Glavni", loaded.Name);
            Assert.Equal(screen.EditVersion, loaded.EditVersion);
        }

        [Fact]
        public async Task Add_persists_the_draft_together_with_the_screen()
        {
            var projectId = await NewProjectAsync();
            var screen = NewScreen(projectId);
            screen.SaveDraft(Def("a"), screen.EditVersion, "engineer-1", Now);
            await Repo().AddScreenAsync(screen);

            var loaded = await LoadAsync(projectId, screen.Id);

            Assert.NotNull(loaded.Draft);
            Assert.Equal("a", loaded.Draft!.Definition.Elements[0].ElementId);
            Assert.Equal(screen.EditVersion, loaded.EditVersion);
        }

        [Fact]
        public async Task Get_with_another_project_id_returns_null()
        {
            var projectId = await NewProjectAsync();
            var otherProjectId = await NewProjectAsync();
            var screen = NewScreen(projectId);
            await Repo().AddScreenAsync(screen);

            Assert.Null(await Repo().GetScreenAsync(otherProjectId, screen.Id));
        }

        [Fact]
        public async Task Get_unknown_screen_returns_null()
        {
            var projectId = await NewProjectAsync();

            Assert.Null(await Repo().GetScreenAsync(projectId, Guid.NewGuid()));
        }

        [Fact]
        public async Task Pre_cancelled_token_cancels_repository_operation()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                Repo().ListByProjectAsync(Guid.NewGuid(), cancellation.Token));
        }

        [Fact]
        public async Task Get_by_project_and_name_is_scoped_to_the_project()
        {
            var projectId = await NewProjectAsync();
            var otherProjectId = await NewProjectAsync();
            var screen = NewScreen(projectId, "Glavni");
            await Repo().AddScreenAsync(screen);

            Assert.NotNull(await Repo().GetByProjectAndNameAsync(projectId, "Glavni"));
            Assert.Null(await Repo().GetByProjectAndNameAsync(otherProjectId, "Glavni"));
            Assert.Null(await Repo().GetByProjectAndNameAsync(projectId, "Nepostojeci"));
        }

        [Fact]
        public async Task List_returns_only_screens_of_the_project_ordered_by_name()
        {
            var projectId = await NewProjectAsync();
            var otherProjectId = await NewProjectAsync();
            await Repo().AddScreenAsync(NewScreen(projectId, "B"));
            await Repo().AddScreenAsync(NewScreen(projectId, "A"));
            await Repo().AddScreenAsync(NewScreen(otherProjectId, "C"));

            var list = await Repo().ListByProjectAsync(projectId);

            Assert.Equal(new[] { "A", "B" }, list.Select(s => s.Name).ToArray());
        }

        // ---------- jedinstvenost naziva ----------

        [Fact]
        public async Task Add_with_duplicate_name_in_same_project_throws()
        {
            var projectId = await NewProjectAsync();
            await Repo().AddScreenAsync(NewScreen(projectId, "Isti"));

            await Assert.ThrowsAsync<HmiDuplicateScreenNameException>(() =>
                Repo().AddScreenAsync(NewScreen(projectId, "Isti")));
        }

        [Fact]
        public async Task Same_name_in_a_different_project_is_allowed()
        {
            var projectId = await NewProjectAsync();
            var otherProjectId = await NewProjectAsync();
            await Repo().AddScreenAsync(NewScreen(projectId, "Isti"));

            await Repo().AddScreenAsync(NewScreen(otherProjectId, "Isti"));

            Assert.NotNull(await Repo().GetByProjectAndNameAsync(otherProjectId, "Isti"));
        }

        // ---------- izmjene, verzije i konkurentnost (7: expectedConfigVersion) ----------

        [Fact]
        public async Task Update_persists_the_saved_draft_and_new_edit_version()
        {
            var projectId = await NewProjectAsync();
            var screen = NewScreen(projectId);
            await Repo().AddScreenAsync(screen);

            await MutateAsync(projectId, screen.Id, s => s.SaveDraft(Def("a"), s.EditVersion, "engineer-1", Now));

            var loaded = await LoadAsync(projectId, screen.Id);
            Assert.Equal("a", loaded.Draft!.Definition.Elements[0].ElementId);
            Assert.Equal(screen.EditVersion + 1, loaded.EditVersion);
        }

        [Fact]
        public async Task Modifying_a_loaded_screen_does_not_change_storage_until_update()
        {
            var projectId = await NewProjectAsync();
            var screen = NewScreen(projectId);
            await Repo().AddScreenAsync(screen);

            var loaded = await LoadAsync(projectId, screen.Id);
            loaded.SaveDraft(Def("a"), loaded.EditVersion, "engineer-1", Now);

            var again = await LoadAsync(projectId, screen.Id);
            Assert.Null(again.Draft);
            Assert.Equal(screen.EditVersion, again.EditVersion);
        }

        [Fact]
        public async Task Update_with_a_stale_expected_version_throws_and_keeps_the_stored_state()
        {
            var projectId = await NewProjectAsync();
            var screen = NewScreen(projectId);
            await Repo().AddScreenAsync(screen);

            // Dva inženjera učitaju isto stanje.
            var first = await LoadAsync(projectId, screen.Id);
            var second = await LoadAsync(projectId, screen.Id);
            var expected = first.EditVersion;

            first.SaveDraft(Def("first"), expected, "engineer-1", Now);
            second.SaveDraft(Def("second"), expected, "engineer-2", Now);

            await Repo().UpdateScreenAsync(first, expected);
            await Assert.ThrowsAsync<HmiConcurrencyException>(() => Repo().UpdateScreenAsync(second, expected));

            var stored = await LoadAsync(projectId, screen.Id);
            Assert.Equal("first", stored.Draft!.Definition.Elements[0].ElementId);
            Assert.Equal(expected + 1, stored.EditVersion);
        }

        [Fact]
        public async Task Update_of_an_unknown_screen_throws_key_not_found()
        {
            var projectId = await NewProjectAsync();
            var screen = NewScreen(projectId);

            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                Repo().UpdateScreenAsync(screen, screen.EditVersion));
        }

        // ---------- životni ciklus: DRAFT, PUBLISHED, ARCHIVED (4.2) ----------

        [Fact]
        public async Task Publishing_twice_archives_the_previous_published_version()
        {
            var projectId = await NewProjectAsync();
            var screen = NewScreen(projectId);
            await Repo().AddScreenAsync(screen);

            await MutateAsync(projectId, screen.Id, s => s.SaveDraft(Def("v1"), s.EditVersion, "engineer-1", Now));
            await MutateAsync(projectId, screen.Id, s => s.Publish(s.EditVersion, "admin-1", Now));
            await MutateAsync(projectId, screen.Id, s => s.SaveDraft(Def("v2"), s.EditVersion, "engineer-1", Now));
            await MutateAsync(projectId, screen.Id, s => s.Publish(s.EditVersion, "admin-1", Now));

            var loaded = await LoadAsync(projectId, screen.Id);
            Assert.Equal(2, loaded.Versions.Count);
            Assert.Equal(2, loaded.Published!.VersionNumber);
            Assert.Null(loaded.Draft);
            Assert.Equal(1, loaded.Versions.Count(v => v.State == ScreenState.Archived));
        }

        [Fact]
        public async Task Published_version_is_null_before_publishing()
        {
            var projectId = await NewProjectAsync();
            var screen = NewScreen(projectId);
            screen.SaveDraft(Def("a"), screen.EditVersion, "engineer-1", Now);
            await Repo().AddScreenAsync(screen);

            Assert.Null(await Repo().GetPublishedVersionAsync(projectId, screen.Id));
        }

        [Fact]
        public async Task Published_version_is_scoped_to_the_project()
        {
            var projectId = await NewProjectAsync();
            var otherProjectId = await NewProjectAsync();
            var screen = NewScreen(projectId);
            screen.SaveDraft(Def("a"), screen.EditVersion, "engineer-1", Now);
            screen.Publish(screen.EditVersion, "admin-1", Now);
            await Repo().AddScreenAsync(screen);

            Assert.NotNull(await Repo().GetPublishedVersionAsync(projectId, screen.Id));
            Assert.Null(await Repo().GetPublishedVersionAsync(otherProjectId, screen.Id));
        }

        [Fact]
        public async Task Editing_a_published_screen_leaves_the_published_version_untouched()
        {
            var projectId = await NewProjectAsync();
            var screen = NewScreen(projectId);
            screen.SaveDraft(Def("v1"), screen.EditVersion, "engineer-1", Now);
            screen.Publish(screen.EditVersion, "admin-1", Now);
            await Repo().AddScreenAsync(screen);

            await MutateAsync(projectId, screen.Id, s => s.SaveDraft(Def("v2"), s.EditVersion, "engineer-1", Now));

            var published = await Repo().GetPublishedVersionAsync(projectId, screen.Id);
            Assert.Equal("v1", published!.Definition.Elements[0].ElementId);
            var loaded = await LoadAsync(projectId, screen.Id);
            Assert.Equal("v2", loaded.Draft!.Definition.Elements[0].ElementId);
        }
    }
}
