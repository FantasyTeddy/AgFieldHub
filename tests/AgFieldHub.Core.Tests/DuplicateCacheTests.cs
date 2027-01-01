using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Testing;

namespace AgFieldHub.Core.Tests;

/// <summary>The search for possible duplicates compares only what can have changed (NFR-03).</summary>
[Requirement("VER-07")]
public sealed class DuplicateCacheTests
{
    private readonly Guid _farm = Guid.NewGuid();
    private readonly DuplicateCache _cache = new();

    /// <summary>Fields are changed, added and removed; the result is always the same as that of comparing each with all others.</summary>
    [Fact]
    public async Task The_result_is_that_of_comparing_all_fields()
    {
        var random = new Random(3);
        var fields = Enumerable.Range(0, 40).Select(_ => RandomField(random)).ToList();
        var found = 0;
        for (var round = 0; round < 60; round++)
        {
            for (var change = random.Next(4); change > 0; change--)
            {
                var at = random.Next(fields.Count);
                switch (random.Next(3))
                {
                    case 0:
                        fields[at] = RandomField(random, fields[at].Field.Id);
                        break;
                    case 1:
                        fields.Insert(at, RandomField(random));
                        break;
                    default:
                        fields.RemoveAt(at);
                        break;
                }
            }

            var result = await GetAsync(fields);

            Assert.Equal(CompareAll(fields), result.Pairs);
            Assert.Equal(fields.ToDictionary(field => field.Field.Id, field => DuplicateFingerprint.Of(field.State)), result.Fingerprints);
            found += result.Pairs.Count;
        }

        Assert.InRange(found, 100, 100_000);
    }

    /// <summary>A whole region can be imported. Its fields all touch their neighbours.</summary>
    [Fact]
    public void One_changed_field_of_many_is_compared_with_its_neighbours_only()
    {
        // Allocated memory does not depend on how busy the computer is.
        static long AllocatedBy(Action calculation)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            calculation();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        var fields = Enumerable.Range(0, 900).Select(i => Overview(Guid.NewGuid(), $"{i}", i % 30 * 100, i / 30 * 100, 100)).ToList();
        PossibleDuplicates? result = null;
        var all = AllocatedBy(() => result = GetAsync(fields).GetAwaiter().GetResult());
        Assert.Empty(result!.Pairs);

        fields[450] = Overview(fields[450].Field.Id, "changed", 50, 1500, 100);
        var one = AllocatedBy(() => result = GetAsync(fields).GetAwaiter().GetResult());

        Assert.Single(result.Pairs);
        Assert.True(one < all / 10, $"{one} bytes instead of {all}.");
    }

    private Task<PossibleDuplicates> GetAsync(List<FieldOverview> fields) =>
        _cache.GetAsync(
            _farm,
            [.. fields.Select(field => new FieldStamp(field.Field.Id, field.State.Name, field.Field.CurrentVersionId))],
            () => Task.FromResult<IReadOnlyList<FieldOverview>>([.. fields]));

    private static List<(Guid, Guid)> CompareAll(List<FieldOverview> fields) =>
        [.. from i in Enumerable.Range(0, fields.Count)
            from j in Enumerable.Range(i + 1, fields.Count - i - 1)
            let a = fields[i]
            let b = fields[j]
            where string.Equals(a.State.Name.Trim(), b.State.Name.Trim(), StringComparison.OrdinalIgnoreCase)
                || (a.State.Boundary is { } first && b.State.Boundary is { } second && FieldGeometry.Overlap(first, second))
            select a.Field.Id.CompareTo(b.Field.Id) < 0 ? (a.Field.Id, b.Field.Id) : (b.Field.Id, a.Field.Id)];

    private FieldOverview RandomField(Random random, Guid? id = null)
    {
        var name = random.Next(4) == 0 ? new[] { "Hill", " hill", "Mill" }[random.Next(3)] : $"{Guid.NewGuid()}";
        return Overview(id ?? Guid.NewGuid(), name, random.Next(1000), random.Next(1000), random.Next(5) == 0 ? null : 100);
    }

    private FieldOverview Overview(Guid id, string name, double east, double north, double? size)
    {
        var origin = Geo.At(0, 0);
        var boundary = size is { } side
            ? new Boundary([Geo.At(east, north), Geo.At(east + side, north), Geo.At(east + side, north + side), Geo.At(east, north + side)], [])
            : null;
        return new FieldOverview(
            new Field
            {
                Id = id,
                FarmId = _farm,
                ExternalId = id,
                CreatedAt = DateTimeOffset.UnixEpoch,
                CurrentVersionId = Guid.NewGuid(),
                Name = name,
                Origin = origin,
            },
            new FieldState(name, origin, boundary, []),
            DateTimeOffset.UnixEpoch,
            OpenConflicts: 0);
    }
}
