using System.Text.Json;
using System.Text.Json.Serialization;
using AgFieldHub.Core.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class AgFieldHubDbContext(DbContextOptions<AgFieldHubDbContext> options)
    : IdentityDbContext<AgFieldHubUser, IdentityRole<Guid>, Guid>(options)
{
    /// <summary>Enums are written as names, so the stored JSON stays readable and survives reordering.</summary>
    private static readonly JsonSerializerOptions StateJsonOptions = new(JsonSerializerDefaults.General)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public DbSet<Device> Devices => Set<Device>();

    public DbSet<Field> Fields => Set<Field>();

    public DbSet<FieldVersion> Versions => Set<FieldVersion>();

    public DbSet<Original> Originals => Set<Original>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite cannot compare or sort DateTimeOffset values stored as text. All times are stored as UTC ticks.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Device>(device =>
        {
            device.HasKey(d => d.Id);
            device.HasIndex(d => d.KeyHash).IsUnique();
            device.HasOne<AgFieldHubUser>().WithMany().HasForeignKey(d => d.UserId);
        });

        builder.Entity<Field>(field =>
        {
            field.HasKey(f => f.Id);
            field.HasIndex(f => new { f.UserId, f.ExternalId }).IsUnique();
            field.HasOne<AgFieldHubUser>().WithMany().HasForeignKey(f => f.UserId);
            field.ComplexProperty(f => f.Origin);
        });

        builder.Entity<FieldVersion>(version =>
        {
            version.ToTable("Versions");
            version.HasKey(v => v.Id);
            version.HasIndex(v => new { v.FieldId, v.Number }).IsUnique();
            version.HasOne<Field>().WithMany().HasForeignKey(v => v.FieldId);
            version.HasOne<Device>().WithMany().HasForeignKey(v => v.DeviceId).OnDelete(DeleteBehavior.Restrict);
            version.HasOne<Original>().WithMany().HasForeignKey(v => v.OriginalHash).OnDelete(DeleteBehavior.Restrict);
            version.Property(v => v.Kind).HasConversion<string>();

            // The derived state is stored as one JSON document (ADR-0015).
            version.Property(v => v.State).HasConversion(
                state => JsonSerializer.Serialize(state, StateJsonOptions),
                json => JsonSerializer.Deserialize<FieldState>(json, StateJsonOptions)!);
        });

        builder.Entity<Original>(original => original.HasKey(o => o.Hash));
    }
}
