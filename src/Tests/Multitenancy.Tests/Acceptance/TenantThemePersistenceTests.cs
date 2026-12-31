using System.Reflection;
using GhaylAI.Modules.Multitenancy.Data;
using GhaylAI.Modules.Multitenancy.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace GhaylAI.Modules.Multitenancy.Tests.Acceptance;

public sealed class TenantThemePersistenceTests : IAsyncLifetime
{
    // Persisted names are deliberately independent of the current EF model.
    private sealed record Column(string Name, object? BuiltIn, object Custom)
    {
        public PropertyInfo Property { get; } = typeof(TenantTheme).GetProperty(Name)!;
    }

    private static readonly Column[] Appearance =
    [
        new("PrimaryColor", "#2563EB", "#ab2101"),
        new("SecondaryColor", "#0F172A", "#ab2102"),
        new("TertiaryColor", "#6366F1", "#ab2103"),
        new("BackgroundColor", "#F8FAFC", "#ab2104"),
        new("SurfaceColor", "#FFFFFF", "#ab2105"),
        new("ErrorColor", "#DC2626", "#ab2106"),
        new("WarningColor", "#F59E0B", "#ab2107"),
        new("SuccessColor", "#16A34A", "#ab2108"),
        new("InfoColor", "#0284C7", "#ab2109"),
        new("DarkPrimaryColor", "#38BDF8", "#ef4301"),
        new("DarkSecondaryColor", "#94A3B8", "#ef4302"),
        new("DarkTertiaryColor", "#818CF8", "#ef4303"),
        new("DarkBackgroundColor", "#0B1220", "#ef4304"),
        new("DarkSurfaceColor", "#111827", "#ef4305"),
        new("DarkErrorColor", "#F87171", "#ef4306"),
        new("DarkWarningColor", "#FBBF24", "#ef4307"),
        new("DarkSuccessColor", "#22C55E", "#ef4308"),
        new("DarkInfoColor", "#38BDF8", "#ef4309"),
        new("LogoUrl", null, "/assets/day.svg"),
        new("LogoDarkUrl", null, "/assets/night.svg"),
        new("FaviconUrl", null, "/assets/tab.ico"),
        new("FontFamily", "Inter, sans-serif", "  Body, serif  "),
        new("HeadingFontFamily", "Inter, sans-serif", "خط, sans-serif"),
        new("FontSizeBase", 14d, 15.625d),
        new("LineHeightBase", 1.5d, 1.375d),
        new("BorderRadius", "4px", "0.75rem"),
        new("DefaultElevation", 1, 6)
    ];

    private static readonly string[] Columns =
    [
        "Id", "TenantId", "IsDefault", "CreatedBy", "CreatedOnUtc", "LastModifiedBy", "LastModifiedOnUtc",
        .. Appearance.Select(field => field.Name)
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly List<string> _commands = [];

    public ValueTask InitializeAsync() => new(_connection.OpenAsync(Token));

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    [Fact]
    public void PostgreSql_maps_the_theme_to_one_table_of_direct_scalar_columns()
    {
        // SQLite ignores schemas. Inspect the production provider's model offline.
        using var db = new TenantDbContext(new DbContextOptionsBuilder<TenantDbContext>().UseNpgsql().Options);
        var entity = db.Model.FindEntityType(typeof(TenantTheme));
        Assert.NotNull(entity);
        var table = StoreObjectIdentifier.Table("TenantThemes", "tenant");
        Assert.Equal(table.Name, entity.GetTableName());
        Assert.Equal(table.Schema, entity.GetSchema());
        Assert.Single(entity.GetTableMappings());
        Assert.Empty(entity.GetNavigations());
        Assert.Empty(entity.GetSkipNavigations());
        Assert.Empty(entity.GetComplexProperties());
        var physical = db.Model.GetRelationalModel().FindTable(table.Name, table.Schema);
        Assert.NotNull(physical);
        Assert.Equal(Columns.Order(StringComparer.Ordinal),
            physical.Columns.Select(c => c.Name).Order(StringComparer.Ordinal));
        Assert.Equal(Columns.Order(StringComparer.Ordinal),
            entity.GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal));
        foreach (string name in Columns)
        {
            var property = entity.FindProperty(name);
            Assert.NotNull(property);
            Assert.Equal(name, property.PropertyInfo?.Name);
            Assert.Equal(name, property.GetColumnName(table));
        }

        foreach (var field in Appearance)
        {
            var property = entity.FindProperty(field.Name)!;
            Assert.Equal(field.Custom.GetType(), property.ClrType);
            Assert.Equal(field.BuiltIn is null, property.IsNullable);
        }
    }

    [Fact]
    public async Task Built_in_and_custom_rows_round_trip_through_distinct_contexts_and_raw_columns()
    {
        var (selected, other) = await SeedAsync();
        await AssertStoredAsync(selected, field => field.Custom);
        await AssertStoredAsync(other, field => field.BuiltIn);
    }

    public static TheoryData<string> AppearanceColumns => new(Appearance.Select(column => column.Name));

    [Theory]
    [MemberData(nameof(AppearanceColumns))]
    public async Task Editing_one_property_writes_only_its_column_for_the_selected_tenant(string name)
    {
        var (selected, other) = await SeedAsync();
        var edited = Appearance.Single(field => field.Name == name);
        await using (var db = Catalog())
        {
            var row = await TrackPairAsync(db, selected, other);
            // Use the public setter so EF must detect the edit from its snapshot.
            edited.Property.SetValue(row, edited.BuiltIn);
            await AssertWriteAsync(db, row, [name]);
        }

        await AssertStoredAsync(selected, field => field == edited ? field.BuiltIn : field.Custom);
        await AssertStoredAsync(other, field => field.BuiltIn);
    }

