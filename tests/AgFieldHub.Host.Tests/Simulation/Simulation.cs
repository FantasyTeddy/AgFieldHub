namespace AgFieldHub.Host.Tests.Simulation;

/// <summary>The client version a simulated device behaves like (protocol document, sections 5, 6, 11 and 12).</summary>
public enum ClientKind
{
    /// <summary>Release 6.8.6: every upload is a read followed by a complete upload.</summary>
    Release686,

    /// <summary>The develop branch: change-only requests based on the client's upload record.</summary>
    Develop,
}

public enum EditKind
{
    NewLine,
    ChangeLine,
    DeleteLine,
    Boundary,
    Rename,

    /// <summary>
    /// The part gets a value it had before: a name typed again, or a boundary or line imported again from the same file. Values
    /// are therefore not always unique.
    /// </summary>
    Reuse,
}

/// <summary>One step of a scenario. Steps that are not possible in the current situation do nothing.</summary>
public abstract record SimAction
{
    public sealed record Edit(int Device, EditKind Kind, int Pick) : SimAction;

    /// <summary>The field is closed with automatic upload: a 6.8.6 client reads and uploads without requesting the list.</summary>
    public sealed record CloseField(int Device) : SimAction;

    /// <summary>The bulk upload dialog: the field list, then the upload.</summary>
    public sealed record BulkUpload(int Device) : SimAction;

    /// <summary>The download dialog shows the field as a preview and is closed.</summary>
    public sealed record Preview(int Device) : SimAction;

    /// <summary>The download dialog shows the field and it is opened: a download.</summary>
    public sealed record Open(int Device) : SimAction;

    /// <summary>Download All with force overwrite: a download without a preview.</summary>
    public sealed record DownloadAll(int Device) : SimAction;

    public sealed record Wait(int Seconds) : SimAction;
}

public sealed record Scenario(IReadOnlyList<ClientKind> Devices, IReadOnlyList<SimAction> Actions)
{
    public override string ToString() =>
        $"devices: {string.Join(", ", Devices.Select((kind, i) => $"{i}={kind}"))}\n" + string.Join("\n", Actions.Select((action, i) => $"  {i + 1}. {action}"));
}

/// <summary>A broken invariant, at the step where it was found.</summary>
public sealed record Violation(int Step, string Kind, string Part, string Detail)
{
    public override string ToString() => $"step {Step}: {Kind} of {Part}: {Detail}";
}

public sealed class SimMetrics
{
    public int Uploads { get; set; }

    public int Conflicts { get; set; }

    public int AttentionEntries { get; set; }

    public int Notices { get; set; }

    /// <summary>Notices where the device did not in fact know the other device's change: a real conflict shown as a notice.</summary>
    public int NoticesHidingAConflict { get; set; }

    /// <summary>Uploads with at least one notice.</summary>
    public int UploadsWithNotice { get; set; }

    /// <summary>Uploads that open at least one conflict.</summary>
    public int UploadsWithConflict { get; set; }

    /// <summary>Uploads with at least one attention entry: the web interface shows one entry per upload.</summary>
    public int UploadsWithAttention { get; set; }

    /// <summary>Attention entries where the uploading device had in fact changed the part (for example deleted a line after a download).</summary>
    public int AttentionEntriesWithIntention { get; set; }

    /// <summary>Conflicts where the uploading device really changed the part without knowing the other device's change.</summary>
    public int NeededConflicts { get; set; }

    /// <summary>Attention entries where the uploading device really changed the part without knowing the other device's change.</summary>
    public int NeededAttentionEntries { get; set; }

    public int SilentOverwrites { get; set; }

    /// <summary>Uploads that silently replaced at least one change of another device.</summary>
    public int UploadsWithSilentOverwrite { get; set; }

    /// <summary>Simulated runs (for example months of a farm) added up in these metrics.</summary>
    public int Runs { get; set; } = 1;

    public int SilentIgnores { get; set; }

