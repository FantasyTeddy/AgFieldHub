namespace AgFieldHub.Host.Tests.Simulation;

/// <summary>How a machine gets the field in the morning.</summary>
public enum DownloadMethod
{
    /// <summary>Download dialog: preview, then Open.</summary>
    Open,

    /// <summary>Download All, with force overwrite.</summary>
    DownloadAll,
}

/// <summary>How a machine uploads.</summary>
public enum UploadHabit
{
    /// <summary>Automatic upload when the field is closed.</summary>
    OnClose,

    /// <summary>The upload dialog at the end of the working day.</summary>
    BulkAtEndOfDay,
}

/// <summary>Relative frequencies of edits while working in the field.</summary>
public sealed record EditMix(int NewLine, int ChangeLine, int DeleteLine, int Boundary, int Rename, int Reuse)
{
    /// <summary>Most work adds AB lines; boundaries and names rarely change.</summary>
    public static EditMix Tractor { get; } = new(NewLine: 50, ChangeLine: 20, DeleteLine: 15, Boundary: 8, Rename: 2, Reuse: 5);

    /// <summary>Preparing fields in the office: boundaries and lines, sometimes imported again from the same file.</summary>
    public static EditMix Office { get; } = new(NewLine: 35, ChangeLine: 20, DeleteLine: 10, Boundary: 20, Rename: 5, Reuse: 10);

    public EditKind Pick(Random random)
    {
        var roll = random.Next(NewLine + ChangeLine + DeleteLine + Boundary + Rename + Reuse);
        foreach (var (kind, weight) in new[]
        {
            (EditKind.NewLine, NewLine), (EditKind.ChangeLine, ChangeLine), (EditKind.DeleteLine, DeleteLine),
            (EditKind.Boundary, Boundary), (EditKind.Rename, Rename), (EditKind.Reuse, Reuse),
        })
        {
            if (roll < weight)
            {
                return kind;
            }

            roll -= weight;
        }

        return EditKind.NewLine;
    }
}

/// <summary>The habits of one machine (one device with its own API key).</summary>
/// <param name="Name">For reports, for example "Tractor 1".</param>
/// <param name="Client">The AgOpenGPS version it runs.</param>
/// <param name="WorkProbability">The chance that it works the field on a given day.</param>
/// <param name="SessionsPerDay">How often it opens and closes the field on a working day.</param>
/// <param name="EditsPerSession">The most edits in one session (at least one).</param>
/// <param name="DownloadProbability">The chance that it downloads the field before working (the first time it always does).</param>
/// <param name="Download">How it downloads.</param>
/// <param name="PreviewProbability">The chance that it looks at the field in the download dialog without opening it.</param>
/// <param name="Upload">How it uploads.</param>
/// <param name="Edits">What it changes.</param>
/// <param name="FromDay">The first day it is used.</param>
/// <param name="UntilDay">The last day it is used.</param>
public sealed record Machine(
    string Name,
    ClientKind Client,
    double WorkProbability,
    int SessionsPerDay,
    int EditsPerSession,
    double DownloadProbability,
    DownloadMethod Download,
    double PreviewProbability,
    UploadHabit Upload,
    EditMix Edits,
    int FromDay = 1,
    int UntilDay = int.MaxValue);

/// <summary>An example farm: its machines and how long it is simulated. The first machine creates the field.</summary>
public sealed record Farm(string Name, string Description, int Days, IReadOnlyList<Machine> Machines)
{
    public override string ToString() => Name;

