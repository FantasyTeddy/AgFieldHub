namespace AgFieldHub.Host.Tests.Simulation;

/// <summary>The client version a simulated device behaves like (protocol document, sections 5, 6, 7, 11 and 12).</summary>
public enum ClientKind
{
    /// <summary>Release 6.8.6: every upload is a read followed by a complete upload; deleting a field is local only.</summary>
    Release686,

    /// <summary>The develop branch: change-only requests based on the client's upload record; deleting a field deletes it on the server.</summary>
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

    /// <summary>The field origin is moved.</summary>
    Origin,
}

/// <summary>One step of a scenario. Steps that are not possible in the current situation do nothing.</summary>
public abstract record SimAction
{
    public sealed record Edit(int Device, EditKind Kind, int Pick) : SimAction;

    /// <summary>
    /// The field is closed with automatic upload: a 6.8.6 client reads and uploads without requesting the list. With a lost read,
    /// the read does not reach the server (bad reception) and the upload follows anyway.
    /// </summary>
    public sealed record CloseField(int Device, bool LostRead = false) : SimAction;

    /// <summary>The bulk upload dialog: the field list, then the upload.</summary>
    public sealed record BulkUpload(int Device) : SimAction;

    /// <summary>The download dialog shows the field as a preview and is closed.</summary>
    public sealed record Preview(int Device) : SimAction;

    /// <summary>The download dialog shows the field and it is opened: a download.</summary>
    public sealed record Open(int Device) : SimAction;

    /// <summary>Download All with force overwrite: a download without a preview.</summary>
    public sealed record DownloadAll(int Device) : SimAction;

    /// <summary>The user deletes the field folder in AgOpenGPS. The develop client also deletes the field on the server.</summary>
    public sealed record DeleteField(int Device) : SimAction;

    /// <summary>
    /// The user opens another local folder of the field: after a rename, a download is written to a new folder and the old one
    /// stays (protocol document, section 6).
    /// </summary>
    public sealed record SwitchFolder(int Device, int Pick) : SimAction;

    /// <summary>
    /// The field folder of another device is copied to this device (for example by USB), without the server knowing. A known
    /// limitation of ADR-0032; not part of the random scenarios.
    /// </summary>
    public sealed record CopyFolder(int Device, int From) : SimAction;

    /// <summary>
    /// The active folder is renamed, outside AgOpenGPS, back to the first name under which the device uploaded the field. A known
    /// limitation of ADR-0032; not part of the random scenarios.
    /// </summary>
    public sealed record RenameBack(int Device) : SimAction;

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
/// <param name="Trace">After each upload: the current state, the flags and the number of versions and receipts, to compare servers step by step.</param>
public sealed record SimResult(IReadOnlyList<Violation> Violations, SimMetrics Metrics, IReadOnlyList<string> Trace);

/// <summary>
/// Runs a scenario against a server and checks two invariants after every request that writes:
/// <list type="bullet">
/// <item>no silent overwrite: when the current value of a part changes, the device that changed it made that change and knew
/// the intention that produced the previous value, or the part is flagged;</item>
/// <item>no silent ignore: a change a device delivers is current afterwards, or the part is flagged.</item>
/// </list>
/// An intention is an edit on a device that differs from the device's state after its last upload or download. The field as a
/// whole is the part "field": deleting it is an intention, and restoring it by an upload must be flagged.
/// </summary>
public sealed class SimulationRunner
{
    public const string FieldPart = "field";

    private const string Present = "present";

