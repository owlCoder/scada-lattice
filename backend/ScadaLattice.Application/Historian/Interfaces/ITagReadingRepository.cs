using ScadaLattice.Application.Historian.Records;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Historian.Interfaces
{
    public interface ITagReadingRepository
    {
        /// <summary>
        /// Upisuje batch očitavanja. Duplikati po (TagId, Sequence) se ignorišu (idempotentnost).
        /// </summary>
        Task AddRangeAsync(IReadOnlyList<TagReading> readings, CancellationToken cancellationToken = default);

        /// <summary>
        /// Vraća sirova (raw) istorijska očitavanja sortirana hronološki.
        /// </summary>
        Task<IReadOnlyList<TagReading>> QueryRawAsync(HistoryQuery query, CancellationToken cancellationToken = default);

        /// <summary>
        /// Vraća agregirane vrednosti po vremenskim intervalima (bucket-ima).
        /// </summary>
        Task<IReadOnlyList<AggregatedReading>> QueryAggregatedAsync(HistoryQuery query, CancellationToken cancellationToken = default);
    }
}
