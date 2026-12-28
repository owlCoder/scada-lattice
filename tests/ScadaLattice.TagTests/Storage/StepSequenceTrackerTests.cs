using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Storage;

public sealed class StepSequenceTrackerTests
{
    [Fact]
    public void A_jump_counts_the_steps_between_and_a_late_or_repeated_step_counts_none()
    {
        var tracker = new StepSequenceTracker();

        var missing = new long[] { 7, 8, 12, 10, 12, 13 }
            .Select(sequence => tracker.CountMissing(TagExamples.InstanceA, sequence))
            .ToArray();

        Assert.Equal(new long[] { 0, 0, 3, 0, 0, 0 }, missing);
    }

    [Fact]
    public void Sources_are_counted_separately()
    {
        var tracker = new StepSequenceTracker();
        tracker.CountMissing(TagExamples.InstanceA, 1);

        Assert.Equal(0, tracker.CountMissing(TagExamples.InstanceB, 100));
        Assert.Equal(0, tracker.CountMissing(TagExamples.InstanceA, 2));
    }
}
