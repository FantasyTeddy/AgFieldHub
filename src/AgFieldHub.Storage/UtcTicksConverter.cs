using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AgFieldHub.Storage;

/// <summary>Stores a point in time as UTC ticks, which SQLite can compare and sort.</summary>
internal sealed class UtcTicksConverter() : ValueConverter<DateTimeOffset, long>(
    value => value.UtcTicks,
    ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
