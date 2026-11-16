using System.Globalization;
using System.Text;

namespace AgFieldHub.Host.Tests.Simulation;

/// <summary>
/// Random scenarios of several devices that behave like AgOpenGPS 6.8.6 and the develop branch, checked against the invariants
/// of <see cref="SimulationRunner"/>. Set the environment variable AGFIELDHUB_SIMULATION_REPORT to a file path to write a
/// comparison of the models and the real server.
/// </summary>
public sealed class SimulationTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    /// <summary>Steps per scenario; AGFIELDHUB_SIMULATION_STEPS overrides it for longer runs.</summary>
    private static readonly int Steps = Setting("AGFIELDHUB_SIMULATION_STEPS", 40);

    /// <summary>Scenarios per model; AGFIELDHUB_SIMULATION_SEEDS overrides it for longer runs.</summary>
    private static readonly int Seeds = Setting("AGFIELDHUB_SIMULATION_SEEDS", 2000);

    [Fact]
    public async Task Model_B_breaks_no_invariant()
    {
        var failure = await FindFailureAsync(() => Task.FromResult<ISimServer>(new CertainBaseServer()), Seeds);

        Assert.True(failure is null, failure);
    }

    /// <summary>
    /// Inferring a download from values in the upload relies on values being unique. A name typed again, or a boundary imported
    /// again from the same file, breaks that, and the simulation must find it.
    /// </summary>
    [Fact]
    public async Task The_invariants_detect_a_model_that_relies_on_unique_values()
    {
        var failure = await FindFailureAsync(() => Task.FromResult<ISimServer>(new CertainBaseServer(useDownloadEvidence: true)), Seeds);

        Assert.NotNull(failure);
    }

    /// <summary>
    /// The real server, called over HTTP, gives the same current version and the same flags as model B after every upload, in
    /// random scenarios and on the example farms.
    /// </summary>
    [Fact]
    [AgFieldHub.Testing.Requirement("CON-01")]
    [AgFieldHub.Testing.Requirement("CON-02")]
    [AgFieldHub.Testing.Requirement("CON-06")]
    public async Task The_server_behaves_like_model_B()
    {
        var scenarios = Enumerable.Range(0, Math.Max(1, Seeds / 20)).Select(seed => ScenarioGenerator.Generate(seed, Steps))
            .Concat(Farm.All.SelectMany(farm => Enumerable.Range(0, 3).Select(farm.Generate)));
        foreach (var scenario in scenarios)
        {
            await using var model = new CertainBaseServer();
            await using var server = await HttpSimServer.CreateAsync(factory, scenario.Devices.Count);
            var expected = await SimulationRunner.RunAsync(model, scenario);
            var actual = await SimulationRunner.RunAsync(server, scenario);

            if (expected.Trace.SequenceEqual(actual.Trace))
            {
                Assert.Empty(actual.Violations);
                continue;
            }

            var shrunk = await ScenarioGenerator.ShrinkAsync(scenario, async candidate =>
            {
                await using var shrunkModel = new CertainBaseServer();
                await using var shrunkServer = await HttpSimServer.CreateAsync(factory, candidate.Devices.Count);
                return !(await SimulationRunner.RunAsync(shrunkModel, candidate)).Trace
                    .SequenceEqual((await SimulationRunner.RunAsync(shrunkServer, candidate)).Trace);
            });
            await using var finalModel = new CertainBaseServer();
            await using var finalServer = await HttpSimServer.CreateAsync(factory, shrunk.Devices.Count);
            expected = await SimulationRunner.RunAsync(finalModel, shrunk);
            actual = await SimulationRunner.RunAsync(finalServer, shrunk);
            // The first step that differs; one trace can also end before the other.
            var index = Enumerable.Range(0, Math.Max(expected.Trace.Count, actual.Trace.Count))
                .First(i => expected.Trace.ElementAtOrDefault(i) != actual.Trace.ElementAtOrDefault(i));
            Assert.Fail($"The server differs from model B.\n{shrunk}\n" +
                $"Model:  {expected.Trace.ElementAtOrDefault(index) ?? "(no step)"}\n" +
                $"Server: {actual.Trace.ElementAtOrDefault(index) ?? "(no step)"}");
        }
    }

    /// <summary>Known limitation of ADR-0032: a field folder copied by USB to a device that never uploaded or downloaded it.</summary>
    [Fact]
    public async Task The_known_limitation_of_a_copied_folder_is_found()
    {
        await using var server = new CertainBaseServer();
        var result = await SimulationRunner.RunAsync(server, new Scenario(
            [ClientKind.Release686, ClientKind.Release686, ClientKind.Release686],
            [
                new SimAction.Open(1),
                new SimAction.CopyFolder(2, From: 1),
                new SimAction.Edit(0, EditKind.Boundary, 0),
                new SimAction.CloseField(0),
                new SimAction.CloseField(2),
            ]));

        Assert.Contains(result.Violations, violation => violation.Kind == "silent overwrite" && violation.Part == SimState.Boundary);
    }

    /// <summary>Known limitation of ADR-0032: an old folder renamed back to a name the device uploaded under.</summary>
    [Fact]
    public async Task The_known_limitation_of_an_old_folder_renamed_back_is_found()
    {
        // Device 1 renames the field and adds a line; device 0 downloads and uploads that version from a second folder, renames
        // that folder locally, and downloads and uploads the next version (without the line) from a third. It then renames the
        // second folder back to the field's first name and uploads from it: the line comes back.
        await using var server = new CertainBaseServer();
        var scenario = new Scenario(
            [ClientKind.Release686, ClientKind.Release686],
            [
                new SimAction.Open(1),
                new SimAction.Edit(1, EditKind.NewLine, 1),
                new SimAction.Edit(1, EditKind.Rename, 0),
                new SimAction.CloseField(1),
                new SimAction.Open(0),
                new SimAction.CloseField(0),
                new SimAction.Edit(1, EditKind.DeleteLine, 1),
                new SimAction.CloseField(1),
                new SimAction.Edit(0, EditKind.Rename, 0),
                new SimAction.DownloadAll(0),
                new SimAction.CloseField(0),
                new SimAction.SwitchFolder(0, 1),
                new SimAction.RenameBack(0),
                new SimAction.CloseField(0),
            ]);

        var result = await SimulationRunner.RunAsync(server, scenario);

        Assert.Contains(result.Violations, violation => violation.Kind == "silent overwrite");
    }

    [Fact]
    public async Task The_invariants_detect_a_server_that_lets_the_latest_upload_win()
    {
        var failure = await FindFailureAsync(() => Task.FromResult<ISimServer>(new LatestWinsServer()), seeds: 200);

        Assert.NotNull(failure);
    }

    [Fact]
    public async Task Report()
    {
        var path = Environment.GetEnvironmentVariable("AGFIELDHUB_SIMULATION_REPORT");
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var report = new StringBuilder();
        report.AppendLine("| Server | Scenarios | Uploads | Silent overwrites | Silent ignores | Conflicts (needed) | Attention entries (needed / device had changed the part) | Scenarios with a violation |");
        report.AppendLine("|---|---|---|---|---|---|---|---|");
        var servers = new (string Name, int Seeds, Func<Task<ISimServer>> Create)[]
        {
            ("A: latest upload wins", Seeds, () => Task.FromResult<ISimServer>(new LatestWinsServer())),
            ("B: certain base + attention", Seeds, () => Task.FromResult<ISimServer>(new CertainBaseServer())),
            ("B with download evidence", Seeds, () => Task.FromResult<ISimServer>(new CertainBaseServer(useDownloadEvidence: true))),
            ("B leaving out the public-flag read (ADR-0031)", Seeds, () => Task.FromResult<ISimServer>(new CertainBaseServer(leaveOutPublicFlagRead: true))),
            ("server (HTTP)", 150, async () => await HttpSimServer.CreateAsync(factory, 3)),
        };

        var examples = new StringBuilder();
        foreach (var (name, seeds, create) in servers)
        {
            var total = new SimMetrics();
            var failing = 0;
            Scenario? firstFailure = null;
            for (var seed = 0; seed < seeds; seed++)
            {
                var scenario = ScenarioGenerator.Generate(seed, Steps);
                await using var server = await create();
                var result = await SimulationRunner.RunAsync(server, scenario);
                total.Add(result.Metrics);
                if (result.Violations.Count > 0)
                {
                    failing++;
                    firstFailure ??= scenario;
                }
            }

            report.AppendLine(CultureInfo.InvariantCulture, $"| {name} | {seeds} | {total.Uploads} | {total.SilentOverwrites} | {total.SilentIgnores} | {total.Conflicts} ({total.NeededConflicts}) | {total.AttentionEntries} ({total.NeededAttentionEntries} / {total.AttentionEntriesWithIntention}) | {failing} |");
            if (firstFailure is not null)
            {
                var shrunk = await ScenarioGenerator.ShrinkAsync(firstFailure, create);
                await using var server = await create();
                var result = await SimulationRunner.RunAsync(server, shrunk);
                examples.AppendLine(CultureInfo.InvariantCulture, $"\n### Smallest counterexample: {name}\n\n```\n{shrunk}\n{string.Join("\n", result.Violations)}\n```");
            }
        }

        await File.WriteAllTextAsync(path, report.ToString() + examples, TestContext.Current.CancellationToken);
    }

    private static int Setting(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out var value) ? value : fallback;

    /// <summary>Runs scenarios until one breaks an invariant, and describes its shrunk form; null if none does.</summary>
    private static async Task<string?> FindFailureAsync(Func<Task<ISimServer>> create, int seeds)
    {
        for (var seed = 0; seed < seeds; seed++)
        {
            var scenario = ScenarioGenerator.Generate(seed, Steps);
            await using var server = await create();
            if ((await SimulationRunner.RunAsync(server, scenario)).Violations.Count == 0)
            {
                continue;
            }

            var shrunk = await ScenarioGenerator.ShrinkAsync(scenario, create);
            await using var shrunkServer = await create();
            var result = await SimulationRunner.RunAsync(shrunkServer, shrunk);
            return $"Seed {seed}, shrunk:\n{shrunk}\n{string.Join("\n", result.Violations)}";
        }

        return null;
    }
}
