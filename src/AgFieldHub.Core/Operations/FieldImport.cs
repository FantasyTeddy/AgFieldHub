using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Imports fields from a file (IO-07, ADR-0039). The first step reads the file and stores nothing; the second gets the file
/// again, with the areas and names the user chose. An import only creates fields.
/// </summary>
public sealed class FieldImport(
    IFieldStore store,
    IFieldReadStore views,
    FarmWriteLock writeLock,
    TimeProvider time,
    IOriginalFileStore files,
    FormatRegistry formats,
    AreaCache areaCache,
    ImportTurn turn)
{
    /// <summary>The largest file in bytes.</summary>
    public const int MaximumFileSize = 10_000_000;

    /// <summary>
    /// Separate parts smaller than this, in m², are not selected at first: they are usually left over from drawing or cutting shapes.
    /// </summary>
    public const double TinyPart = 50;

    /// <summary>
    /// How many boundaries one boundary is compared with at most, and how many overlapping ones are looked at for a whole file. In
    /// a real file, few boundaries lie on top of each other; many are only constructed input, which would take hours.
    /// </summary>
    private const int MaximumComparisons = 20;

    private const int MaximumCandidates = 5_000_000;

    /// <summary>How many boundaries are compared for a whole file.</summary>
    private const int MaximumComparisonsOfFile = 100_000;

    /// <summary>Reads the file and compares its areas with each other and with the farm's fields.</summary>
    /// <exception cref="ImportFileException">The file cannot be imported.</exception>
    public async Task<ImportPreview> ReadAsync(Guid farmId, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        using var reading = await turn.WaitAsync(cancellationToken);
        var (file, format) = Read(data);
        var areas = file.Areas.Select(area => FieldGeometry.Area(area.Boundary)).ToList();
        var ofFile = IndexOf(file.Areas.Select((area, i) => (area.Boundary, areas[i], i)));

        var existing = await views.ListFieldsAsync(farmId, cancellationToken);
        var existingAreas = areaCache.Get(farmId, existing);
        var ofFarm = IndexOf(existing
            .Where(overview => overview.State.Boundary is { Outer.Count: > 0 })
            .Select(overview => (overview.State.Boundary!, existingAreas[overview.Field.Id], overview)));

        var previews = new List<ImportAreaPreview>();
        var candidates = MaximumCandidates;
        var comparisons = MaximumComparisonsOfFile;
        for (var i = 0; i < file.Areas.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var area = file.Areas[i];
            var sameInFile = candidates <= 0
                ? null
                : Same(ofFile, area.Boundary, areas[i], other => other < i && previews[other].SameAs is null, ref candidates, ref comparisons)
                    .Select(other => (int?)other)
                    .Min();
            var field = candidates <= 0
                ? null
                : Same(ofFarm, area.Boundary, areas[i], _ => true, ref candidates, ref comparisons)
                    .OrderBy(overview => overview.State.Name, StringComparer.CurrentCultureIgnoreCase)
                    .FirstOrDefault();
            previews.Add(new ImportAreaPreview(area, areas[i], area.Parts > 1 && areas[i] < TinyPart, sameInFile, field?.Field));
        }

        return new ImportPreview(format, file, previews);
    }

    /// <summary>Creates a field for each choice, in one step: all of them or none.</summary>
    /// <exception cref="ImportFileException">The file cannot be imported.</exception>
    public async Task<ImportResult> ImportAsync(
        FarmAccess access,
        string fileName,
        ReadOnlyMemory<byte> data,
        IReadOnlyList<ImportChoice> choices,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(choices);
        ImportFile file;
        string format;
        using (await turn.WaitAsync(cancellationToken))
        {
            (file, format) = Read(data);
        }

        var areas = file.Areas.ToDictionary(area => (area.Row, area.Part));
        var chosen = choices
            .Select(choice => (Area: areas.GetValueOrDefault((choice.Row, choice.Part)), Name: ImportedField.CleanName(choice.Name)))
            .ToList();
        if (chosen.Count == 0 || chosen.Any(choice => choice.Area is null || choice.Name is null)
            || chosen.DistinctBy(choice => choice.Area).Count() != chosen.Count
            // AgOpenGPS would put two fields with the same name into the same folder.
            || chosen.DistinctBy(choice => choice.Name, StringComparer.OrdinalIgnoreCase).Count() != chosen.Count)
        {
            return new ImportResult(false, []);
        }

        var hash = ContentHash.Compute(data.Span);
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Member, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);
        var now = time.GetUtcNow();
        if (!await store.OriginalExistsAsync(hash, cancellationToken))
        {
            await files.StoreAsync(hash, data, cancellationToken);
            store.Add(new Original { Hash = hash, Size = data.Length, Format = format });
        }

        var created = new List<Field>();
        foreach (var (area, name) in chosen)
        {
            var state = ImportedField.State(area!, name!);
            var field = new Field
            {
                Id = Guid.CreateVersion7(now),
                FarmId = access.FarmId,
                ExternalId = Guid.NewGuid(),
                CreatedAt = now,
                Name = state.Name,
                Origin = state.Origin,
            };
            var version = new FieldVersion
            {
                Id = Guid.CreateVersion7(now),
                FieldId = field.Id,
                Number = 1,
                CreatedAt = now,
                UserId = access.UserId,
                Connector = FieldUserOperations.WebConnector,
                Kind = VersionKind.Import,
                OriginalHash = hash,
                Import = new ImportSource(fileName, area!.Row, area.Part, name!),
                State = state,
            };
            field.SetCurrent(version);
            store.Add(field);
            store.Add(version);
            created.Add(field);
        }

        store.Add(new Activity
        {
            Id = Guid.CreateVersion7(now),
            FarmId = access.FarmId,
            UserId = access.UserId,
            FieldId = created[0].Id,
            Time = now,
            Kind = ActivityKind.Import,
            VersionId = created[0].CurrentVersionId,
            FieldCount = created.Count,
        });
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ImportResult(true, [.. created.Select(field => field.Id)]);
    }

    private (ImportFile File, string Format) Read(ReadOnlyMemory<byte> data)
    {
        if (data.Length > MaximumFileSize)
        {
            throw new ImportFileException(ImportProblem.TooLarge);
        }

        // There is one format so far. With a second one, the reader has to be chosen by the content of the file.
        var reader = formats.ImportReaders.Single();
        return (reader.Read(data), reader.Format);
    }

    private static STRtree<(Boundary Boundary, double Area, T Item)> IndexOf<T>(IEnumerable<(Boundary Boundary, double Area, T Item)> items)
    {
        var index = new STRtree<(Boundary, double, T)>();
        foreach (var item in items)
        {
            index.Insert(Extent(item.Boundary), item);
        }

        index.Build();
        return index;
    }

    private static List<T> Same<T>(
        STRtree<(Boundary Boundary, double Area, T Item)> index,
        Boundary boundary,
        double area,
        Func<T, bool> isWanted,
        ref int candidates,
        ref int comparisons)
    {
        var overlapping = index.Query(Extent(boundary));
        candidates -= overlapping.Count;
        var similar = overlapping
            // The size and what is wanted first: comparing two boundaries takes much longer.
            .Where(other => Math.Min(other.Area, area) >= FieldGeometry.SameShare * Math.Max(other.Area, area) && isWanted(other.Item))
            .OrderBy(other => Math.Abs(other.Area - area))
            .Take(Math.Min(MaximumComparisons, comparisons))
            .ToList();
        comparisons -= similar.Count;
        return [.. similar
            .Where(other => FieldGeometry.AreSame(other.Boundary, boundary))
            .Select(other => other.Item)];
    }

    private static Envelope Extent(Boundary boundary) => new(
        boundary.Outer.Min(point => point.Longitude),
        boundary.Outer.Max(point => point.Longitude),
        boundary.Outer.Min(point => point.Latitude),
        boundary.Outer.Max(point => point.Latitude));
}

