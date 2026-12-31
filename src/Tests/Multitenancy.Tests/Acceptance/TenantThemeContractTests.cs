using System.Reflection;
using GhaylAI.Framework.Core.Domain;
using GhaylAI.Modules.Multitenancy.Domain;

namespace GhaylAI.Modules.Multitenancy.Tests.Acceptance;

public sealed class TenantThemeContractTests
{
    // Unique edits expose accidental coupling between fields that share a default.
    private static readonly (string Name, object? Default, object Custom)[] Appearance =
    [
        (nameof(TenantTheme.BackgroundColor), "#F8FAFC", "#ac0001"),
        (nameof(TenantTheme.ErrorColor), "#DC2626", "#ac0002"),
        (nameof(TenantTheme.InfoColor), "#0284C7", "#ac0003"),
        (nameof(TenantTheme.PrimaryColor), "#2563EB", "#ac0004"),
        (nameof(TenantTheme.SecondaryColor), "#0F172A", "#ac0005"),
        (nameof(TenantTheme.SuccessColor), "#16A34A", "#ac0006"),
        (nameof(TenantTheme.SurfaceColor), "#FFFFFF", "#ac0007"),
        (nameof(TenantTheme.TertiaryColor), "#6366F1", "#ac0008"),
        (nameof(TenantTheme.WarningColor), "#F59E0B", "#ac0009"),
        (nameof(TenantTheme.DarkBackgroundColor), "#0B1220", "#da0001"),
        (nameof(TenantTheme.DarkErrorColor), "#F87171", "#da0002"),
        (nameof(TenantTheme.DarkInfoColor), "#38BDF8", "#da0003"),
        (nameof(TenantTheme.DarkPrimaryColor), "#38BDF8", "#da0004"),
        (nameof(TenantTheme.DarkSecondaryColor), "#94A3B8", "#da0005"),
        (nameof(TenantTheme.DarkSuccessColor), "#22C55E", "#da0006"),
        (nameof(TenantTheme.DarkSurfaceColor), "#111827", "#da0007"),
        (nameof(TenantTheme.DarkTertiaryColor), "#818CF8", "#da0008"),
        (nameof(TenantTheme.DarkWarningColor), "#FBBF24", "#da0009"),
        (nameof(TenantTheme.BorderRadius), "4px", " 2rem "),
        (nameof(TenantTheme.DefaultElevation), 1, -3),
        (nameof(TenantTheme.FaviconUrl), null, "public/uploads/tenanttheme/icon.png"),
        (nameof(TenantTheme.LogoDarkUrl), null, "uploads/tenanttheme/dark.png"),
        (nameof(TenantTheme.LogoUrl), null, "https://example.invalid/light.svg"),
        (nameof(TenantTheme.FontFamily), "Inter, sans-serif", " Body, serif "),
        (nameof(TenantTheme.HeadingFontFamily), "Inter, sans-serif", "عنوان, sans-serif"),
        (nameof(TenantTheme.FontSizeBase), 14d, 17.125d),
        (nameof(TenantTheme.LineHeightBase), 1.5d, 1.875d),
    ];

    [Fact]
    public void EntityRetainsItsConstructionAndIdentityContract()
    {
        Type entity = typeof(TenantTheme);
        Assert.True(entity.IsPublic);
        Assert.False(entity.IsSealed);
        Assert.Equal(typeof(BaseEntity<Guid>), entity.BaseType);
        Assert.True(typeof(IHasTenant).IsAssignableFrom(entity));
        Assert.True(typeof(IAuditableEntity).IsAssignableFrom(entity));
        Assert.Empty(entity.GetConstructors());
        ConstructorInfo? constructor = entity.GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        Assert.NotNull(constructor);
        Assert.True(constructor.IsPrivate);

        PropertyInfo identifier = Property(nameof(TenantTheme.Id), typeof(Guid), false);
        Assert.True(identifier.SetMethod!.IsFamily);
        Assert.True(Property(nameof(TenantTheme.TenantId), typeof(string), false).SetMethod!.IsPrivate);
        Assert.True(Property(nameof(TenantTheme.CreatedBy), typeof(string), true).SetMethod!.IsPrivate);
        Assert.True(Property(nameof(TenantTheme.CreatedOnUtc), typeof(DateTimeOffset), false).SetMethod!.IsPrivate);
        Assert.True(Property(nameof(TenantTheme.LastModifiedBy), typeof(string), true).SetMethod!.IsPrivate);
        Assert.True(Property(nameof(TenantTheme.LastModifiedOnUtc), typeof(DateTimeOffset?), true).SetMethod!.IsPrivate);
        Assert.True(Property(nameof(TenantTheme.IsDefault), typeof(bool), false).SetMethod!.IsPublic);
        foreach (var (name, builtIn, custom) in Appearance)
        {
            Assert.True(Property(name, custom.GetType(), builtIn is null).SetMethod!.IsPublic);
        }
    }