    [Fact]
    public async Task Reset_writes_all_appearance_columns_once_and_leaves_the_other_custom_row_intact()
    {
        var (selected, other) = await SeedAsync(customizeOther: true);
        await using (var db = Catalog())
        {
            var row = await TrackPairAsync(db, selected, other);
            row.ResetToDefaults();
            await AssertWriteAsync(db, row, Appearance.Select(field => field.Name).ToArray());
        }

        await using (var db = Catalog())
        {
            var row = await TrackPairAsync(db, selected, other);
            row.ResetToDefaults();
            _commands.Clear();
            Assert.False(db.ChangeTracker.HasChanges());
            Assert.Equal(0, await db.SaveChangesAsync(Token));
            Assert.Empty(_commands);
        }

        await AssertStoredAsync(selected, field => field.BuiltIn);
        await AssertStoredAsync(other, field => field.Custom);
    }

    private TenantDbContext Catalog() => new(new DbContextOptionsBuilder<TenantDbContext>()
        .UseSqlite(_connection)
        .LogTo((id, _) => id == RelationalEventId.CommandExecuted,
            data => _commands.Add(((CommandExecutedEventData)data).Command.CommandText))
        .Options);

    private async Task<(TenantTheme Selected, TenantTheme Other)> SeedAsync(bool customizeOther = false)
    {
        await using var db = Catalog();
        await db.Database.EnsureCreatedAsync(Token);
        var selected = TenantTheme.Create("  studio-أ  ", "  designer  ");
        var other = TenantTheme.Create("studio-b");
        foreach (var field in Appearance)
        {
            field.Property.SetValue(selected, field.Custom);
            if (customizeOther)
            {
                field.Property.SetValue(other, field.Custom);
            }
        }

        selected.IsDefault = true;
        selected.Update("  محرر  ");
        db.TenantThemes.AddRange(selected, other);
        Assert.Equal(2, await db.SaveChangesAsync(Token));
        return (selected, other);
    }

    private static async Task<TenantTheme> TrackPairAsync(TenantDbContext db, TenantTheme selected, TenantTheme other)
    {
        // Keep both rows tracked so an accidental edit to the other tenant would also be flushed.
        await db.TenantThemes.Where(t => t.TenantId == other.TenantId).LoadAsync(Token).ConfigureAwait(false);
        return await db.TenantThemes.SingleAsync(t => t.TenantId == selected.TenantId, Token).ConfigureAwait(false);
    }

    private async Task AssertWriteAsync(TenantDbContext db, TenantTheme row, string[] expected)
    {
        db.ChangeTracker.DetectChanges();
        var modified = db.Entry(row).Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name);
        Assert.Equal(expected.Order(StringComparer.Ordinal), modified.Order(StringComparer.Ordinal));
        _commands.Clear();
        Assert.Equal(1, await db.SaveChangesAsync(Token));
        Assert.Equal(EntityState.Unchanged, db.Entry(row).State);

        // Compare the actual SET list independently of parameter names and assignment order.
        var sql = string.Join(' ', Assert.Single(_commands).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        const string prefix = "UPDATE \"TenantThemes\" SET ";
        Assert.StartsWith(prefix, sql, StringComparison.Ordinal);
        const string predicate = " WHERE \"Id\" = ";
        Assert.Contains(predicate, sql, StringComparison.Ordinal);
        var assignments = sql[prefix.Length..sql.IndexOf(predicate, StringComparison.Ordinal)];
        var written = assignments.Split(',').Select(part => part.Split('=')[0].Trim().Trim('"'));
        Assert.Equal(expected.Order(StringComparer.Ordinal), written.Order(StringComparer.Ordinal));
    }

    private async Task AssertStoredAsync(TenantTheme seed, Func<Column, object?> expected)
    {
        await using var db = Catalog();
        var loaded = await db.TenantThemes.AsNoTracking().SingleAsync(t => t.TenantId == seed.TenantId, Token);
        Assert.Equal(seed.Id, loaded.Id);
        Assert.Equal(seed.TenantId, loaded.TenantId);
        Assert.Equal(seed.IsDefault, loaded.IsDefault);
        Assert.Equal(seed.CreatedBy, loaded.CreatedBy);
        Assert.True(seed.CreatedOnUtc.EqualsExact(loaded.CreatedOnUtc));
        Assert.Equal(seed.LastModifiedBy, loaded.LastModifiedBy);
        Assert.Equal(seed.LastModifiedOnUtc, loaded.LastModifiedOnUtc);
        Assert.Equal(seed.LastModifiedOnUtc?.Offset, loaded.LastModifiedOnUtc?.Offset);

        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT * FROM TenantThemes WHERE TenantId = $tenant";
        command.Parameters.AddWithValue("$tenant", seed.TenantId);
        await using var reader = await command.ExecuteReaderAsync(Token);
        Assert.True(await reader.ReadAsync(Token));
        Assert.Equal(Columns.Order(StringComparer.Ordinal),
            Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).Order(StringComparer.Ordinal));
        foreach (var field in Appearance)
        {
            var value = expected(field);
            Assert.Equal(value, field.Property.GetValue(loaded));
            // SQLite exposes INTEGER values as Int64 through the untyped reader.
            var raw = reader[field.Name];
            Assert.Equal(value is int number ? (long)number : value, raw is DBNull ? null : raw);
        }

        Assert.False(await reader.ReadAsync(Token));
    }
}
