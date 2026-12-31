namespace GhaylAI.Framework.Web.Security;

public sealed class SecurityHeadersOptions
{
    public SecurityHeadersOptions()
    {
        Enabled = true;
        // Indexed configuration entries append to these two documentation routes.
        ExcludedPaths = ["/scalar", "/openapi"];

        AllowInlineStyles = true;
        ScriptSources = [];
        StyleSources = [];
    }

    public bool Enabled { get; set; }
    public string[] ExcludedPaths { get; set; }
    public bool AllowInlineStyles { get; set; }
    public string[] ScriptSources { get; set; }
    public string[] StyleSources { get; set; }
}
