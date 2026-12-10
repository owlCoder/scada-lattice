using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Infrastructure.HMI.Postgres;
using ScadaLattice.Infrastructure.HMI.Postgres.Repository;

namespace ScadaLattice.HmiTests.Infrastructure.Postgres
{
    [Collection("Postgres HMI")]
    public sealed class PostgresHmiRepositoryContractTests : HmiRepositoryContractTests
    {
        private readonly PostgresHmiDatabase _database;

        public PostgresHmiRepositoryContractTests(PostgresHmiDatabase database)
        {
            _database = database;
        }

        // Svaki poziv = novi DbContext, kao što bi bio i svaki HTTP zahtjev.
        protected override IHmiRepository Repo()
        {
            var context = _database.CreateHmiContext();
            return new HmiRepository(context, new HmiUnitOfWork(context));
        }

        protected override Task<Guid> NewProjectAsync() => PostgresTestProjects.InsertAsync(_database);
    }

    /// <summary>Zajednička pomoćna metoda: red u projects sa svim obaveznim kolonama.</summary>
    internal static class PostgresTestProjects
    {
        public static async Task<Guid> InsertAsync(PostgresHmiDatabase database)
        {
            var projectId = Guid.NewGuid();
            await using var connection = database.CreateConnection();
            await using var command = connection.CreateCommand();
            command.CommandText =
                """
            INSERT INTO projects
                (id, name, config_version, status, owner_id, created_at, updated_at)
            VALUES
                (@id, @name, 1, 'ACTIVE', 'hmi-test', now(), now())
            """;
            command.Parameters.AddWithValue("id", projectId);
            command.Parameters.AddWithValue("name", "HMI " + projectId);
            await command.ExecuteNonQueryAsync();
            return projectId;
        }
    }

}