    public void Add(SimMetrics other)
    {
        Uploads += other.Uploads;
        Conflicts += other.Conflicts;
        AttentionEntries += other.AttentionEntries;
        Notices += other.Notices;
        NoticesHidingAConflict += other.NoticesHidingAConflict;
        UploadsWithNotice += other.UploadsWithNotice;
        UploadsWithConflict += other.UploadsWithConflict;
        UploadsWithAttention += other.UploadsWithAttention;
        AttentionEntriesWithIntention += other.AttentionEntriesWithIntention;
        NeededConflicts += other.NeededConflicts;
        NeededAttentionEntries += other.NeededAttentionEntries;
        SilentOverwrites += other.SilentOverwrites;
        UploadsWithSilentOverwrite += other.UploadsWithSilentOverwrite;
        Runs += other.Runs;
        SilentIgnores += other.SilentIgnores;
    }
}

/// <param name="Violations">The broken invariants.</param>
/// <param name="Metrics">Counts of uploads and flags.</param>
/// <param name="Trace">After each upload: the current state and the flags, to compare servers step by step.</param>
public sealed record SimResult(IReadOnlyList<Violation> Violations, SimMetrics Metrics, IReadOnlyList<string> Trace);

/// <summary>
/// Runs a scenario against a server and checks two invariants after every upload:
/// <list type="bullet">
/// <item>no silent overwrite: when the current value of a part changes away from the last delivered intention, the uploading
/// device knew that intention (it downloaded it or made it), or the part is flagged;</item>
/// <item>no silent ignore: an intention a device delivers is current afterwards, or the part is flagged.</item>
/// </list>
/// An intention is an edit on a device that differs from the device's state after its last upload or download.
/// </summary>
public sealed class SimulationRunner
{
    private readonly List<string> _lineNames = [];
    private int _nextLineName;

    private readonly ISimServer _server;
    private readonly List<SimDevice> _devices;
    private readonly Dictionary<string, string> _latestIntention = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _intentionOwner = new(StringComparer.Ordinal);
    private readonly List<Violation> _violations = [];
    private readonly SimMetrics _metrics = new();
    private readonly List<string> _trace = [];
    private readonly Dictionary<string, List<string>> _history = new(StringComparer.Ordinal);
    private int _nextValue;
    private int _step;

    private SimulationRunner(ISimServer server, IReadOnlyList<ClientKind> devices)
    {
        _server = server;
        _devices = [.. devices.Select((kind, i) => new SimDevice(i, kind))];
    }

    public static async Task<SimResult> RunAsync(ISimServer server, Scenario scenario)
    {
        var runner = new SimulationRunner(server, scenario.Devices);
        await runner.CreateFieldAsync();
        foreach (var action in scenario.Actions)
        {
            runner._step++;
            await runner.ExecuteAsync(action);
        }

        return new SimResult(runner._violations, runner._metrics, runner._trace);
    }

    /// <summary>Device 0 creates the field and uploads it.</summary>
    private async Task CreateFieldAsync()
    {
        var device = _devices[0];
        device.Local = SimState.Empty
            .With(SimState.Name, NewValue("field"))
            .With(SimState.Boundary, NewValue("boundary"))
            .With(SimState.LinePrefix + NewLineName(), NewValue("line"));
        device.Dirty.UnionWith(device.Local.Parts.Keys);
        foreach (var (part, value) in device.Local.Parts)
        {
            _history[part] = [value];
        }

        device.Snapshots.Add(device.Local);
        await UploadAsync(device, listFirst: false);
    }

    private async Task ExecuteAsync(SimAction action)
    {
        switch (action)
        {
            case SimAction.Edit edit:
                Edit(_devices[edit.Device % _devices.Count], edit.Kind, edit.Pick);

                // Editing a field (driving a boundary or a line) takes at least a minute.
                await _server.AdvanceAsync(TimeSpan.FromMinutes(1));
                break;
            case SimAction.CloseField close:
                await UploadAsync(_devices[close.Device % _devices.Count], listFirst: false);
                break;
            case SimAction.BulkUpload bulk:
                await UploadAsync(_devices[bulk.Device % _devices.Count], listFirst: true);
                break;
            case SimAction.Preview preview:
                await _server.ListAsync(preview.Device % _devices.Count);
                await _server.GetAsync(preview.Device % _devices.Count);
                break;
            case SimAction.Open open:
                {
                    var device = _devices[open.Device % _devices.Count];
                    await _server.ListAsync(device.Index);
                    await _server.GetAsync(device.Index);
                    await _server.AdvanceAsync(TimeSpan.FromSeconds(5));
                    Store(device, await _server.GetAsync(device.Index));
                    break;
                }

            case SimAction.DownloadAll all:
                {
                    var device = _devices[all.Device % _devices.Count];
                    await _server.ListAsync(device.Index);
                    await _server.ListAsync(device.Index);
                    Store(device, await _server.GetAsync(device.Index));
                    break;
                }

            case SimAction.Wait wait:
                await _server.AdvanceAsync(TimeSpan.FromSeconds(wait.Seconds));
                break;
        }
    }

