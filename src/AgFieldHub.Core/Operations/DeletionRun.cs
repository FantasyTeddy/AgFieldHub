namespace AgFieldHub.Core.Operations;

/// <summary>What a daily run deleted, and what could not be deleted, with the reason.</summary>
public sealed record DeletionRun(int Deleted, IReadOnlyList<(Guid Id, Exception Error)> Failed)
{
    /// <summary>
    /// Deletes what is due. What cannot be deleted is reported and tried again with the next run; the others are deleted all the same.
    /// </summary>
    internal static async Task<DeletionRun> RunAsync(
        Func<DateTimeOffset, CancellationToken, Task<IReadOnlyList<Guid>>> listDue, Func<Guid, CancellationToken, Task> delete,
        WriteLock writeLock, TimeProvider time, CancellationToken cancellationToken)
    {
        var deleted = 0;
        var failed = new List<(Guid, Exception)>();
        foreach (var id in await listDue(time.GetUtcNow(), cancellationToken))
        {
            // One at a time under the write lock, checked again: a deletion may have been cancelled meanwhile.
            using var writing = await writeLock.AcquireAsync(cancellationToken);
            try
            {
                if ((await listDue(time.GetUtcNow(), cancellationToken)).Contains(id))
                {
                    await delete(id, cancellationToken);
                    deleted++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed.Add((id, exception));
            }
        }

        return new DeletionRun(deleted, failed);
    }
}
