using System;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>Snaps a text colour to an output's palette (textColors), for editors that accept only their own colours.
/// Nearest by CIELAB distance, which keeps a bright and a dark red apart where RGB distance would not.</summary>
public static class ColorPalette
{
    /// <summary>The nearest palette colour as the profile writes it; null when a neutral colour is nearer (the text
    /// keeps the editor's default colour). A colour that isn't #rgb or #rrggbb stays as it is.</summary>
    public static string? Snap(string color, TextColors colors)
    {
        if (Lab(color) is not { } target) return color;

        string? best = null;
        double bestDistance = double.MaxValue;
        bool bestNeutral = false;
        foreach (var (candidate, neutral) in colors.Palette.Select(c => (c, false)).Concat(colors.Neutral.Select(c => (c, true))))
        {
            if (Lab(candidate) is not { } lab) continue;
            double dl = target.L - lab.L, da = target.A - lab.A, db = target.B - lab.B;
            double distance = dl * dl + da * da + db * db;
            if (distance < bestDistance) (best, bestDistance, bestNeutral) = (candidate, distance, neutral);
        }
        return bestNeutral ? null : best ?? color;
    }

    // sRGB, D65.
    private static (double L, double A, double B)? Lab(string color)
    {
        string hex = color.TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => new string(c, 2)));
        else if (hex.Length == 8) hex = hex[..6];
        if (hex.Length != 6 || !hex.All(Uri.IsHexDigit)) return null;

        double r = Linear(Convert.ToInt32(hex[..2], 16));
        double g = Linear(Convert.ToInt32(hex[2..4], 16));
        double b = Linear(Convert.ToInt32(hex[4..6], 16));

        double x = F((0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047);
        double y = F(0.2126 * r + 0.7152 * g + 0.0722 * b);
        double z = F((0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883);
        return (116 * y - 16, 500 * (x - y), 200 * (y - z));

        static double Linear(int c)
        {
            double v = c / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16.0 / 116.0;
    }
}