    [Fact]
    public void OnlyTheCreatorIsOptionalAndBothActorsAreNullable()
    {
        var annotations = new NullabilityInfoContext();
        MethodInfo? create = typeof(TenantTheme).GetMethod(nameof(TenantTheme.Create), [typeof(string), typeof(string)]);
        Assert.NotNull(create);
        Assert.True(create.IsStatic);
        Assert.Equal(typeof(TenantTheme), create.ReturnType);
        Assert.Equal(NullabilityState.NotNull, annotations.Create(create.ReturnParameter).ReadState);
        ParameterInfo[] inputs = create.GetParameters();
        Assert.False(inputs[0].IsOptional);
        Assert.Equal(NullabilityState.NotNull, annotations.Create(inputs[0]).ReadState);
        Assert.True(inputs[1].IsOptional);
        Assert.Null(inputs[1].DefaultValue);
        Assert.Equal(NullabilityState.Nullable, annotations.Create(inputs[1]).ReadState);

        MethodInfo? update = typeof(TenantTheme).GetMethod(nameof(TenantTheme.Update), [typeof(string)]);
        Assert.NotNull(update);
        Assert.False(update.IsStatic);
        Assert.Equal(typeof(void), update.ReturnType);
        ParameterInfo modifier = Assert.Single(update.GetParameters());
        Assert.False(modifier.IsOptional);
        Assert.Equal(NullabilityState.Nullable, annotations.Create(modifier).ReadState);

        MethodInfo? reset = typeof(TenantTheme).GetMethod(nameof(TenantTheme.ResetToDefaults), Type.EmptyTypes);
        Assert.NotNull(reset);
        Assert.False(reset.IsStatic);
        Assert.Equal(typeof(void), reset.ReturnType);
    }

    // This detached contract accepts literal inputs on the entity itself.
    // Production service and persistence validation remain independent boundaries.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\r\n\t")]
    [InlineData("\u00a0\u2003\u2028\u3000")]
    public void UnpersistedEntityRetainsTheSuppliedTenant(string? input)
    {
        var theme = TenantTheme.Create(input!, "author");
        Assert.Equal(input, theme.TenantId);
        Assert.Equal("author", theme.CreatedBy);
        Assert.NotEqual(Guid.Empty, theme.Id);
        Assert.Null(theme.LastModifiedOnUtc);
    }

    [Fact]
    public void UninitializedPersistenceInstanceHasCreationTimeButNoBoundOwner()
    {
        var start = DateTimeOffset.UtcNow;
        var row = Assert.IsType<TenantTheme>(Activator.CreateInstance(typeof(TenantTheme), nonPublic: true));
        Assert.InRange(row.CreatedOnUtc, start, DateTimeOffset.UtcNow);
        Assert.Equal(Guid.Empty, row.Id);
        Assert.Null(row.TenantId);
        Assert.Null(row.CreatedBy);
        Assert.Null(row.LastModifiedOnUtc);
        Assert.Null(row.LastModifiedBy);
        Assert.False(row.IsDefault);
        foreach (var (name, builtIn, _) in Appearance)
        {
            Assert.Equal(builtIn, typeof(TenantTheme).GetProperty(name)!.GetValue(row));
        }
    }

