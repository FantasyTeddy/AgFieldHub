namespace AgFieldHub.Core.Tests;

/// <summary>
/// Checks how much a calculation does, by the memory it allocates. Unlike its time, this does not depend on how fast or how
/// busy the computer is. The comparisons allocate for each segment, crossing and candidate they look at.
/// </summary>
internal static class Work
{
    public static void AssertAllocates(long maximumMegabytes, Action calculation)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        calculation();
        var megabytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 1_000_000.0;

        Assert.True(megabytes <= maximumMegabytes, $"{megabytes:0.0} MB allocated, at most {maximumMegabytes} MB expected.");
    }
}