    public static IReadOnlyList<Farm> All { get; } =
    [
        new(
            "1 One farmer, one tractor",
            "The baseline: one machine never has anything to merge.",
            Days: 30,
            [new Machine("Tractor", ClientKind.Release686, 0.6, 1, 3, 0.0, DownloadMethod.Open, 0.0, UploadHabit.OnClose, EditMix.Tractor)]),
        new(
            "2 Family farm, two tractors, rarely downloading",
            "Both tractors work the same fields with automatic upload and rarely download: the typical stale tractor.",
            Days: 30,
            [
                new Machine("Tractor 1", ClientKind.Release686, 0.5, 1, 3, 0.1, DownloadMethod.Open, 0.05, UploadHabit.OnClose, EditMix.Tractor),
                new Machine("Tractor 2", ClientKind.Release686, 0.5, 1, 3, 0.1, DownloadMethod.Open, 0.05, UploadHabit.OnClose, EditMix.Tractor),
            ]),
        new(
            "3 Disciplined farm",
            "Every machine downloads the field every morning before work.",
            Days: 30,
            [
                new Machine("Tractor 1", ClientKind.Release686, 0.6, 1, 3, 1.0, DownloadMethod.Open, 0.0, UploadHabit.OnClose, EditMix.Tractor),
                new Machine("Tractor 2", ClientKind.Release686, 0.6, 1, 3, 1.0, DownloadMethod.Open, 0.0, UploadHabit.OnClose, EditMix.Tractor),
            ]),
        new(
            "4 Office PC and tractors",
            "Boundaries and lines are prepared on an office PC; the tractors download now and then and mostly add AB lines.",
            Days: 30,
            [
                new Machine("Office PC", ClientKind.Release686, 0.2, 1, 4, 0.2, DownloadMethod.DownloadAll, 0.1, UploadHabit.BulkAtEndOfDay, EditMix.Office),
                new Machine("Tractor 1", ClientKind.Release686, 0.5, 1, 2, 0.3, DownloadMethod.DownloadAll, 0.1, UploadHabit.OnClose, EditMix.Tractor),
                new Machine("Tractor 2", ClientKind.Release686, 0.5, 1, 2, 0.3, DownloadMethod.DownloadAll, 0.1, UploadHabit.OnClose, EditMix.Tractor),
            ]),
        new(
            "5 Mixed versions",
            "One tractor with release 6.8.6, one with the develop behaviour (change-only uploads).",
            Days: 30,
            [
                new Machine("Tractor 6.8.6", ClientKind.Release686, 0.5, 1, 3, 0.2, DownloadMethod.Open, 0.05, UploadHabit.OnClose, EditMix.Tractor),
                new Machine("Tractor develop", ClientKind.Develop, 0.5, 1, 3, 0.2, DownloadMethod.Open, 0.05, UploadHabit.OnClose, EditMix.Tractor),
            ]),
        new(
            "6 New tablet",
            "A tractor's tablet is replaced halfway: the new one gets a new key and downloads everything with Download All.",
            Days: 30,
            [
                new Machine("Tractor 1", ClientKind.Release686, 0.5, 1, 3, 0.1, DownloadMethod.Open, 0.05, UploadHabit.OnClose, EditMix.Tractor),
                new Machine("Tractor 2, old tablet", ClientKind.Release686, 0.5, 1, 3, 0.1, DownloadMethod.Open, 0.05, UploadHabit.OnClose, EditMix.Tractor, UntilDay: 15),
                new Machine("Tractor 2, new tablet", ClientKind.Release686, 0.5, 1, 3, 0.1, DownloadMethod.DownloadAll, 0.05, UploadHabit.OnClose, EditMix.Tractor, FromDay: 16),
            ]),
        new(
            "7 Contractor at peak season",
            "Three machines on one field every day for a week, several sessions a day, with frequent previews and downloads.",
            Days: 7,
            [
                new Machine("Machine 1", ClientKind.Release686, 1.0, 3, 2, 0.5, DownloadMethod.Open, 0.3, UploadHabit.OnClose, EditMix.Tractor),
                new Machine("Machine 2", ClientKind.Release686, 1.0, 3, 2, 0.5, DownloadMethod.Open, 0.3, UploadHabit.OnClose, EditMix.Tractor),
                new Machine("Machine 3", ClientKind.Develop, 1.0, 3, 2, 0.5, DownloadMethod.Open, 0.3, UploadHabit.OnClose, EditMix.Tractor),
            ]),
    ];

    /// <summary>
    /// Simulated days of this farm as a scenario. On each day, the work of the machines is interleaved at random: machines work at
    /// the same time.
    /// </summary>
    public Scenario Generate(int seed)
    {
        var random = new Random(seed);
        var actions = new List<SimAction>();
        var hasCopy = new bool[Machines.Count];
        hasCopy[0] = true;

        for (var day = 1; day <= Days; day++)
        {
            var sessions = new List<Queue<SimAction>>();
            var bulkUploads = new List<SimAction>();
            for (var m = 0; m < Machines.Count; m++)
            {
                var machine = Machines[m];
                if (day < machine.FromDay || day > machine.UntilDay || random.NextDouble() >= machine.WorkProbability)
                {
                    continue;
                }

                // A machine works its sessions one after another; machines work at the same time.
                var session = new Queue<SimAction>();
                for (var s = 0; s < machine.SessionsPerDay; s++)
                {
                    if (random.NextDouble() < machine.PreviewProbability)
                    {
                        session.Enqueue(new SimAction.Preview(m));
                    }

                    if (!hasCopy[m] || (s == 0 && random.NextDouble() < machine.DownloadProbability))
                    {
                        session.Enqueue(machine.Download == DownloadMethod.Open ? new SimAction.Open(m) : new SimAction.DownloadAll(m));
                        hasCopy[m] = true;
                    }

                    var edits = random.Next(1, machine.EditsPerSession + 1);
                    for (var e = 0; e < edits; e++)
                    {
                        session.Enqueue(new SimAction.Edit(m, machine.Edits.Pick(random), random.Next(10)));
                    }

                    if (machine.Upload == UploadHabit.OnClose)
                    {
                        session.Enqueue(new SimAction.CloseField(m));
                    }
                    else if (s == machine.SessionsPerDay - 1)
                    {
                        bulkUploads.Add(new SimAction.BulkUpload(m));
                    }
                }

                sessions.Add(session);
            }

            // Interleave the machines' work of the day, keeping the order of each machine's own steps.
            while (sessions.Count > 0)
            {
                var session = sessions[random.Next(sessions.Count)];
                actions.Add(session.Dequeue());
                actions.Add(new SimAction.Wait(random.Next(60, 1800)));
                if (session.Count == 0)
                {
                    sessions.Remove(session);
                }
            }

            actions.AddRange(bulkUploads);
            actions.Add(new SimAction.Wait(12 * 3600));
        }

        return new Scenario([.. Machines.Select(machine => machine.Client)], actions);
    }
}
