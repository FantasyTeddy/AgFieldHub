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

    /// <summary>Sends one guidance line of a name (endpoint 5).</summary>
    Task<int> PutLineAsync(int device, string name, string line);

    Task<int> DeleteLineAsync(int device, string name);

    /// <summary>Deletes the field (moves it to the trash).</summary>
    Task<int> DeleteFieldAsync(int device);

    Task AdvanceAsync(TimeSpan time);

    /// <summary>The current version, or null if the field does not exist or is in the trash.</summary>
    Task<SimState?> CurrentAsync();

    /// <summary>The number of versions and of receipts of the field.</summary>
    Task<(int Versions, int Receipts)> CountsAsync();

    /// <summary>The parts flagged (conflict, notice or attention entry) since the previous call.</summary>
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
    public bool IsConflict => Kind == FlagKind.Conflict;
}

/// <summary>
/// Model A: every upload that differs becomes current, as far as can be observed, the behaviour of AgShare. Nothing is merged or
/// flagged; there is no history.
/// </summary>
public sealed class LatestWinsServer : ISimServer
{
    private SimState? _current;
    private bool _trashed;
    private int _versions;
    private int _receipts;

    public string Description => "A: latest upload wins";

    public Task ListAsync(int device) => Task.CompletedTask;

    public Task<SimState?> GetAsync(int device) => Task.FromResult(_trashed ? null : _current);

    public Task<int> PutAsync(int device, SimState state)
    {
        var created = _current is null;
        _versions += created || _trashed || !state.Equals(_current) ? 1 : 0;
        _receipts++;
        _current = state;
        _trashed = false;
        return Task.FromResult(created ? 201 : 200);
    }

    public Task<int> PatchBoundaryAsync(int device, string? boundary) => Change(SimState.Boundary, boundary);

    public Task<int> PutLineAsync(int device, string name, string line) =>
        Change(SimState.LinePrefix + name, _current is null ? line : LineChanges.Apply(_current, SimState.LinePrefix + name, line, add: false)[SimState.LinePrefix + name]);

    public Task<int> DeleteLineAsync(int device, string name) => Change(SimState.LinePrefix + name, null);

    public Task<int> DeleteFieldAsync(int device)
    {
        if (_current is null || _trashed)
        {
            return Task.FromResult(404);
        }

        _trashed = true;
        _receipts++;
        return Task.FromResult(204);
    }

    public Task AdvanceAsync(TimeSpan time) => Task.CompletedTask;

    public Task<SimState?> CurrentAsync() => Task.FromResult(_trashed ? null : _current);

    public Task<(int Versions, int Receipts)> CountsAsync() => Task.FromResult((_versions, _receipts));

    public Task<IReadOnlyList<SimFlag>> TakeFlagsAsync() => Task.FromResult<IReadOnlyList<SimFlag>>([]);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<int> Change(string part, string? value)
    {
        if (_current is null || _trashed)
        {
            return Task.FromResult(404);
        }

        _receipts++;
        if (_current[part] != value)
        {
            _versions++;
            _current = _current.With(part, value);
        }

        return Task.FromResult(200);
    }
}

/// <summary>
/// Model B (ADR-0031, ADR-0032): what a device may know of a field is a set of possible bases: what it holds according to its
/// uploads, and every version it read since, including the read directly before a complete upload. Per part, with V the values of
/// the possible bases:
/// <list type="bullet">
/// <item>upload = current: nothing to do;</item>
/// <item>upload in V (perhaps unchanged by the device): the current value is kept. Silent if every possible base had the uploaded
/// value; otherwise an attention entry. A device without possible bases that lacks a part the current version has also gets an
/// attention entry;</item>
/// <item>upload not in V (changed by the device): taken. Silent if every possible base had the current value; otherwise a notice
/// if one had it, and a conflict if none had it.</item>
/// </list>
/// A change-only request takes the part it names, with the same notice and conflict rule. Restoring a field from the trash by an
/// upload is a notice on the part "field".
/// </summary>
/// <param name="leaveOutPublicFlagRead">For comparison only: leave out the read directly before a complete upload (ADR-0031).</param>
/// <param name="useDownloadEvidence">For comparison only: infer downloads from values in the upload (rejected, it relies on unique values).</param>
public sealed class CertainBaseServer(bool leaveOutPublicFlagRead = false, bool useDownloadEvidence = false) : ISimServer
{
    private readonly Dictionary<int, List<SimState>> _sent = [];
    private readonly Dictionary<int, List<SimState>> _reads = [];
    private readonly HashSet<int> _lastRequestWasRead = [];
    private readonly Dictionary<int, (string Part, List<string> Row, TimeSpan At)> _lastLine = [];
    private TimeSpan _now;
    private readonly List<SimFlag> _flags = [];
    private SimState? _current;
    private bool _trashed;
    private int _versions;
    private int _receipts;

