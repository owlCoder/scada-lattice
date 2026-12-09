namespace ScadaLattice.Domain.Tags.Quality;

/// <summary>What a new reading does to the current value of its tag (specification 4.3).</summary>
public enum ReadingOrderOutcome
{
    /// <summary>No current value yet, or a higher sequence: the reading becomes the current value.</summary>
    Current,

    /// <summary>A lower sequence: the reading is late and goes to history only.</summary>
    HistoryOnly,

    /// <summary>The same sequence: a repeated message, nothing changes.</summary>
    Duplicate
}
