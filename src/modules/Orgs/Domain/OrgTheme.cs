using System.Globalization;

namespace Orgs.Domain;

/// <summary>The four colours an org chooses for one mode, as #rrggbb. Everything else is derived from them in the web app (core/theme/org-theme.ts).</summary>
/// <param name="Primary">Buttons and links.</param>
/// <param name="Accent">Highlights and progress.</param>
/// <param name="Background">Page background.</param>
/// <param name="Text">Text.</param>
public sealed record ThemeColors(string Primary, string Accent, string Background, string Text);

/// <summary>An org's look (FR-18).</summary>
/// <param name="Preset">A preset id, or "custom".</param>
/// <param name="Mode">Light, Dark or System: what people see until they choose for themselves.</param>
/// <param name="GlassCards">Default card glass, 0-100.</param>
/// <param name="GlassButtons">Default button glass, 0-100.</param>
/// <param name="Light">Custom colours, light mode.</param>
/// <param name="Dark">Custom colours, dark mode.</param>
/// <param name="Corners">Square, Standard or Round.</param>
/// <param name="Font">System, Inter, Manrope or SourceSans.</param>
public sealed record OrgTheme(
    string Preset = "midnight", string Mode = "System", int GlassCards = 60, int GlassButtons = 40,
    ThemeColors? Light = null, ThemeColors? Dark = null, string Corners = "Standard", string Font = "System");

/// <summary>What a theme may be. The contrast rules are the same as in core/theme/org-theme.ts, which also suggests a shade; this side makes sure nothing unreadable is stored.</summary>
public static class ThemeRules
{
    /// <summary>The preset id of a theme with its own colours.</summary>
    public const string Custom = "custom";
    private static readonly string[] Presets = ["midnight", "forest", "slate", "plum", "graphite", Custom];
    private static readonly string[] Modes = ["Light", "Dark", "System"];
    private static readonly string[] Corners = ["Square", "Standard", "Round"];
    private static readonly string[] Fonts = ["System", "Inter", "Manrope", "SourceSans"];

    // --ok, --risk, --block and --late of styles/_tokens.scss: orgs don't change them, so their background has to suit them.
    private static readonly string[] LightStatus = ["#15803d", "#b45309", "#b91c1c", "#be123c"];
    private static readonly string[] DarkStatus = ["#4ade80", "#fbbf24", "#f87171", "#fb7185"];

    /// <summary>Why a theme can't be saved; null when it can.</summary>
    /// <param name="t">The theme.</param>
    public static string? Problem(OrgTheme t)
    {
        if (!Presets.Contains(t.Preset) || !Modes.Contains(t.Mode) || !Corners.Contains(t.Corners) || !Fonts.Contains(t.Font))
        {
            return "Pick a preset, mode, corner style and font from the list.";
        }

        if (t.GlassCards is < 0 or > 100 || t.GlassButtons is < 0 or > 100)
        {
            return "Glass strength goes from 0 to 100.";
        }

        if (t.Preset != Custom)
        {
            return null;
        }

        return t.Light is null || t.Dark is null || !Valid(t.Light) || !Valid(t.Dark)
            ? "Set all four colours for light and dark, like #1b2f5c."
            : Failing(t.Light, dark: false) ?? Failing(t.Dark, dark: true);
    }

    /// <summary>WCAG contrast ratio of two colours, 1 to 21.</summary>
    /// <param name="a">#rrggbb.</param>
    /// <param name="b">#rrggbb.</param>
    public static double Contrast(string a, string b) => Contrast(Rgb(a), Rgb(b));

    private static string? Failing(ThemeColors c, bool dark)
    {
        var bg = Rgb(c.Background);
        // Cards are white in light mode and a step lighter than the page in dark mode.
        double[] card = dark ? [.. bg.Select(v => Math.Floor(v + ((255 - v) * 0.05) + 0.5))] : [255, 255, 255];
        var status = (dark ? DarkStatus : LightStatus).MinBy(s => Math.Min(Contrast(Rgb(s), bg), Contrast(Rgb(s), card)))!;
        // 4.5 for text (links wear the primary colour), 3 for the accent, which only draws parts of the interface.
        foreach (var (name, color, needs) in new[] { ("Text", c.Text, 4.5), ("Primary colour", c.Primary, 4.5), ("Accent colour", c.Accent, 3.0), ("Status colours", status, 4.5) })
        {
            foreach (var (place, on) in new[] { ("background", bg), ("cards", card) })
            {
                var ratio = Contrast(Rgb(color), on);
                if (ratio < needs)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"{name} on {place} ({(dark ? "dark" : "light")}) is {Math.Floor(ratio * 100) / 100:0.00}:1 and needs {needs:0.#}:1.");
                }
            }
        }

        return null;
    }

    private static double Contrast(double[] a, double[] b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Luminance(double[] rgb)
    {
        static double Lin(double v) => (v /= 255) <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return (0.2126 * Lin(rgb[0])) + (0.7152 * Lin(rgb[1])) + (0.0722 * Lin(rgb[2]));
    }

    private static bool Valid(ThemeColors c) => new[] { c.Primary, c.Accent, c.Background, c.Text }.All(h => h is { Length: 7 } && h[0] == '#' && h.Skip(1).All(char.IsAsciiHexDigit));

    private static double[] Rgb(string hex) => [.. new[] { 1, 3, 5 }.Select(i => (double)int.Parse(hex.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))];
}
