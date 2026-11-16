using System.Globalization;
using System.Text;
using static AgFieldHub.Host.Tests.Simulation.SimAction;

namespace AgFieldHub.Host.Tests.Simulation;

/// <summary>
/// The example farms of <see cref="Farm"/>: many simulated months of each farm must break no invariant, and one short story per
/// farm shows the expected outcome. Set AGFIELDHUB_FARM_REPORT to a file path to write the noise figures per farm.
/// </summary>
public sealed class FarmTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static readonly int Variations =
        int.TryParse(Environment.GetEnvironmentVariable("AGFIELDHUB_FARM_VARIATIONS"), out var value) ? value : 200;

    public static TheoryData<string> FarmNames => new(Farm.All.Select(farm => farm.Name));

    [Theory]
    [MemberData(nameof(FarmNames))]
    public async Task Model_B_breaks_no_invariant_on_the_farm(string name)
    {
        var farm = Farm.All.Single(f => f.Name == name);
        for (var seed = 0; seed < Variations; seed++)
        {
            await using var server = new CertainBaseServer();
            var result = await SimulationRunner.RunAsync(server, farm.Generate(seed));
            Assert.True(result.Violations.Count == 0, $"Seed {seed}: {string.Join("; ", result.Violations)}");
        }
    }

    [Fact]
    public async Task Farm_1_one_tractor_never_gets_a_flag()
    {
        var farm = Farm.All[0];
        for (var seed = 0; seed < Variations; seed++)
        {
            await using var server = new CertainBaseServer();
            var result = await SimulationRunner.RunAsync(server, farm.Generate(seed));
            Assert.Equal(0, result.Metrics.Conflicts + result.Metrics.AttentionEntries);
        }
    }

    [Fact]
    public async Task Story_farm_2_a_stale_tractor_closes_the_field_twice_and_nothing_is_lost()
    {
        // Tractor 2 downloads once. Tractor 1 then adds a line and changes the boundary. Tractor 2 works on its old copy and
        // closes the field twice. Nothing of tractor 1 is lost. Tractor 2 read the current version directly before each upload,
        // which is a possible base (ADR-0032), so the server cannot tell whether it removed the line and restored the old
        // boundary deliberately: each upload gives attention entries for both parts.
        var result = await RunStoryAsync(
            [ClientKind.Release686, ClientKind.Release686],
            new Open(1),
            new Edit(0, EditKind.NewLine, 0),
            new Edit(0, EditKind.Boundary, 0),
            new CloseField(0),
            new Edit(1, EditKind.ChangeLine, 0),
            new CloseField(1),
            new Wait(3600),
            new CloseField(1));

        AssertFlags(result, conflicts: 0, attentionEntries: 4);
    }

    [Fact]
    public async Task Story_farm_3_both_tractors_download_in_the_morning_and_add_lines()
    {
        var result = await RunStoryAsync(
            [ClientKind.Release686, ClientKind.Release686],
            new Open(0),
            new Open(1),
            new Edit(0, EditKind.NewLine, 1),
            new Edit(1, EditKind.NewLine, 2),
            new CloseField(0),
            new CloseField(1));

        // Tractor 2's upload lacks tractor 1's new line, which tractor 2 read directly before: an attention entry.
        AssertFlags(result, conflicts: 0, attentionEntries: 1);
    }

    [Fact]
    public async Task Story_farm_3_two_tractors_create_a_line_of_the_same_name_is_a_notice()
    {
        // AgOpenGPS names AB lines after their heading, so two parallel new lines can have the same name.
        var result = await RunStoryAsync(
            [ClientKind.Release686, ClientKind.Release686],
            new Open(0),
            new Open(1),
            new Edit(0, EditKind.NewLine, 1),
            new Edit(1, EditKind.NewLine, 0),
            new CloseField(0),
            new CloseField(1));

        // Tractor 2 read tractor 1's line directly before its upload, so it may have known it: a notice, not a conflict (ADR-0032).
        AssertFlags(result, conflicts: 0, attentionEntries: 0, notices: 1);
    }

    [Fact]
    public async Task Story_farm_4_a_tractor_with_an_older_upload_and_a_newer_download_gets_an_attention_entry()
    {
        // The known cost of model B. The tractor uploaded the field once, later downloaded the office's new boundary, and then the
        // office changed the boundary again. When the tractor closes the field, its boundary is the downloaded one, which is
        // neither its own last upload nor the current one: it may also be a deliberate change back. The office's boundary stays
        // current, and the user is asked.
        var result = await RunStoryAsync(
            [ClientKind.Release686, ClientKind.Release686],
            new Open(1),
            new CloseField(1),
            new Edit(0, EditKind.Boundary, 0),
            new BulkUpload(0),
            new DownloadAll(1),
            new Edit(0, EditKind.Boundary, 1),
            new BulkUpload(0),
            new Edit(1, EditKind.NewLine, 0),
            new CloseField(1));

        AssertFlags(result, conflicts: 0, attentionEntries: 1);
    }

    [Fact]
    public async Task Story_farm_4_a_tractor_that_only_downloaded_keeps_the_offices_newer_boundary()
    {
        // The tractor's boundary is the downloaded one; the office's newer boundary is kept. The tractor read the newer boundary
        // directly before its upload, so it may have changed the boundary back: an attention entry (ADR-0032).
        var result = await RunStoryAsync(
            [ClientKind.Release686, ClientKind.Release686],
            new DownloadAll(1),
            new Edit(0, EditKind.Boundary, 0),
            new BulkUpload(0),
            new Edit(1, EditKind.NewLine, 0),
            new CloseField(1));

        AssertFlags(result, conflicts: 0, attentionEntries: 1);
    }

    [Fact]
    public async Task Story_farm_5_a_develop_tractor_sends_a_line_after_the_other_tractor_changed_the_boundary()
    {
        var result = await RunStoryAsync(
            [ClientKind.Release686, ClientKind.Develop],
            new Open(1),
            new CloseField(1),
            new Edit(0, EditKind.Boundary, 0),
            new CloseField(0),
            new Edit(1, EditKind.NewLine, 0),
            new CloseField(1));

        AssertFlags(result, conflicts: 0, attentionEntries: 0);
    }

    [Fact]
    public async Task Story_farm_6_a_new_tablet_deletes_a_line_it_downloaded()
    {
        // The new tablet downloads with Download All and deletes a line the other tractor had added. The tablet never uploaded,
        // so its only knowledge is the download: the deletion is certain and is applied without asking.
        var result = await RunStoryAsync(
            [ClientKind.Release686, ClientKind.Release686],
            new Edit(0, EditKind.NewLine, 0),
            new CloseField(0),
            new DownloadAll(1),
            new Edit(1, EditKind.DeleteLine, 1),
            new CloseField(1));

        AssertFlags(result, conflicts: 0, attentionEntries: 0);
    }

    [Fact]
    public async Task Story_farm_7_two_machines_change_the_same_line_on_the_same_day()
    {
        var result = await RunStoryAsync(
            [ClientKind.Release686, ClientKind.Release686, ClientKind.Develop],
            new Open(1),
            new Open(2),
            new CloseField(2),
            new Edit(1, EditKind.ChangeLine, 0),
            new Edit(2, EditKind.ChangeLine, 0),
            new CloseField(1),
            new CloseField(2));

        AssertFlags(result, conflicts: 1, attentionEntries: 0);
    }

    /// <summary>
    /// Compares AgFieldHub with a server that, like AgShare as far as it can be observed from the client, keeps only the latest
    /// upload. Writes a table per farm, per simulated month, to the file in AGFIELDHUB_AGSHARE_COMPARISON.
    /// </summary>
    [Fact]
    public async Task Comparison_with_a_server_that_keeps_only_the_latest_upload()
    {
        var path = Environment.GetEnvironmentVariable("AGFIELDHUB_AGSHARE_COMPARISON");
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var report = new StringBuilder();
        report.AppendLine("| Farm | Uploads per month | Latest upload wins: uploads that silently overwrite another machine's change, per month | AgFieldHub: silent overwrites | AgFieldHub: conflicts per month | AgFieldHub: notices per month | AgFieldHub: attention entries per month |");
        report.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var farm in Farm.All)
        {
            var latest = new SimMetrics { Runs = 0 };
            var agFieldHub = new SimMetrics { Runs = 0 };
            for (var seed = 0; seed < Variations; seed++)
            {
                await using var latestServer = new LatestWinsServer();
                latest.Add((await SimulationRunner.RunAsync(latestServer, farm.Generate(seed))).Metrics);
                await using var model = new CertainBaseServer();
                agFieldHub.Add((await SimulationRunner.RunAsync(model, farm.Generate(seed))).Metrics);
            }

            // Farm 7 is simulated for a week; the other farms for a month.
            var monthsPerRun = farm.Days / 30.0;
            string PerMonth(int count) => (count / (agFieldHub.Runs * monthsPerRun)).ToString("0.0", CultureInfo.InvariantCulture);
            report.AppendLine(CultureInfo.InvariantCulture,
                $"| {farm.Name} | {PerMonth(agFieldHub.Uploads)} | {PerMonth(latest.UploadsWithSilentOverwrite)} | {agFieldHub.SilentOverwrites + agFieldHub.SilentIgnores} | {PerMonth(agFieldHub.UploadsWithConflict)} | {PerMonth(agFieldHub.UploadsWithNotice)} | {PerMonth(agFieldHub.UploadsWithAttention)} |");
        }

        await File.WriteAllTextAsync(path, report.ToString(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Report()
    {
        var path = Environment.GetEnvironmentVariable("AGFIELDHUB_FARM_REPORT");
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var report = new StringBuilder();
        report.AppendLine("| Farm | Server | Runs | Uploads | Silent overwrites | Silent ignores | Conflicts per 100 uploads (needed) | Attention entries per 100 uploads (device had changed it) | Uploads with a conflict | Uploads with a notice | Notices hiding a real conflict | Uploads with an attention entry |");
        report.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var farm in Farm.All)
        {
            var servers = new (string Name, int Runs, Func<Task<ISimServer>> Create)[]
            {
                ("B", Variations, () => Task.FromResult<ISimServer>(new CertainBaseServer())),
                ("A", Variations, () => Task.FromResult<ISimServer>(new LatestWinsServer())),
                ("current", Math.Max(1, Variations / 20), async () => await HttpSimServer.CreateAsync(factory, farm.Machines.Count)),
            };

            foreach (var (name, runs, create) in servers)
            {
                var total = new SimMetrics();
                for (var seed = 0; seed < runs; seed++)
                {
                    await using var server = await create();
                    total.Add((await SimulationRunner.RunAsync(server, farm.Generate(seed))).Metrics);
                }

                report.AppendLine(CultureInfo.InvariantCulture,
                    $"| {farm.Name} | {name} | {runs} | {total.Uploads} | {total.SilentOverwrites} | {total.SilentIgnores} | {Rate(total.Conflicts, total.Uploads)} ({Rate(total.NeededConflicts, total.Uploads)}) | {Rate(total.AttentionEntries, total.Uploads)} ({Rate(total.AttentionEntriesWithIntention, total.Uploads)}) | {Rate(total.UploadsWithConflict, total.Uploads)} % | {Rate(total.UploadsWithNotice, total.Uploads)} % | {total.NoticesHidingAConflict} of {total.Notices} | {Rate(total.UploadsWithAttention, total.Uploads)} % |");
            }
        }

        await File.WriteAllTextAsync(path, report.ToString(), TestContext.Current.CancellationToken);
    }

    private static string Rate(int count, int uploads) =>
        uploads == 0 ? "-" : (100.0 * count / uploads).ToString("0.0", CultureInfo.InvariantCulture);

    private static async Task<SimResult> RunStoryAsync(ClientKind[] devices, params SimAction[] actions)
    {
        await using var server = new CertainBaseServer();
        var result = await SimulationRunner.RunAsync(server, new Scenario(devices, actions));
        Assert.True(result.Violations.Count == 0, string.Join("; ", result.Violations));
        return result;
    }

    private static void AssertFlags(SimResult result, int conflicts, int attentionEntries, int notices = 0)
    {
        Assert.Equal(conflicts, result.Metrics.Conflicts);
        Assert.Equal(attentionEntries, result.Metrics.AttentionEntries);
        Assert.Equal(notices, result.Metrics.Notices);
    }
}