    private void Edit(SimDevice device, EditKind kind, int pick)
    {
        if (device.Local is not { } local)
        {
            return;
        }

        var lines = local.LineNames.ToList();
        string? part = null;
        string? value = null;
        switch (kind)
        {
            case EditKind.NewLine:
                // AgOpenGPS names AB lines after their heading, so a new line rarely gets a name that is already used: about
                // one time in ten, a parallel line with the same heading.
                var repeated = _lineNames.Where(name => !lines.Contains(name)).ToList();
                var name = pick == 0 && repeated.Count > 0 ? repeated[0] : NewLineName();
                if (lines.Contains(name))
                {
                    return;
                }

                part = SimState.LinePrefix + name;
                value = NewValue("line");
                break;
            case EditKind.ChangeLine or EditKind.DeleteLine:
                if (lines.Count == 0)
                {
                    return;
                }

                part = SimState.LinePrefix + lines[pick % lines.Count];
                value = kind == EditKind.ChangeLine ? NewValue("line") : null;
                break;
            case EditKind.Boundary:
                part = SimState.Boundary;
                value = NewValue("boundary");
                break;
            case EditKind.Rename:
                part = SimState.Name;
                value = NewValue("field");
                break;
            case EditKind.Reuse:
                var used = _history.Where(pair => pair.Value.Count > 0).OrderBy(pair => pair.Key, StringComparer.Ordinal).ToList();
                if (used.Count == 0)
                {
                    return;
                }

                (part, var values) = used[pick % used.Count];
                value = values[(pick / used.Count) % values.Count];
                break;
        }

        if (value is not null)
        {
            if (!_history.TryGetValue(part!, out var history))
            {
                history = [];
                _history[part!] = history;
            }

            if (!history.Contains(value))
            {
                history.Add(value);
            }
        }

        device.Local = local.With(part!, value);
        device.Dirty.Add(part!);
    }

    /// <summary>A download: the local copy is replaced, unsent edits are lost (client behaviour), and the upload record is deleted.</summary>
    private static void Store(SimDevice device, SimState? downloaded)
    {
        if (downloaded is null)
        {
            return;
        }

        device.Local = downloaded;
        device.Reference = downloaded;
        device.Dirty.Clear();
        device.Record = null;
        device.Snapshots.Add(downloaded);
        foreach (var (part, value) in downloaded.Parts)
        {
            device.Known.Add((part, value));
        }
    }

    private async Task UploadAsync(SimDevice device, bool listFirst)
    {
        if (device.Local is not { } local)
        {
            return;
        }

        if (listFirst)
        {
            await _server.ListAsync(device.Index);
        }

        if (device.Kind == ClientKind.Develop && device.Record is { } record)
        {
            // Change-only requests, compared with the upload record, which knows the boundary and lines but not the name.
            var changes = new List<(string Part, Func<Task<int>> Send)>();
            if (local[SimState.Boundary] != record[SimState.Boundary])
            {
                changes.Add((SimState.Boundary, () => _server.PatchBoundaryAsync(device.Index, local[SimState.Boundary])));
            }

            foreach (var name in local.LineNames)
            {
                var part = SimState.LinePrefix + name;
                if (local[part] != record[part])
                {
                    changes.Add((part, () => _server.PutLineAsync(device.Index, name, local[part]!)));
                }
            }

            foreach (var name in record.LineNames.Where(name => local[SimState.LinePrefix + name] is null))
            {
                changes.Add((SimState.LinePrefix + name, () => _server.DeleteLineAsync(device.Index, name)));
            }

            var fellBack = false;
            foreach (var (part, send) in changes)
            {
                var before = await _server.CurrentAsync();
                var status = await send();
                if (status == 404)
                {
                    fellBack = true;
                    break;
                }

                await CheckAsync(device, before, [part]);
            }

            if (!fellBack)
            {
                device.Record = local.With(SimState.Name, null);
                return;
            }
        }

        // A complete upload: the client reads the field for its public flag, then uploads.
        await _server.GetAsync(device.Index);
        var current = await _server.CurrentAsync();
        await _server.PutAsync(device.Index, local);
        await CheckAsync(device, current, SimState.AllParts(local, device.Reference).ToList());
        if (device.Kind == ClientKind.Develop)
        {
            device.Record = local.With(SimState.Name, null);
        }
    }

