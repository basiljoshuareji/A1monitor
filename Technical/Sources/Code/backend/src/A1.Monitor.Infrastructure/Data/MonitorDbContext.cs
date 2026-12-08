using A1.Monitor.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace A1.Monitor.Infrastructure.Data;

//////////////////////////////////////////////////////////////////////////
/// <summary>
/// The Entity Framework Core model of the Monitor database (Samples and Alarms).
/// </summary>
/// <remarks>
/// Times are stored in UTC and read back as UTC. Enums are stored as text so
/// the tables are readable in a SQL client. Samples are indexed by time
/// because every archive query filters on it. There is no table for
/// calibration (out of scope). The connection string comes from user
/// secrets or the environment and never from source control.
/// </remarks>
//////////////////////////////////////////////////////////////////////////
public class MonitorDbContext : DbContext
{
    /// <summary>
    /// The name of the index on Samples.TimestampUtc. SampleRepository names it in a table hint, so the
    /// model and that query use this one constant.
    /// </summary>
    public const string SamplesTimestampIndex = "IX_Samples_TimestampUtc";

    /// <summary>
    /// Creates the context.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="options">The options that carry the provider and the connection string.</param>
    /// <Exceptions>None.</Exceptions>
    public MonitorDbContext(DbContextOptions<MonitorDbContext> options)
        : base(options)
    {
    }

    /// <summary>Every acquired sample.</summary>
    public DbSet<Sample> Samples => Set<Sample>();

    /// <summary>Every alarm event.</summary>
    public DbSet<AlarmEvent> Alarms => Set<AlarmEvent>();

    /// <summary>
    /// Describes the tables, columns and indexes.
    /// </summary>
    /// <returns>Nothing.</returns>
    /// <param name="modelBuilder">The EF Core model builder.</param>
    /// <Exceptions>None.</Exceptions>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var utc = new ValueConverter<DateTime, DateTime>(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        var utcNullable = new ValueConverter<DateTime?, DateTime?>(
            v => v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

        modelBuilder.Entity<Sample>(entity =>
        {
            entity.ToTable("Samples");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.TimestampUtc).HasColumnType("datetime2").HasConversion(utc);
            entity.Property(s => s.Mode).HasConversion<string>().HasMaxLength(16); // mode is a enum, its converted to string
            // Read-only helper for people reading the table in a SQL client: the same instant in IST (UTC+05:30).
            // A shadow property, so the C# model and the API keep using UTC only.
            entity.Property<DateTime>("TimestampIst").HasColumnType("datetime2")
                .HasComputedColumnSql("DATEADD(MINUTE, 330, [TimestampUtc])");
            entity.HasIndex(s => s.TimestampUtc).HasDatabaseName(SamplesTimestampIndex);
        });

        modelBuilder.Entity<AlarmEvent>(entity =>
        {
            entity.ToTable("Alarms");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.StartUtc).HasColumnType("datetime2").HasConversion(utc);
            entity.Property(a => a.EndUtc).HasColumnType("datetime2").HasConversion(utcNullable);
            // Read-only helpers for people reading the table in a SQL client: the same instants in IST (UTC+05:30).
            entity.Property<DateTime>("StartIst").HasColumnType("datetime2")
                .HasComputedColumnSql("DATEADD(MINUTE, 330, [StartUtc])");
            entity.Property<DateTime?>("EndIst").HasColumnType("datetime2")
                .HasComputedColumnSql("DATEADD(MINUTE, 330, [EndUtc])");
            entity.Property(a => a.Quantity).HasConversion<string>().HasMaxLength(16);
            entity.Property(a => a.Type).HasConversion<string>().HasMaxLength(16);
            // An index on StartUtc, because the archive query (AlarmRepository.GetRangeAsync) filters and sorts
            // by StartUtc. HasDatabaseName sets the index's name in the database.
            entity.HasIndex(a => a.StartUtc).HasDatabaseName("IX_Alarms_StartUtc");
        });
    }
}
