namespace AgFieldHub.Host.Tests.Simulation;

/// <summary>A server under test, seen through the requests of the AgShare API for one field.</summary>
public interface ISimServer : IAsyncDisposable
{
    string Description { get; }

    Task ListAsync(int device);

    /// <summary>Reads the field. Null if the server answers 404.</summary>
    Task<SimState?> GetAsync(int device);

    Task<int> PutAsync(int device, SimState state);

    Task<int> PatchBoundaryAsync(int device, string? boundary);

    Task<int> PutLineAsync(int device, string name, string value);

    Task<int> DeleteLineAsync(int device, string name);

    Task AdvanceAsync(TimeSpan time);

    /// <summary>The current version, or null if the field does not exist.</summary>
    Task<SimState?> CurrentAsync();

    /// <summary>The parts flagged (conflict or attention entry) since the previous call.</summary>
    Task<IReadOnlyList<SimFlag>> TakeFlagsAsync();
}

/// <summary>The kind of a flag on a part.</summary>
public enum FlagKind
{
    /// <summary>Both changed the part: the upload became current, both variants are kept.</summary>
    Conflict,

    /// <summary>The upload changed a part another device had changed, but the device may have known that change.</summary>
    Notice,

    /// <summary>The current value was kept; the upload's value waits to be applied or dismissed.</summary>
    Attention,
}

/// <summary>A flagged part.</summary>
public sealed record SimFlag(string Part, FlagKind Kind)
{
    /// <summary>Whether the user is told about the part: every kind is a flag for the invariants.</summary>
    public bool IsConflict => Kind == FlagKind.Conflict;
}

/// <summary>Model A: every upload that differs becomes current. Nothing is merged or flagged.</summary>
public sealed class LatestWinsServer : ISimServer
{
    private SimState? _current;

    public string Description => "A: latest upload wins";

    public Task ListAsync(int device) => Task.CompletedTask;

    public Task<SimState?> GetAsync(int device) => Task.FromResult(_current);

    public Task<int> PutAsync(int device, SimState state)
    {
        var created = _current is null;
        _current = state;
        return Task.FromResult(created ? 201 : 200);
    }

    public Task<int> PatchBoundaryAsync(int device, string? boundary) => Change(SimState.Boundary, boundary);

    public Task<int> PutLineAsync(int device, string name, string value) => Change(SimState.LinePrefix + name, value);

    public Task<int> DeleteLineAsync(int device, string name) => Change(SimState.LinePrefix + name, null);

    public Task AdvanceAsync(TimeSpan time) => Task.CompletedTask;

    public Task<SimState?> CurrentAsync() => Task.FromResult(_current);

    public Task<IReadOnlyList<SimFlag>> TakeFlagsAsync() => Task.FromResult<IReadOnlyList<SimFlag>>([]);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<int> Change(string part, string? value)
    {
        if (_current is null)
        {
            return Task.FromResult(404);
        }

        _current = _current.With(part, value);
        return Task.FromResult(200);
    }
}

/// <summary>
/// Model B: what a device may know of a field is a set of candidate states: what it sent with its last upload, and every version
/// it read since. The read directly before a complete upload is left out: the client always reads the field for its public
/// flag before a complete upload, without storing it. Per part, with V the values of the candidates:
/// <list type="bullet">
/// <item>upload = current: nothing to do;</item>
/// <item>upload in V (perhaps unchanged by the device): the current value is kept. If every candidate had the uploaded value,
/// the device certainly did not change it, and this is silent; otherwise it is an attention entry;</item>
/// <item>upload not in V (changed by the device): taken if every candidate had the current value, otherwise a conflict.</item>
/// </list>
/// </summary>
public sealed class CertainBaseServer(bool ignorePublicFlagRead = true, bool useDownloadEvidence = false) : ISimServer
{
    private readonly Dictionary<int, List<SimState>> _bases = [];
    private readonly Dictionary<int, List<SimState>> _reads = [];
    private readonly HashSet<int> _lastRequestWasRead = [];
    private readonly List<SimFlag> _flags = [];
    private SimState? _current;

    public string Description => useDownloadEvidence ? "B with download evidence" : ignorePublicFlagRead ? "B: certain base + attention" : "B without leaving out the public-flag read";

    public Task ListAsync(int device)
    {
        _lastRequestWasRead.Remove(device);
        return Task.CompletedTask;
    }

    public Task<SimState?> GetAsync(int device)
    {
        if (_current is not null)
        {
            Reads(device).Add(_current);
            _lastRequestWasRead.Add(device);
        }

        return Task.FromResult(_current);
    }

