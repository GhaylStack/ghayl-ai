using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Multitenancy.Domain;

public class TenantTheme : BaseEntity<Guid>, IHasTenant, IAuditableEntity
{
    private Appearance _appearance;

    private TenantTheme()
    {
        // The materializer supplies the tenant and replaces the creation stamp.
        TenantId = null!;
        CreatedOnUtc = DateTimeOffset.UtcNow;
        _appearance = Appearance.BuiltIn;
    }

    private TenantTheme(string owner, string? creator) : this()
    {
        Id = Guid.NewGuid();
        TenantId = owner;
        CreatedBy = creator;
    }

    public string TenantId { get; private set; }

    public string PrimaryColor
    {
        get => _appearance.Day.Primary;
        set => _appearance.Day.Primary = value;
    }

    public string SecondaryColor
    {
        get => _appearance.Day.Secondary;
        set => _appearance.Day.Secondary = value;
    }

    public string TertiaryColor
    {
        get => _appearance.Day.Tertiary;
        set => _appearance.Day.Tertiary = value;
    }

    public string BackgroundColor
    {
        get => _appearance.Day.Background;
        set => _appearance.Day.Background = value;
    }

    public string SurfaceColor
    {
        get => _appearance.Day.Surface;
        set => _appearance.Day.Surface = value;
    }

    public string ErrorColor
    {
        get => _appearance.Day.Error;
        set => _appearance.Day.Error = value;
    }

    public string WarningColor
    {
        get => _appearance.Day.Warning;
        set => _appearance.Day.Warning = value;
    }

    public string SuccessColor
    {
        get => _appearance.Day.Success;
        set => _appearance.Day.Success = value;
    }

    public string InfoColor
    {
        get => _appearance.Day.Info;
        set => _appearance.Day.Info = value;
    }

    public string DarkPrimaryColor
    {
        get => _appearance.Night.Primary;
        set => _appearance.Night.Primary = value;
    }

    public string DarkSecondaryColor
    {
        get => _appearance.Night.Secondary;
        set => _appearance.Night.Secondary = value;
    }

    public string DarkTertiaryColor
    {
        get => _appearance.Night.Tertiary;
        set => _appearance.Night.Tertiary = value;
    }

    public string DarkBackgroundColor
    {
        get => _appearance.Night.Background;
        set => _appearance.Night.Background = value;
    }

    public string DarkSurfaceColor
    {
        get => _appearance.Night.Surface;
        set => _appearance.Night.Surface = value;
    }

    public string DarkErrorColor
    {
        get => _appearance.Night.Error;
        set => _appearance.Night.Error = value;
    }

    public string DarkWarningColor
    {
        get => _appearance.Night.Warning;
        set => _appearance.Night.Warning = value;
    }

    public string DarkSuccessColor
    {
        get => _appearance.Night.Success;
        set => _appearance.Night.Success = value;
    }

    public string DarkInfoColor
    {
        get => _appearance.Night.Info;
        set => _appearance.Night.Info = value;
    }

    public string? LogoUrl
    {
        get => _appearance.LogoUrl;
        set => _appearance.LogoUrl = value;
    }

    public string? LogoDarkUrl
    {
        get => _appearance.LogoDarkUrl;
        set => _appearance.LogoDarkUrl = value;
    }

    public string? FaviconUrl
    {
        get => _appearance.FaviconUrl;
        set => _appearance.FaviconUrl = value;
    }

    public string FontFamily
    {
        get => _appearance.FontFamily;
        set => _appearance.FontFamily = value;
    }

    public string HeadingFontFamily
    {
        get => _appearance.HeadingFontFamily;
        set => _appearance.HeadingFontFamily = value;
    }

    public double FontSizeBase
    {
        get => _appearance.FontSizeBase;
        set => _appearance.FontSizeBase = value;
    }

    public double LineHeightBase
    {
        get => _appearance.LineHeightBase;
        set => _appearance.LineHeightBase = value;
    }

    public string BorderRadius
    {
        get => _appearance.BorderRadius;
        set => _appearance.BorderRadius = value;
    }

    public int DefaultElevation
    {
        get => _appearance.DefaultElevation;
        set => _appearance.DefaultElevation = value;
    }

    public bool IsDefault { get; set; }
    public DateTimeOffset CreatedOnUtc { get; private set; }
    public string? CreatedBy { get; private set; }
    public DateTimeOffset? LastModifiedOnUtc { get; private set; }
    public string? LastModifiedBy { get; private set; }

    public static TenantTheme Create(string tenantId, string? createdBy = null)
        => new(tenantId, createdBy);

    public void Update(string? modifiedBy)
    {
        LastModifiedBy = modifiedBy;
        LastModifiedOnUtc = DateTimeOffset.UtcNow;
    }

    public void ResetToDefaults() => _appearance = Appearance.BuiltIn;

    private struct Palette
    {
        internal string Primary;
        internal string Secondary;
        internal string Tertiary;
        internal string Background;
        internal string Surface;
        internal string Error;
        internal string Warning;
        internal string Success;
        internal string Info;
    }

    private struct Appearance
    {
        private const string DefaultFont = "Inter, sans-serif";

        internal Palette Day;
        internal Palette Night;
        internal string? LogoUrl;
        internal string? LogoDarkUrl;
        internal string? FaviconUrl;
        internal string FontFamily;
        internal string HeadingFontFamily;
        internal double FontSizeBase;
        internal double LineHeightBase;
        internal string BorderRadius;
        internal int DefaultElevation;

        internal static Appearance BuiltIn => new()
        {
            Day = new Palette
            {
                Primary = "#2563EB",
                Secondary = "#0F172A",
                Tertiary = "#6366F1",
                Background = "#F8FAFC",
                Surface = "#FFFFFF",
                Error = "#DC2626",
                Warning = "#F59E0B",
                Success = "#16A34A",
                Info = "#0284C7"
            },
            Night = new Palette
            {
                Primary = "#38BDF8",
                Secondary = "#94A3B8",
                Tertiary = "#818CF8",
                Background = "#0B1220",
                Surface = "#111827",
                Error = "#F87171",
                Warning = "#FBBF24",
                Success = "#22C55E",
                Info = "#38BDF8"
            },
            LogoUrl = null,
            LogoDarkUrl = null,
            FaviconUrl = null,
            FontFamily = DefaultFont,
            HeadingFontFamily = DefaultFont,
            FontSizeBase = 14,
            LineHeightBase = 1.5,
            BorderRadius = "4px",
            DefaultElevation = 1
        };
    }
}
