using System.Text.Json;
using System.Text.Json.Serialization;
using AgFieldHub.Core.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AgFieldHub.Storage;

public sealed class AgFieldHubDbContext(DbContextOptions<AgFieldHubDbContext> options)
    : IdentityDbContext<AgFieldHubUser, IdentityRole<Guid>, Guid>(options)
{
    /// <summary>Enums are written as names, so the stored JSON stays readable and survives reordering.</summary>
    private static readonly JsonSerializerOptions StateJsonOptions = new(JsonSerializerDefaults.General)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public DbSet<Farm> Farms => Set<Farm>();

    public DbSet<FarmMember> FarmMembers => Set<FarmMember>();

    public DbSet<Device> Devices => Set<Device>();

    public DbSet<Field> Fields => Set<Field>();

    public DbSet<FieldVersion> Versions => Set<FieldVersion>();

    public DbSet<Original> Originals => Set<Original>();

    public DbSet<DeviceBase> DeviceBases => Set<DeviceBase>();

    public DbSet<Conflict> Conflicts => Set<Conflict>();

    public DbSet<Activity> Activities => Set<Activity>();

    public DbSet<Receipt> Receipts => Set<Receipt>();

    public DbSet<DismissedDuplicate> DismissedDuplicates => Set<DismissedDuplicate>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<FarmInvitation> FarmInvitations => Set<FarmInvitation>();

    public DbSet<ServerSettings> ServerSettings => Set<ServerSettings>();

    public DbSet<SiteText> SiteTexts => Set<SiteText>();

    private static readonly ValueComparer<IReadOnlyList<string>?> ListComparer = new(
        (first, second) => first == null ? second == null : second != null && first.SequenceEqual(second),
        list => list == null ? 0 : list.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
        list => list == null ? null : list.ToList());

    private static ValueConverter<T, string> Json<T>() =>
        new(value => JsonSerializer.Serialize(value, StateJsonOptions), json => JsonSerializer.Deserialize<T>(json, StateJsonOptions)!);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite cannot compare or sort DateTimeOffset values stored as text. All times are stored as UTC ticks.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AgFieldHubUser>(user =>
        {
            user.Property(u => u.Language).HasMaxLength(16);
            user.Property(u => u.UnitSystem).HasConversion<string>().HasMaxLength(16);
            user.Property(u => u.ColorScheme).HasConversion<string>().HasMaxLength(16);
        });

        builder.Entity<ServerSettings>(settings =>
        {
            settings.HasKey(s => s.Id);
            settings.Property(s => s.Id).ValueGeneratedNever();
            settings.Property(s => s.ServerLanguage).HasMaxLength(16);
            settings.Property(s => s.SmtpSecurity).HasConversion<string>().HasMaxLength(16);
        });

        builder.Entity<SiteText>(text =>
        {
            text.HasKey(t => new { t.Kind, t.Language });
            text.Property(t => t.Kind).HasConversion<string>().HasMaxLength(16);
            text.Property(t => t.Language).HasMaxLength(16);
        });

        builder.Entity<Invitation>(invitation =>
        {
            invitation.HasKey(i => i.Id);
            invitation.Property(i => i.Email).HasMaxLength(256);
            invitation.HasIndex(i => i.TokenHash).IsUnique();

            // One invitation per address, regardless of letter case: the column is the address in upper case, as Identity
            // stores its normalised addresses.
            invitation.Property(i => i.NormalizedEmail).HasMaxLength(256);
            invitation.HasIndex(i => i.NormalizedEmail).IsUnique();
            // An invitation outlives the admin who made it (ACC-09).
            invitation.HasOne<AgFieldHubUser>().WithMany().HasForeignKey(i => i.CreatedBy).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Session>(session =>
        {
            session.HasKey(s => s.Id);
            session.HasIndex(s => s.UserId);
            session.HasOne<AgFieldHubUser>().WithMany().HasForeignKey(s => s.UserId);
        });

        builder.Entity<Farm>(farm => farm.HasKey(f => f.Id));

        builder.Entity<FarmMember>(member =>
        {
            member.HasKey(m => new { m.FarmId, m.UserId });
            member.HasIndex(m => m.UserId);
            member.HasOne<Farm>().WithMany().HasForeignKey(m => m.FarmId);
            member.HasOne<AgFieldHubUser>().WithMany().HasForeignKey(m => m.UserId);
            member.Property(m => m.Role).HasConversion<string>().HasMaxLength(16);
        });

        builder.Entity<FarmInvitation>(invitation =>
        {
            invitation.HasKey(i => i.Id);
            invitation.Property(i => i.Email).HasMaxLength(256);
            invitation.Property(i => i.NormalizedEmail).HasMaxLength(256);
            invitation.HasIndex(i => i.TokenHash).IsUnique();
            invitation.HasIndex(i => new { i.FarmId, i.NormalizedEmail }).IsUnique();
            invitation.HasOne<Farm>().WithMany().HasForeignKey(i => i.FarmId);
            invitation.HasOne<AgFieldHubUser>().WithMany().HasForeignKey(i => i.CreatedBy).OnDelete(DeleteBehavior.Cascade);
            invitation.Property(i => i.Role).HasConversion<string>().HasMaxLength(16);
        });

        builder.Entity<Device>(device =>
        {
            device.HasKey(d => d.Id);
            device.HasIndex(d => d.KeyHash).IsUnique();
            device.HasOne<Farm>().WithMany().HasForeignKey(d => d.FarmId);
        });

        builder.Entity<Field>(field =>
        {
            field.HasKey(f => f.Id);
            field.HasIndex(f => new { f.FarmId, f.ExternalId }).IsUnique();
            field.HasOne<Farm>().WithMany().HasForeignKey(f => f.FarmId);
            field.ComplexProperty(f => f.Origin);

            // TrashedByDeviceId has no foreign key: adding one to an existing SQLite table rebuilds the table outside the
            // migration's transaction. The deleting device is also recorded, with a foreign key, in the activity log.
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

            version.Property(v => v.ResolutionChoices).HasConversion(
                Json<IReadOnlyList<ResolutionChoice>?>(),
                new ValueComparer<IReadOnlyList<ResolutionChoice>?>(
                    (first, second) => first == null ? second == null : second != null && first.SequenceEqual(second),
                    choices => choices == null ? 0 : choices.Aggregate(0, (hash, choice) => HashCode.Combine(hash, choice)),
                    choices => choices == null ? null : choices.ToList()));

            // UserId, RestoredVersionId and ResolvedConflictId have no foreign keys: adding one to an existing SQLite table rebuilds the table
            // outside the migration's transaction (as for Field.TrashedByDeviceId).

            // The derived state is stored as one JSON document (ADR-0015).
            version.Property(v => v.State).HasConversion(
                state => JsonSerializer.Serialize(state, StateJsonOptions),
                json => JsonSerializer.Deserialize<FieldState>(json, StateJsonOptions)!);
            version.Property(v => v.TakenParts).HasConversion(Json<IReadOnlyList<string>?>(), ListComparer);
            version.Property(v => v.Change).HasConversion(
                change => change == null ? null : JsonSerializer.Serialize(change, StateJsonOptions),
                json => json == null ? null : JsonSerializer.Deserialize<RecordedChange>(json, StateJsonOptions));
            version.Property(v => v.Import).HasConversion(
                import => import == null ? null : JsonSerializer.Serialize(import, StateJsonOptions),
                json => json == null ? null : JsonSerializer.Deserialize<ImportSource>(json, StateJsonOptions));
        });

        builder.Entity<DeviceBase>(deviceBase =>
        {
            deviceBase.HasKey(b => new { b.DeviceId, b.FieldId });
            deviceBase.HasOne<Device>().WithMany().HasForeignKey(b => b.DeviceId);
            deviceBase.HasOne<Field>().WithMany().HasForeignKey(b => b.FieldId);
            deviceBase.Property(b => b.SentStates).HasConversion(
                Json<IReadOnlyList<FieldState>>(),
                new ValueComparer<IReadOnlyList<FieldState>>(
                    (first, second) => JsonSerializer.Serialize(first, StateJsonOptions) == JsonSerializer.Serialize(second, StateJsonOptions),
                    states => states.Count,
                    states => states.ToList()));
            deviceBase.Property(b => b.ReadVersions).HasConversion(
                Json<IReadOnlyDictionary<Guid, int>>(),
                new ValueComparer<IReadOnlyDictionary<Guid, int>>(
                    (first, second) => first!.Count == second!.Count && first.All(pair => second.Contains(pair)),
                    reads => reads.Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value)),
                    reads => reads.ToDictionary(pair => pair.Key, pair => pair.Value)));

            // In a table of its own: SQLite writes a changed row as a whole, and the states are large. Each read of a field would
            // otherwise write about 100 KB to note a few bytes, which an SD card cannot keep up with (NFR-03).
            deviceBase.SplitToTable("DeviceReads", reads => reads.Property(b => b.ReadVersions));
        });

        builder.Entity<Conflict>(conflict =>
        {
            conflict.HasKey(c => c.Id);
            conflict.HasIndex(c => c.FieldId);
            conflict.HasOne<Field>().WithMany().HasForeignKey(c => c.FieldId);
            conflict.HasOne<FieldVersion>().WithMany().HasForeignKey(c => c.VersionId).OnDelete(DeleteBehavior.Restrict);
            conflict.HasOne<FieldVersion>().WithMany().HasForeignKey(c => c.OtherVersionId).OnDelete(DeleteBehavior.Restrict);
            conflict.HasOne<Receipt>().WithMany().HasForeignKey(c => c.ReceiptId).OnDelete(DeleteBehavior.Restrict);
            conflict.HasOne<FieldVersion>().WithMany().HasForeignKey(c => c.ResolutionVersionId).OnDelete(DeleteBehavior.Restrict);
            conflict.Property(c => c.Parts).HasConversion(Json<IReadOnlyList<string>>(), ListComparer!);
        });

        builder.Entity<Receipt>(receipt =>
        {
            receipt.HasKey(r => r.Id);
            receipt.HasIndex(r => new { r.FieldId, r.ReceivedAt });
            receipt.HasIndex(r => new { r.FieldId, r.HasOpenEntries });
            receipt.HasOne<Field>().WithMany().HasForeignKey(r => r.FieldId);
            receipt.HasOne<Device>().WithMany().HasForeignKey(r => r.DeviceId).OnDelete(DeleteBehavior.Restrict);
            receipt.HasOne<FieldVersion>().WithMany().HasForeignKey(r => r.VersionId).OnDelete(DeleteBehavior.Restrict);
            receipt.HasOne<Original>().WithMany().HasForeignKey(r => r.OriginalHash).OnDelete(DeleteBehavior.Restrict);
            receipt.Property(r => r.Kind).HasConversion<string>();
            receipt.Property(r => r.Change).HasConversion(
                change => change == null ? null : JsonSerializer.Serialize(change, StateJsonOptions),
                json => json == null ? null : JsonSerializer.Deserialize<RecordedChange>(json, StateJsonOptions));
            receipt.Property(r => r.NoticeParts).HasConversion(Json<IReadOnlyList<string>>(), ListComparer!);
            receipt.Property(r => r.AttentionParts).HasConversion(Json<IReadOnlyList<string>>(), ListComparer!);
            receipt.Property(r => r.NoticeOutdatedParts).HasConversion(Json<IReadOnlyList<string>>(), ListComparer!);
            receipt.Property(r => r.AttentionOutdatedParts).HasConversion(Json<IReadOnlyList<string>>(), ListComparer!);
            receipt.HasOne<FieldVersion>().WithMany().HasForeignKey(r => r.CurrentVersionId).OnDelete(DeleteBehavior.Restrict);
            receipt.Property(r => r.NoticeHandling).HasConversion(Json<EntryHandling?>());
            receipt.Property(r => r.AttentionHandling).HasConversion(Json<EntryHandling?>());
        });

        builder.Entity<Activity>(activity =>
        {
            activity.ToTable("Activities");
            activity.HasKey(a => a.Id);
            activity.HasIndex(a => new { a.FarmId, a.Time });
            activity.HasOne<Farm>().WithMany().HasForeignKey(a => a.FarmId);

            // UserId has no foreign key: the entry stays when the account of a former member is deleted (FRM-05).
            activity.HasOne<Field>().WithMany().HasForeignKey(a => a.FieldId).OnDelete(DeleteBehavior.Restrict);
            activity.HasOne<Device>().WithMany().HasForeignKey(a => a.DeviceId).OnDelete(DeleteBehavior.Restrict);
            activity.HasOne<FieldVersion>().WithMany().HasForeignKey(a => a.VersionId).OnDelete(DeleteBehavior.Restrict);
            activity.Property(a => a.Kind).HasConversion<string>();
        });

        builder.Entity<Original>(original => original.HasKey(o => o.Hash));

        builder.Entity<DismissedDuplicate>(dismissed =>
        {
            dismissed.HasKey(d => d.Id);
            dismissed.HasIndex(d => new { d.FarmId, d.FieldId, d.OtherFieldId }).IsUnique();
            dismissed.HasOne<Farm>().WithMany().HasForeignKey(d => d.FarmId);
            dismissed.HasOne<Field>().WithMany().HasForeignKey(d => d.FieldId).OnDelete(DeleteBehavior.Restrict);
            dismissed.HasOne<Field>().WithMany().HasForeignKey(d => d.OtherFieldId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