    private readonly List<string> _lineNames = [];
    private readonly ISimServer _server;
    private readonly List<SimDevice> _devices;
    private readonly Dictionary<string, Intention> _intentions = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Part, string? Value), Intention> _provenance = [];
    private readonly Dictionary<string, Intention> _latest = new(StringComparer.Ordinal);
    private readonly List<Violation> _violations = [];
    private readonly SimMetrics _metrics = new();
    private readonly List<string> _trace = [];
    private readonly Dictionary<string, List<string>> _history = new(StringComparer.Ordinal);
    private int _nextLineName;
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
        var state = SimState.Empty
            .With(SimState.Name, NewValue("field"))
            .With(SimState.Origin, NewValue("origin"))
            .With(SimState.Boundary, NewValue("boundary"))
            .With(SimState.LinePrefix + NewLineName(), NewValue("line"));
        var folder = new Folder { Local = state, Reference = null };
        folder.Dirty.UnionWith(state.Parts.Keys);
        foreach (var (part, value) in state.Parts)
        {
            _history[part] = [value];
        }

        device.Folders.Add(folder);
        device.Active = folder;
        await UploadAsync(device, listFirst: false, lostRead: false);
    }

    private async Task ExecuteAsync(SimAction action)
    {
        switch (action)
        {
            case SimAction.Edit edit:
                Edit(Device(edit.Device), edit.Kind, edit.Pick);

                // Editing a field (driving a boundary or a line) takes at least a minute.
                await _server.AdvanceAsync(TimeSpan.FromMinutes(1));
                break;
            case SimAction.CloseField close:
                await UploadAsync(Device(close.Device), listFirst: false, close.LostRead);
                break;
            case SimAction.BulkUpload bulk:
                await UploadAsync(Device(bulk.Device), listFirst: true, lostRead: false);
                break;
            case SimAction.Preview preview:
                await _server.ListAsync(Device(preview.Device).Index);
                await _server.GetAsync(Device(preview.Device).Index);
                break;
            case SimAction.Open open:
                {
                    var device = Device(open.Device);
                    await _server.ListAsync(device.Index);
                    if (await _server.GetAsync(device.Index) is not null)
                    {
                        await _server.AdvanceAsync(TimeSpan.FromSeconds(5));
                        Store(device, await _server.GetAsync(device.Index));
                    }

                    break;
                }

            case SimAction.DownloadAll all:
                {
                    var device = Device(all.Device);
                    await _server.ListAsync(device.Index);
                    await _server.ListAsync(device.Index);
                    if (await _server.CurrentAsync() is not null)
                    {
                        Store(device, await _server.GetAsync(device.Index));
                    }

                    break;
                }

            case SimAction.DeleteField delete:
                await DeleteFieldAsync(Device(delete.Device));
                break;
            case SimAction.SwitchFolder change:
                {
                    var device = Device(change.Device);
                    if (device.Folders.Count > 0)
                    {
                        device.Active = device.Folders[change.Pick % device.Folders.Count];
                    }

                    break;
                }

            case SimAction.CopyFolder copy:
                {
                    var device = Device(copy.Device);
                    if (Device(copy.From).Active is { } source && device != Device(copy.From))
                    {
                        var folder = new Folder { Local = source.Local, Reference = source.Reference, Record = source.Record };
                        folder.Dirty.UnionWith(source.Dirty);
                        device.Folders.Add(folder);
                        device.Active = folder;
                    }

                    break;
                }

            case SimAction.RenameBack back:
                {
                    var device = Device(back.Device);
                    if (device.Active is { } folder && device.UploadedNames.Count > 0)
                    {
                        folder.Local = folder.Local.With(SimState.Name, device.UploadedNames.First());
                        folder.Dirty.Add(SimState.Name);
                    }

                    break;
                }

            case SimAction.Wait wait:
                await _server.AdvanceAsync(TimeSpan.FromSeconds(wait.Seconds));
                break;
        }
    }

    private SimDevice Device(int index) => _devices[index % _devices.Count];

    private void Edit(SimDevice device, EditKind kind, int pick)
    {
        if (device.Active is not { } folder)
        {
            return;
        }

        var local = folder.Local;
        var lines = local.LineNames.ToList();
        string? part = null;
        string? value = null;
        switch (kind)
        {
            case EditKind.NewLine:
                // AgOpenGPS names AB lines after their heading, so a new line rarely gets a name that is already used: about
                // one time in ten each, a parallel line to one of the field's lines, or a name another device used before.
                if (pick == 1 && lines.Count > 0)
                {
                    part = SimState.LinePrefix + lines[^1];
                    value = SimState.JoinLines([.. SimState.Lines(local[part]), NewValue("line")]);
                    break;
                }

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
                {
                    if (lines.Count == 0)
                    {
                        return;
                    }

                    // One line of the name is changed or deleted; the other lines of the name stay.
                    part = SimState.LinePrefix + lines[pick % lines.Count];
                    var keys = SimState.Lines(local[part]).ToList();
                    var index = (pick / lines.Count) % keys.Count;
                    var replacement = kind == EditKind.ChangeLine ? new[] { NewValue("line") } : [];
                    value = SimState.JoinLines([.. keys.Take(index), .. replacement, .. keys.Skip(index + 1)]);
                    break;
                }
            case EditKind.Boundary:
                part = SimState.Boundary;
                value = NewValue("boundary");
                break;
            case EditKind.Rename:
                part = SimState.Name;
                value = NewValue("field");
                break;
            case EditKind.Origin:
                part = SimState.Origin;
                value = NewValue("origin");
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

        // Folder names are unique on a device: a field cannot be renamed to the name of another of its folders. Renaming an old
        // folder back to a name the device uploaded under is a known limitation (ADR-0032), tested separately.
        if (part == SimState.Name
            && (device.Folders.Any(other => other != folder && other.Local[SimState.Name] == value)
                || (device.Folders.Count > 1 && value is not null && device.UploadedNames.Contains(value))))
        {
            return;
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

        folder.Local = local.With(part!, value);
        folder.Dirty.Add(part!);
    }

    /// <summary>
    /// A download: written to the folder named after the field's name on the server, which is created if there is none (an old
    /// folder of a renamed field stays). Unsent edits in that folder are lost (client behaviour), and its upload record is deleted.
    /// </summary>
    private void Store(SimDevice device, SimState? downloaded)
    {
        if (downloaded is null)
        {
            return;
        }

        var folder = device.Folders.FirstOrDefault(f => f.Local[SimState.Name] == downloaded[SimState.Name]);
        if (folder is null)
        {
            folder = new Folder { Local = downloaded };
            device.Folders.Add(folder);
        }

        folder.Local = downloaded;
        folder.Reference = downloaded;
        folder.Dirty.Clear();
        folder.Record = null;
        device.Active = folder;
        device.Snapshots.Add((_step, downloaded));
    }

    private async Task DeleteFieldAsync(SimDevice device)
    {
        if (device.Active is not { } folder)
        {
            return;
        }

        // Older folders of the field stay on the device, but are not used again: several local copies are a known limitation
        // (ADR-0032), tested separately with SwitchFolder.
        device.Folders.Remove(folder);
        device.Active = null;
        if (device.Kind != ClientKind.Develop || await _server.CurrentAsync() is null)
        {
            return;
        }

        var before = await _server.CurrentAsync();
        await _server.DeleteFieldAsync(device.Index);
        await CheckAsync(device, before, new Dictionary<string, string?> { [FieldPart] = null });
    }

    private async Task UploadAsync(SimDevice device, bool listFirst, bool lostRead)
    {
        if (device.Active is not { } folder)
        {
            return;
        }

        var local = folder.Local;
        if (listFirst)
        {
            await _server.ListAsync(device.Index);
        }

        if (device.Kind == ClientKind.Develop && folder.Record is { } record)
        {
            // Change-only requests, compared with the upload record, which knows the boundary and lines but not the name or origin.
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
                    // One hash per name: every line of the name is sent, in a row (ADR-0033).
                    changes.Add((part, () => SendRowAsync(device, name, local[part]!)));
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
                if (await send() == 404)
                {
                    fellBack = true;
                    break;
                }

                await CheckAsync(device, before, Sendable(Intentions(folder, [part]), before));
                folder.Sent([part]);
            }

            if (!fellBack)
            {
                folder.Record = Recorded(local);
                return;
            }
        }

        // A complete upload: the client reads the field for its public flag, then uploads.
        if (!lostRead)
        {
            await _server.GetAsync(device.Index);
        }

        var current = await _server.CurrentAsync();
        await _server.PutAsync(device.Index, local);
        if (local[SimState.Name] is { } uploadedName && !device.UploadedNames.Contains(uploadedName))
        {
            device.UploadedNames.Add(uploadedName);
        }

        var parts = SimState.AllParts(local, folder.Reference).ToList();
        await CheckAsync(device, current, Intentions(folder, parts));
        folder.Sent(parts);
        if (device.Kind == ClientKind.Develop)
        {
            folder.Record = Recorded(local);
        }
    }

    /// <summary>Sends the lines of a name in a row, as the develop client does. 404 if a request answers it.</summary>
    private async Task<int> SendRowAsync(SimDevice device, string name, string lines)
    {
        foreach (var line in SimState.Lines(lines))
        {
            if (await _server.PutLineAsync(device.Index, name, line) == 404)
            {
                return 404;
            }
        }

        return 200;
    }

    /// <summary>
    /// What change-only requests can deliver. The client sends the lines of a name in a row. It cannot remove one of several lines
    /// of a name (known limitation, ADR-0033): if every line it sends is already on the server and none replaces the single line
    /// of the name, the row changes nothing, and the lines on the server stay the intention. Otherwise the intention is the
    /// device's lines, and lines the server keeps besides them must be flagged.
    /// </summary>
    private static Dictionary<string, string?> Sendable(Dictionary<string, string?> intentions, SimState? current) =>
        intentions.ToDictionary(
            pair => pair.Key,
            pair =>
            {
                if (!pair.Key.StartsWith(SimState.LinePrefix, StringComparison.Ordinal) || pair.Value is null)
                {
                    return pair.Value;
                }

                var sent = SimState.Lines(pair.Value);
                var existing = SimState.Lines(current?[pair.Key]);
                var replaces = existing.Count == 1 && sent[0] != existing[0];
                return !replaces && sent.All(existing.Contains) ? current![pair.Key] : pair.Value;
            },
            StringComparer.Ordinal);

    /// <summary>The upload record of the develop client: the boundary and the lines.</summary>
    private static SimState Recorded(SimState local) => local.With(SimState.Name, null).With(SimState.Origin, null);

    /// <summary>The device's intentions among the parts a request sends: edited parts whose value differs from the reference.</summary>
    private static Dictionary<string, string?> Intentions(Folder folder, IReadOnlyList<string> parts) =>
        parts.Where(part => folder.Dirty.Contains(part) && folder.Local[part] != folder.Reference?[part])
            .ToDictionary(part => part, part => folder.Local[part], StringComparer.Ordinal);

    /// <summary>Checks the invariants after a request that writes, and records the device's intentions as delivered.</summary>
    private async Task CheckAsync(SimDevice device, SimState? before, Dictionary<string, string?> delivered)
    {
        _metrics.Uploads++;
        var after = await _server.CurrentAsync();
        var flagList = await _server.TakeFlagsAsync();
        var (versions, receipts) = await _server.CountsAsync();
        var flags = flagList.Select(flag => flag.Part).ToHashSet(StringComparer.Ordinal);
        _trace.Add($"step {_step}: {after?.ToString() ?? "trash"} | {string.Join(", ", flagList.Select(flag => $"{flag.Kind} {flag.Part}").Order(StringComparer.Ordinal))} | versions {versions}, receipts {receipts}");
        _metrics.UploadsWithConflict += flagList.Any(flag => flag.IsConflict) ? 1 : 0;
        _metrics.UploadsWithAttention += flagList.Any(flag => flag.Kind == FlagKind.Attention) ? 1 : 0;
        _metrics.UploadsWithNotice += flagList.Any(flag => flag.Kind == FlagKind.Notice) ? 1 : 0;

        var intentions = delivered.ToDictionary(
            pair => pair.Key,
            pair => new Intention(
                _intentions.Count + 1,
                device.Index,
                pair.Key,
                pair.Value,
                _step,
                [.. SimState.Lines(Value(before, pair.Key)).Except(SimState.Lines(pair.Value))]),
            StringComparer.Ordinal);
        foreach (var intention in intentions.Values)
        {
            _intentions[$"{intention.Id}"] = intention;
        }

        CountFlags(device, flagList, intentions);

        // The field as a whole: present or in the trash. Only its existence is compared while it is in the trash.
        var parts = before is null || after is null ? [FieldPart] : SimState.AllParts(before, after).Append(FieldPart).ToList();
        var overwritesBefore = _metrics.SilentOverwrites;
        foreach (var part in parts)
        {
            var was = Value(before, part);
            var now = Value(after, part);
            if (was == now)
            {
                continue;
            }

            // The intention that produced the previous value, and whether the device replaced it knowingly with its own change.
            if (!_provenance.TryGetValue((part, was), out var origin))
            {
                continue;
            }

            var own = intentions.TryGetValue(part, out var intention) && intention.Value == now;
            if (!flags.Contains(part) && !(own && device.Knows(origin, _step)) && !KeepsAllLines(origin, was, now))
            {
                _metrics.SilentOverwrites++;
                _violations.Add(new Violation(_step, "silent overwrite", part, $"device {device.Index} replaced {origin} by {now ?? "nothing"}"));
            }
        }

        _metrics.UploadsWithSilentOverwrite += _metrics.SilentOverwrites > overwritesBefore ? 1 : 0;

        foreach (var (part, intention) in intentions)
        {
            if (Value(after, part) != intention.Value && !flags.Contains(part))
            {
                _metrics.SilentIgnores++;
                _violations.Add(new Violation(_step, "silent ignore", part, $"device {device.Index} sent {intention.Value ?? "a deletion"}, current is {Value(after, part) ?? "nothing"}"));
            }
        }

        // Only intentions that changed the current value become its provenance; an intention that repeats the current value (for
        // example deleting a line that is already deleted) does not replace the one that produced it.
        foreach (var (part, intention) in intentions)
        {
            device.Sent[(part, intention.Value)] = _step;
            _latest[part] = intention;
            if (Value(after, part) == intention.Value && (Value(before, part) != intention.Value || !_provenance.ContainsKey((part, intention.Value))))
            {
                _provenance[(part, intention.Value)] = intention;
            }
        }
    }

    private void CountFlags(SimDevice device, IReadOnlyList<SimFlag> flagList, Dictionary<string, Intention> intentions)
    {
        foreach (var flag in flagList)
        {
            var part = flag.Part;
            switch (flag.Kind)
            {
                case FlagKind.Notice:
                    _metrics.Notices++;
                    break;
                case FlagKind.Conflict:
                    _metrics.Conflicts++;
                    break;
                default:
                    _metrics.AttentionEntries++;
                    _metrics.AttentionEntriesWithIntention += intentions.ContainsKey(part) ? 1 : 0;
                    break;
            }

            if (intentions.ContainsKey(part) && _latest.TryGetValue(part, out var latest) && !device.Knows(latest, _step))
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
    }

    /// <summary>The value of a part; the part "field" is present unless the field is in the trash.</summary>
    private static string? Value(SimState? state, string part) => part == FieldPart ? (state is null ? null : Present) : state?[part];

    private string NewValue(string kind) => $"{kind}#{_nextValue++}";

    private string NewLineName()
    {
        var name = $"L{_nextLineName++}";
        _lineNames.Add(name);
        return name;
    }

    /// <summary>
    /// Whether a new value of a line part keeps every line of the previous one and adds none that the change which produced the
    /// previous value removed. Parallel lines share a part, so adding a line to a name replaces the part's value, but loses
    /// nothing.
    /// </summary>
    private static bool KeepsAllLines(Intention origin, string? was, string? now)
    {
        if (!origin.Part.StartsWith(SimState.LinePrefix, StringComparison.Ordinal) || was is null || now is null)
        {
            return false;
        }

        var before = SimState.Lines(was);
        var after = SimState.Lines(now);
        return before.All(after.Contains) && !after.Except(before).Any(origin.Removed.Contains);
    }

    /// <summary>
    /// A change a device delivered: the value it gave a part (null for a deletion), and when. For a line part, also the lines it
    /// removed from the current value.
    /// </summary>
    private sealed record Intention(int Id, int Device, string Part, string? Value, int Step, IReadOnlyList<string> Removed)
    {
        public override string ToString() => $"{Part}={Value ?? "deleted"} (device {Device}, step {Step})";
    }

    /// <summary>A local field folder with its own copy and upload record.</summary>
    private sealed class Folder
    {
        public required SimState Local { get; set; }

        /// <summary>The copy as it was after the last upload or download, per part; null before the first.</summary>
        public SimState? Reference { get; set; }

        /// <summary>Parts edited since the last upload or download.</summary>
        public HashSet<string> Dirty { get; } = new(StringComparer.Ordinal);

        /// <summary>The upload record of the develop client, or null if there is none.</summary>
        public SimState? Record { get; set; }

        /// <summary>Records that the parts were sent: they are no longer edits.</summary>
        public void Sent(IEnumerable<string> parts)
        {
            foreach (var part in parts)
            {
                Dirty.Remove(part);
                Reference = (Reference ?? SimState.Empty).With(part, Local[part]);
            }
        }
    }

    private sealed class SimDevice(int index, ClientKind kind)
    {
        public int Index { get; } = index;

        public ClientKind Kind { get; } = kind;

        public List<Folder> Folders { get; } = [];

        /// <summary>The folder the user works with, or null if the device has none.</summary>
        public Folder? Active { get; set; }

        /// <summary>The names under which this device uploaded the field, in order.</summary>
        public List<string> UploadedNames { get; } = [];

        /// <summary>The downloads of this device: when, and what.</summary>
        public List<(int Step, SimState State)> Snapshots { get; } = [];

        /// <summary>The values this device delivered itself, per part, with the step of the last delivery (for diagnostics).</summary>
        public Dictionary<(string Part, string? Value), int> Sent { get; } = [];


        /// <summary>
        /// Whether the device knew an intention: it made it, delivered the same value itself, or downloaded the field after the
        /// intention was delivered and found its value.
        /// A deleted part also counts as known if the device's copy did not have that part before its edits (for example a new
        /// line under a name that another device used before).
        /// </summary>
        public bool Knows(Intention intention, int step)
        {
            // The device made the intention, or delivered the same value itself (for example a line imported from the same file,
            // or its own deletion of the same part): it knows what it replaces, and a later change is its own decision.
            if (intention.Device == Index || Sent.ContainsKey((intention.Part, intention.Value)))
            {
                return true;
            }

            // A present value is known if the device ever had it in a download: it knows the content it replaces. A deletion is
            // only known from a download after it.
            if (Snapshots.Any(snapshot => (intention.Value is not null || snapshot.Step >= intention.Step)
                && Value(snapshot.State, intention.Part) == intention.Value))
            {
                return true;
            }

            // A part the device's copy did not have before its edits is created anew: it cannot bring back what was deleted. A part
            // the copy had and the device changed, while another device deleted it, is not covered here and needs a flag.
            return intention.Value is null && intention.Part != FieldPart && Active is { } active && active.Reference?[intention.Part] is null;
        }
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
                < 35 => new SimAction.Edit(device, (EditKind)random.Next(7), random.Next(10)),
                < 55 => new SimAction.CloseField(device, LostRead: random.Next(10) == 0),
                < 60 => new SimAction.BulkUpload(device),
                < 70 => new SimAction.Preview(device),
                < 80 => new SimAction.Open(device),
                < 84 => new SimAction.DownloadAll(device),
                < 88 => new SimAction.DeleteField(device),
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
