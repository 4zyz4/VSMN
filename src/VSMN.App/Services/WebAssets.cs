using System.Reflection;

namespace VSMN.App.Services;

/// <summary>The browser client is embedded into the executable so the web
/// server works from a single-file publish without loose asset folders.</summary>
internal static class WebAssets
{
    private static readonly Assembly Assembly = typeof(WebAssets).Assembly;

    public static readonly byte[] IndexHtml = Load("VSMN.Web.index.html");
    public static readonly byte[] AppJs = Load("VSMN.Web.app.js");
    public static readonly byte[] StyleCss = Load("VSMN.Web.style.css");
    public static readonly byte[] IconSvg = Load("VSMN.Web.icon.svg");
    public static readonly byte[] Manifest = Load("VSMN.Web.manifest.webmanifest");

    private static byte[] Load(string logicalName)
    {
        using var stream = Assembly.GetManifestResourceStream(logicalName)
            ?? throw new InvalidOperationException($"Embedded web asset '{logicalName}' is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