    /// <summary>Checks the invariants for the parts a request delivered, and records the device's intentions as delivered.</summary>
    private async Task CheckAsync(SimDevice device, SimState? before, IReadOnlyList<string> sentParts)
    {
        _metrics.Uploads++;
        var after = await _server.CurrentAsync();
        var flagList = await _server.TakeFlagsAsync();
        var flags = flagList.Select(flag => flag.Part).ToHashSet(StringComparer.Ordinal);
        _trace.Add($"step {_step}: {after} | {string.Join(", ", flagList.Select(flag => $"{flag.Kind} {flag.Part}").Order(StringComparer.Ordinal))}");
        _metrics.UploadsWithConflict += flagList.Any(flag => flag.IsConflict) ? 1 : 0;
        _metrics.UploadsWithAttention += flagList.Any(flag => flag.Kind == FlagKind.Attention) ? 1 : 0;
        _metrics.UploadsWithNotice += flagList.Any(flag => flag.Kind == FlagKind.Notice) ? 1 : 0;
        var local = device.Local!;

        // The device's intentions in this request: edited parts whose value differs from its last upload or download.
        var intentions = sentParts
            .Where(part => device.Dirty.Contains(part) && local[part] != device.Reference?[part])
            .ToDictionary(part => part, part => local[part] ?? NewValue("deleted"), StringComparer.Ordinal);

        foreach (var flag in flagList)
        {
            var part = flag.Part;
            if (flag.Kind == FlagKind.Notice)
            {
                _metrics.Notices++;
            }
            else if (flag.IsConflict)
            {
                _metrics.Conflicts++;
            }
            else
            {
                _metrics.AttentionEntries++;
                if (intentions.ContainsKey(part))
                {
                    _metrics.AttentionEntriesWithIntention++;
                }
            }

            var latest = _latestIntention.GetValueOrDefault(part);
            if (intentions.ContainsKey(part) && latest is not null && !device.Knows(part, latest, _intentionOwner))
            {
                switch (flag.Kind)
                {
                    case FlagKind.Conflict:
                        _metrics.NeededConflicts++;
                        break;
                    case FlagKind.Notice:
                        _metrics.NoticesHidingAConflict++;
                        break;
                    default:
                        _metrics.NeededAttentionEntries++;
                        break;
                }
            }
        }

        var overwritesBefore = _metrics.SilentOverwrites;
        foreach (var part in SimState.AllParts(before, after))
        {
            var was = before?[part];
            var now = after?[part];
            if (was == now || !_latestIntention.TryGetValue(part, out var latest) || was != ValueOf(latest))
            {
                continue;
            }

            var ownIntention = intentions.TryGetValue(part, out var intention) && ValueOf(intention) == now;
            if (!flags.Contains(part) && !(ownIntention && device.Knows(part, latest, _intentionOwner)))
            {
                _metrics.SilentOverwrites++;
                _violations.Add(new Violation(_step, "silent overwrite", part, $"device {device.Index} replaced {latest} by {now ?? "nothing"}"));
            }
        }

        _metrics.UploadsWithSilentOverwrite += _metrics.SilentOverwrites > overwritesBefore ? 1 : 0;

        foreach (var (part, intention) in intentions)
        {
            if (after?[part] != ValueOf(intention) && !flags.Contains(part))
            {
                _metrics.SilentIgnores++;
                _violations.Add(new Violation(_step, "silent ignore", part, $"device {device.Index} sent {ValueOf(intention) ?? "a deletion"}, current is {after?[part] ?? "nothing"}"));
            }
        }

        foreach (var (part, intention) in intentions)
        {
            _intentionOwner[intention] = device.Index;
            device.Known.Add((part, ValueOf(intention)));

            // An intention with the same value as the latest one (for example deleting a line that is already deleted) carries
            // no new information: devices that know the latest one know this value.
            if (!_latestIntention.TryGetValue(part, out var latest) || ValueOf(latest) != ValueOf(intention))
            {
                _latestIntention[part] = intention;
            }
        }

        foreach (var part in sentParts)
        {
            device.Dirty.Remove(part);
            device.Reference = (device.Reference ?? SimState.Empty).With(part, local[part]);
        }
    }