    public string Description => "B: possible bases and graded flags";

    public Task ListAsync(int device)
    {
        _lastRequestWasRead.Remove(device);
        _lastLine.Remove(device);
        return Task.CompletedTask;
    }

    public Task<SimState?> GetAsync(int device)
    {
        _lastRequestWasRead.Remove(device);
        _lastLine.Remove(device);
        if (_current is null || _trashed)
        {
            return Task.FromResult<SimState?>(null);
        }

        Reads(device).Add(_current);
        _lastRequestWasRead.Add(device);
        return Task.FromResult<SimState?>(_current);
    }

    public Task<int> PutAsync(int device, SimState state)
    {
        var upload = state;
        var reads = Reads(device);
        _lastLine.Remove(device);
        if (_lastRequestWasRead.Remove(device) && leaveOutPublicFlagRead && reads.Count > 0)
        {
            reads.RemoveAt(reads.Count - 1);
        }

        _receipts++;
        if (_current is null)
        {
            _current = upload;
            _versions++;
            Uploaded(device, upload);
            return Task.FromResult(201);
        }

        var current = _current;
        var bases = useDownloadEvidence ? WithDownloadEvidence(device, upload) : PossibleBases(device);
        var candidates = bases.Count == 0 ? [SimState.Empty] : bases;
        var result = current;
        var changed = false;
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
                // Certainly unchanged only if every possible base had the uploaded value.
                if (known.Count > 1 || (bases.Count == 0 && c is not null))
                {
                    _flags.Add(new SimFlag(part, FlagKind.Attention));
                }
            }
            else
            {
                if (known.Count != 1 || !known.Contains(c))
                {
                    _flags.Add(new SimFlag(part, known.Contains(c) ? FlagKind.Notice : FlagKind.Conflict));
                }

                result = result.With(part, u);
                changed = true;
            }
        }

        if (_trashed)
        {
            _flags.Add(new SimFlag(SimulationRunner.FieldPart, FlagKind.Notice));
            _trashed = false;
            changed = true;
        }

        _versions += changed ? 1 : 0;
        _current = result;
        Uploaded(device, upload);
        return Task.FromResult(200);
    }

    public Task<int> PatchBoundaryAsync(int device, string? boundary)
    {
        _lastLine.Remove(device);
        return Task.FromResult(Change(device, SimState.Boundary, state => state.With(SimState.Boundary, boundary), out _));
    }

    /// <summary>
    /// A guidance line (ADR-0032, ADR-0033): it changes nothing if it matches a line of its name; it is added if it directly follows
    /// a line of the same name from the same device (with a notice if the name has a line the row did not send), or if the name
    /// has several lines (with a notice); otherwise it replaces the single line of its name.
    /// </summary>
    public Task<int> PutLineAsync(int device, string name, string line)
    {
        var part = SimState.LinePrefix + name;
        // A row: the client sends the lines of a name within the same second; the server waits at most 10 seconds.
        var row = _lastLine.Remove(device, out var last) && last.Part == part && _now - last.At <= TimeSpan.FromSeconds(10) ? last.Row : null;
        var c = _current?[part];
        var result = Change(device, part, state => LineChanges.Apply(state, part, line, add: row is not null), out var flagged);
        if (result == 200)
        {
            var before = SimState.Lines(c);
            var after = SimState.Lines(_current![part]);
            var added = after.Count > before.Count;
            var notice = row is null
                ? added && before.Count > 1
                : added && before.Any(existing => !row.Contains(existing));
            if (notice && !flagged)
            {
                _flags.Add(new SimFlag(part, FlagKind.Notice));
            }

            _lastLine[device] = (part, [.. row ?? [], line], _now);
        }

        return Task.FromResult(result);
    }

    public Task<int> DeleteLineAsync(int device, string name)
    {
        _lastLine.Remove(device);
        return Task.FromResult(Change(device, SimState.LinePrefix + name, state => state.With(SimState.LinePrefix + name, null), out _));
    }

    public Task<int> DeleteFieldAsync(int device)
    {
        _lastRequestWasRead.Remove(device);
        _lastLine.Remove(device);
        if (_current is null || _trashed)
        {
            return Task.FromResult(404);
        }

        _trashed = true;
        _receipts++;
        return Task.FromResult(204);
    }

    public Task AdvanceAsync(TimeSpan time)
    {
        _now += time;
        return Task.CompletedTask;
    }

    public Task<SimState?> CurrentAsync() => Task.FromResult(_trashed ? null : _current);

    public Task<(int Versions, int Receipts)> CountsAsync() => Task.FromResult((_versions, _receipts));

    public Task<IReadOnlyList<SimFlag>> TakeFlagsAsync()
    {
        var flags = _flags.ToList();
        _flags.Clear();
        return Task.FromResult<IReadOnlyList<SimFlag>>(flags);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>
    /// A change-only request names its part explicitly: taken, with a notice or conflict if not every possible base had the current
    /// value.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <param name="part">The part the request names.</param>
    /// <param name="apply">Applies the change to a state.</param>
    /// <param name="flagged">Whether the part was flagged.</param>
    private int Change(int device, string part, Func<SimState, SimState> apply, out bool flagged)
    {
        _lastRequestWasRead.Remove(device);
        flagged = false;
        if (_current is null || _trashed)
        {
            return 404;
        }

        _receipts++;
        var c = _current[part];
        var value = apply(_current)[part];
        var bases = PossibleBases(device);
        var candidates = bases.Count == 0 ? [SimState.Empty] : bases;
        if (value != c)
        {
            var known = candidates.Select(candidate => candidate[part]).ToHashSet();
            if (known.Count != 1 || !known.Contains(c))
            {
                _flags.Add(new SimFlag(part, known.Contains(c) ? FlagKind.Notice : FlagKind.Conflict));
                flagged = true;
            }

            _current = _current.With(part, value);
            _versions++;
        }

        // The device holds one of its possible bases with the change applied.
        _sent[device] = [.. candidates.Select(apply).Distinct()];
        Reads(device).Clear();
        return 200;
    }

    /// <summary>The device's possible bases: what it holds according to its uploads, and the versions it read since.</summary>
    private List<SimState> PossibleBases(int device)
    {
        var bases = new List<SimState>(_sent.GetValueOrDefault(device) ?? []);
        bases.AddRange(Reads(device));
        return [.. bases.Distinct()];
    }

    /// <summary>
    /// For comparison only: the possible bases, narrowed by the upload itself, assuming that a value the device can only have from a
    /// read proves that it stored that read. Unsafe when values repeat.
    /// </summary>
    private List<SimState> WithDownloadEvidence(int device, SimState upload)
    {
        var reads = Reads(device);
        var sent = _sent.GetValueOrDefault(device);
        var evidence = upload.Parts
            .Where(pair => (sent is null || sent.All(state => state[pair.Key] != pair.Value)) && reads.Any(read => read[pair.Key] == pair.Value))
            .ToList();
        var stored = reads.Where(read => evidence.All(pair => read[pair.Key] == pair.Value)).ToList();
        return evidence.Count == 0 || stored.Count == 0 ? PossibleBases(device) : stored;
    }

    private void Uploaded(int device, SimState sent)
    {
        _sent[device] = [sent];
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

/// <summary>How the server applies one guidance line of a name to a state (ADR-0032, ADR-0033).</summary>
public static class LineChanges
{
    /// <summary>
    /// Nothing changes if the line matches a line of its name. Otherwise it is added if <paramref name="add"/> is set or the name
    /// has no line or several lines, and replaces the single line of the name otherwise.
    /// </summary>
    public static SimState Apply(SimState state, string part, string line, bool add)
    {
        var lines = SimState.Lines(state[part]);
        if (lines.Contains(line))
        {
            return state;
        }

        return state.With(part, add || lines.Count != 1 ? SimState.JoinLines([.. lines, line]) : line);
    }
}