    [Fact]
    public void CreationPreservesTheTenantAndInitializesIndependentRows()
    {
        const string tenant = " North:مسقط ";
        DateTimeOffset before = DateTimeOffset.UtcNow;
        TenantTheme first = TenantTheme.Create(tenantId: tenant);
        DateTimeOffset after = DateTimeOffset.UtcNow;
        TenantTheme second = TenantTheme.Create(tenantId: tenant, createdBy: null);

        Assert.NotSame(first, second);
        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(Guid.Empty, second.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(tenant, first.TenantId);
        Assert.Null(first.CreatedBy);
        Assert.Null(second.CreatedBy);
        Assert.InRange(first.CreatedOnUtc, before, after);
        Assert.Equal(TimeSpan.Zero, first.CreatedOnUtc.Offset);
        Assert.Null(first.LastModifiedBy);
        Assert.Null(first.LastModifiedOnUtc);
        Assert.False(first.IsDefault);
        Assert.Empty(first.DomainEvents);
        AssertAppearance(first, custom: false);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResetRestoresAllAppearanceValuesAndPreservesSelectionAndBothAuditStamps(bool selected)
    {
        TenantTheme theme = TenantTheme.Create("north", "  Designer  ");
        var identity = (theme.Id, theme.TenantId, theme.CreatedBy, theme.CreatedOnUtc);
        theme.IsDefault = selected;
        Customize(theme);
        AssertAppearance(theme, custom: true);
        Assert.Null(theme.LastModifiedOnUtc);
        Assert.Null(theme.LastModifiedBy);
        Assert.Empty(theme.DomainEvents);
        UpdateAndCheckStamp(theme, "  Editor  ");
        DateTimeOffset? modified = theme.LastModifiedOnUtc;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            theme.ResetToDefaults();
            AssertAppearance(theme, custom: false);
            Assert.Equal(identity, (theme.Id, theme.TenantId, theme.CreatedBy, theme.CreatedOnUtc));
            Assert.Equal(TimeSpan.Zero, theme.CreatedOnUtc.Offset);
            Assert.Equal(selected, theme.IsDefault);
            Assert.Equal("  Editor  ", theme.LastModifiedBy);
            Assert.Equal(modified, theme.LastModifiedOnUtc);
            Assert.Equal(TimeSpan.Zero, theme.LastModifiedOnUtc?.Offset);
            Assert.Empty(theme.DomainEvents);
        }
    }

    [Fact]
    public void UpdatesRetainUnrestrictedActorTextThenClearTheModifierWithoutResettingAppearance()
    {
        string creator = "  Owner " + new string('a', 257) + "  ";
        TenantTheme theme = TenantTheme.Create(tenantId: " South ", createdBy: creator);
        Assert.Equal(creator, theme.CreatedBy);
        Guid id = theme.Id;
        DateTimeOffset created = theme.CreatedOnUtc;
        Customize(theme);
        theme.IsDefault = true;

        foreach (string? actor in new string?[] { "", "  ", " محرر ", new string('b', 257), null })
        {
            UpdateAndCheckStamp(theme, actor);
            Assert.Equal(id, theme.Id);
            Assert.Equal(" South ", theme.TenantId);
            Assert.Equal(creator, theme.CreatedBy);
            Assert.True(created.EqualsExact(theme.CreatedOnUtc));
            Assert.True(theme.IsDefault);
            AssertAppearance(theme, custom: true);
        }
    }

    [Fact]
    public void FirstAnonymousUpdateStillStampsAPristineTheme()
    {
        TenantTheme theme = TenantTheme.Create("north", "creator");
        Guid id = theme.Id;
        DateTimeOffset created = theme.CreatedOnUtc;

        UpdateAndCheckStamp(theme, null);

        Assert.Equal(id, theme.Id);
        Assert.Equal("north", theme.TenantId);
        Assert.Equal("creator", theme.CreatedBy);
        Assert.True(created.EqualsExact(theme.CreatedOnUtc));
        Assert.False(theme.IsDefault);
        AssertAppearance(theme, custom: false);
    }

    [Fact]
    public void DirectEditsToAPreviouslyStampedThemePreserveBothAuditRecords()
    {
        TenantTheme theme = TenantTheme.Create("north", "creator");
        UpdateAndCheckStamp(theme, "reviewer");
        DateTimeOffset created = theme.CreatedOnUtc;
        DateTimeOffset? modified = theme.LastModifiedOnUtc;

        Customize(theme);
        theme.IsDefault = true;

        AssertAppearance(theme, custom: true);
        Assert.True(theme.IsDefault);
        Assert.True(created.EqualsExact(theme.CreatedOnUtc));
        Assert.Equal("creator", theme.CreatedBy);
        Assert.Equal(modified, theme.LastModifiedOnUtc);
        Assert.Equal(TimeSpan.Zero, theme.LastModifiedOnUtc?.Offset);
        Assert.Equal("reviewer", theme.LastModifiedBy);
        Assert.Empty(theme.DomainEvents);
    }

    [Fact]
    public void ResettingAnUnmodifiedTenantDoesNotStampItOrMutateAnotherTenantsBrand()
    {
        TenantTheme north = TenantTheme.Create("north");
        Customize(north);
        north.IsDefault = true;
        UpdateAndCheckStamp(north, "designer");
        DateTimeOffset? modified = north.LastModifiedOnUtc;

        TenantTheme south = TenantTheme.Create("south");
        AssertAppearance(south, custom: false);
        Assert.False(south.IsDefault);
        south.LogoUrl = north.LogoUrl;
        south.ResetToDefaults();

        AssertAppearance(south, custom: false);
        Assert.Null(south.LastModifiedOnUtc);
        Assert.Null(south.LastModifiedBy);
        Assert.Empty(south.DomainEvents);
        AssertAppearance(north, custom: true);
        Assert.True(north.IsDefault);
        Assert.Equal("designer", north.LastModifiedBy);
        Assert.Equal(modified, north.LastModifiedOnUtc);
    }

    private static PropertyInfo Property(string name, Type expected, bool nullable)
    {
        PropertyInfo? property = typeof(TenantTheme).GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        Assert.NotNull(property);
        Assert.Equal(expected, property.PropertyType);
        Assert.True(property.GetMethod!.IsPublic);
        Assert.NotNull(property.SetMethod);
        if (property.SetMethod.IsPublic)
        {
            Assert.DoesNotContain(typeof(System.Runtime.CompilerServices.IsExternalInit),
                property.SetMethod.ReturnParameter.GetRequiredCustomModifiers());
        }

        NullabilityInfo annotations = new NullabilityInfoContext().Create(property);
        NullabilityState state = nullable ? NullabilityState.Nullable : NullabilityState.NotNull;
        Assert.Equal(state, annotations.ReadState);
        Assert.Equal(state, annotations.WriteState);
        return property;
    }

    private static void Customize(TenantTheme theme)
    {
        foreach (var (name, _, custom) in Appearance)
        {
            typeof(TenantTheme).GetProperty(name)!.SetValue(theme, custom);
        }
    }

    private static void AssertAppearance(TenantTheme theme, bool custom)
    {
        foreach (var (name, builtIn, edited) in Appearance)
        {
            object? actual = typeof(TenantTheme).GetProperty(name)!.GetValue(theme);
            Assert.Equal(custom ? edited : builtIn, actual);
        }
    }

    private static void UpdateAndCheckStamp(TenantTheme theme, string? actor)
    {
        DateTimeOffset before = DateTimeOffset.UtcNow;
        theme.Update(modifiedBy: actor);
        DateTimeOffset after = DateTimeOffset.UtcNow;
        Assert.Equal(actor, theme.LastModifiedBy);
        Assert.NotNull(theme.LastModifiedOnUtc);
        Assert.Equal(TimeSpan.Zero, theme.LastModifiedOnUtc.Value.Offset);
        Assert.InRange(theme.LastModifiedOnUtc.Value, before, after);
        Assert.Empty(theme.DomainEvents);
    }
}