    private string NewValue(string kind) => $"{kind}#{_nextValue++}";

    private string NewLineName()
    {
        var name = $"L{_nextLineName++}";
        _lineNames.Add(name);
        return name;
    }

    private static bool IsDeletion(string intention) => intention.StartsWith("deleted#", StringComparison.Ordinal);

    /// <summary>The value an intention gives its part: its own key, or nothing for a deletion.</summary>
    private static string? ValueOf(string intention) => IsDeletion(intention) ? null : intention;

    private sealed class SimDevice(int index, ClientKind kind)
    {
        public int Index { get; } = index;

        public ClientKind Kind { get; } = kind;

        /// <summary>The local copy of the field, or null if the device does not have it.</summary>
        public SimState? Local { get; set; }

        /// <summary>The local copy as it was after the last upload or download, per part.</summary>
        public SimState? Reference { get; set; }

        /// <summary>Parts edited since the last upload or download.</summary>
        public HashSet<string> Dirty { get; } = new(StringComparer.Ordinal);

        /// <summary>The upload record of the develop client, or null if there is none.</summary>
        public SimState? Record { get; set; }

        /// <summary>The values of parts this device had in its local copy, from its own edits or from downloads.</summary>
        public HashSet<(string Part, string? Value)> Known { get; } = [];

        /// <summary>The states the device's local copy had after creating or downloading the field.</summary>
        public List<SimState> Snapshots { get; } = [];

        /// <summary>Whether the device knew the value an intention gave its part, or made the intention itself.</summary>
        public bool Knows(string part, string intention, Dictionary<string, int> owners) =>
            Known.Contains((part, ValueOf(intention)))
            || (ValueOf(intention) is null && Snapshots.Any(snapshot => snapshot[part] is null))
            || (owners.TryGetValue(intention, out var owner) && owner == Index);
    }
}

/// <summary>Random scenarios from a seed, and shrinking of failing ones.</summary>
public static class ScenarioGenerator
{
    public static Scenario Generate(int seed, int steps)
    {
        var random = new Random(seed);
        var devices = Enumerable.Range(0, random.Next(2, 4)).Select(_ => random.Next(2) == 0 ? ClientKind.Release686 : ClientKind.Develop).ToList();
        var actions = new List<SimAction>();
        for (var i = 0; i < steps; i++)
        {
            var device = random.Next(devices.Count);
            var roll = random.Next(100);
            actions.Add(roll switch
            {
                < 35 => new SimAction.Edit(device, (EditKind)random.Next(6), random.Next(10)),
                < 55 => new SimAction.CloseField(device),
                < 60 => new SimAction.BulkUpload(device),
                < 72 => new SimAction.Preview(device),
                < 84 => new SimAction.Open(device),
                < 89 => new SimAction.DownloadAll(device),
                _ => new SimAction.Wait(random.Next(3) switch { 0 => 3, 1 => 40, _ => 600 }),
            });
        }

        return new Scenario(devices, actions);
    }

    /// <summary>Removes steps one at a time as long as the scenario still breaks an invariant.</summary>
    public static Task<Scenario> ShrinkAsync(Scenario scenario, Func<Task<ISimServer>> createServer) =>
        ShrinkAsync(scenario, async candidate =>
        {
            await using var server = await createServer();
            return (await SimulationRunner.RunAsync(server, candidate)).Violations.Count > 0;
        });

    /// <summary>Removes steps one at a time as long as the scenario still fails the given check.</summary>
    public static async Task<Scenario> ShrinkAsync(Scenario scenario, Func<Scenario, Task<bool>> fails)
    {
        var actions = scenario.Actions.ToList();
        var removed = true;
        while (removed)
        {
            removed = false;
            for (var i = actions.Count - 1; i >= 0; i--)
            {
                var candidate = scenario with { Actions = [.. actions.Take(i), .. actions.Skip(i + 1)] };
                if (await fails(candidate))
                {
                    actions.RemoveAt(i);
                    removed = true;
                }
            }
        }

        return scenario with { Actions = actions };
    }
}
