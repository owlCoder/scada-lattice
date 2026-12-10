using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.HmiTests.Infrastructure.Postgres;
using ScadaLattice.Infrastructure.HMI.InMemory;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.HmiTests.Infrastructure.InMemory
{
    public sealed class InMemoryHmiRepositoryContractTests : HmiRepositoryContractTests
    {
        // xUnit pravi novu instancu klase za svaki test, pa je repozitorijum uvijek čist.
        private readonly InMemoryHmiRepository _repository = new();

        protected override IHmiRepository Repo() => _repository;

        // U memoriji nema stranog ključa, pa je dovoljan bilo koji Guid.
        protected override Task<Guid> NewProjectAsync() => Task.FromResult(Guid.NewGuid());
    }
}