/// <summary>
/// Only one file is read at a time: reading a large one takes much of the memory of a small server. Registered once per application.
/// </summary>
public sealed class ImportTurn : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(1);

    public async Task<IDisposable> WaitAsync(CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        return new Turn(_semaphore);
    }

    public void Dispose() => _semaphore.Dispose();

    private sealed class Turn(SemaphoreSlim semaphore) : IDisposable
    {
        public void Dispose() => semaphore.Release();
    }
}

/// <summary>What a file contains, before anything is imported.</summary>
public sealed record ImportPreview(string Format, ImportFile File, IReadOnlyList<ImportAreaPreview> Areas);

/// <summary>An area of the file.</summary>
/// <param name="Area">The area as read.</param>
/// <param name="Size">Its size in m².</param>
/// <param name="IsTiny">Whether it is a part of a shape smaller than <see cref="FieldImport.TinyPart"/>.</param>
/// <param name="SameAs">The index of an earlier area of the file with the same boundary.</param>
/// <param name="Existing">A field of the farm with the same boundary.</param>
public sealed record ImportAreaPreview(ImportArea Area, double Size, bool IsTiny, int? SameAs, Field? Existing);

/// <summary>An area the user chose, with the name of its field.</summary>
public sealed record ImportChoice(int Row, int Part, string? Name);

/// <param name="Imported">False if the choices do not fit the file; nothing was imported then.</param>
/// <param name="FieldIds">The fields that were created, in the order of the choices.</param>
public sealed record ImportResult(bool Imported, IReadOnlyList<Guid> FieldIds);