    public Task<int> PutAsync(int device, SimState state)
    {
        var upload = state;
        var reads = Reads(device);
        if (_lastRequestWasRead.Remove(device) && ignorePublicFlagRead && reads.Count > 0)
        {
            reads.RemoveAt(reads.Count - 1);
        }

        if (_current is null)
        {
            _current = upload;
            Uploaded(device, upload);
            return Task.FromResult(201);
        }

        var current = _current;
        var candidates = useDownloadEvidence ? WithDownloadEvidence(device, upload) : Candidates(device);
        var result = current;
        foreach (var part in SimState.AllParts([upload, current, .. candidates]))
        {
            var u = upload[part];
            var c = current[part];
            if (u == c)
            {
                continue;
            }

            var known = candidates.Select(candidate => candidate[part]).ToHashSet();
            if (known.Contains(u))
            {
                // Certainly unchanged only if every candidate had the uploaded value; otherwise the device may have changed it.
                if (known.Count > 1)
                {
                    _flags.Add(new SimFlag(part, FlagKind.Attention));
                }
            }
            else
            {
                if (known.Count != 1 || !known.Contains(c))
                {
                    // Certainly a conflict if the device cannot have known the current value; otherwise a notice.
                    _flags.Add(new SimFlag(part, known.Contains(c) ? FlagKind.Notice : FlagKind.Conflict));
                }

                result = result.With(part, u);
            }
        }

        _current = result;
        Uploaded(device, upload);
        return Task.FromResult(200);
    }

    public Task<int> PatchBoundaryAsync(int device, string? boundary) => Change(device, SimState.Boundary, boundary);

    public Task<int> PutLineAsync(int device, string name, string value) => Change(device, SimState.LinePrefix + name, value);

    public Task<int> DeleteLineAsync(int device, string name) => Change(device, SimState.LinePrefix + name, null);

    public Task AdvanceAsync(TimeSpan time) => Task.CompletedTask;

    public Task<SimState?> CurrentAsync() => Task.FromResult(_current);

    public Task<IReadOnlyList<SimFlag>> TakeFlagsAsync()
    {
        var flags = _flags.ToList();
        _flags.Clear();
        return Task.FromResult<IReadOnlyList<SimFlag>>(flags);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>A change-only request names its part explicitly: taken if every candidate had the current value, otherwise a conflict.</summary>
    private Task<int> Change(int device, string part, string? value)
    {
        _lastRequestWasRead.Remove(device);
        if (_current is null)
        {
            return Task.FromResult(404);
        }

        var c = _current[part];
        var candidates = Candidates(device);
        if (value != c)
        {
            var known = candidates.Select(candidate => candidate[part]).ToHashSet();
            if (known.Count != 1 || !known.Contains(c))
            {
                _flags.Add(new SimFlag(part, known.Contains(c) ? FlagKind.Notice : FlagKind.Conflict));
            }

            _current = _current.With(part, value);
        }

        // The device holds one of its possible bases with the change applied.
        _bases[device] = [.. candidates.Select(candidate => candidate.With(part, value))];
        Reads(device).Clear();
        return Task.FromResult(200);
    }

    /// <summary>
    /// The candidates, narrowed by the upload itself: a download replaces the whole local copy, so if the upload has a value that
    /// the device can only have from a read (not from its last upload), the device stored a read with that value.
    /// </summary>
    private List<SimState> WithDownloadEvidence(int device, SimState upload)
    {
        var reads = Reads(device);
        var sent = _bases.GetValueOrDefault(device);
        var evidence = upload.Parts
            .Where(pair => (sent is null || sent.All(state => state[pair.Key] != pair.Value)) && reads.Any(read => read[pair.Key] == pair.Value))
            .ToList();
        if (evidence.Count == 0)
        {
            return Candidates(device);
        }

        var stored = reads.Where(read => evidence.All(pair => read[pair.Key] == pair.Value)).ToList();
        return stored.Count == 0 ? Candidates(device) : stored;
    }

    /// <summary>The states the device may know: its last upload and the versions it read since; an empty field if none.</summary>
    private List<SimState> Candidates(int device)
    {
        var candidates = new List<SimState>(Reads(device));
        if (_bases.TryGetValue(device, out var sent))
        {
            candidates.AddRange(sent);
        }

        return candidates.Count == 0 ? [SimState.Empty] : candidates;
    }

    private void Uploaded(int device, SimState sent)
    {
        _bases[device] = [sent];
        Reads(device).Clear();
    }

    private List<SimState> Reads(int device)
    {
        if (!_reads.TryGetValue(device, out var reads))
        {
            reads = [];
            _reads[device] = reads;
        }

        return reads;
    }
}
