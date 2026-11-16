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
            var difference = expected.Trace.Zip(actual.Trace).FirstOrDefault(pair => pair.First != pair.Second);
            Assert.Fail($"The server differs from model B.\n{shrunk}\nModel:  {difference.First}\nServer: {difference.Second}");
        }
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
            ("B without leaving out the public-flag read", Seeds, () => Task.FromResult<ISimServer>(new CertainBaseServer(ignorePublicFlagRead: false))),
            ("current server (ADR-0030)", 150, async () => await HttpSimServer.CreateAsync(factory, 3)),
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
