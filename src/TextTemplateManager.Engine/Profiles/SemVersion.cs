using System;
using System.Globalization;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>A plain MAJOR.MINOR.PATCH version, as profile files write their own version and minAppVersion.</summary>
public readonly record struct SemVersion(int Major, int Minor, int Patch) : IComparable<SemVersion>
{
    public static bool TryParse(string? text, out SemVersion version)
    {
        version = default;
        var parts = text?.Split('.');
        if (parts is not { Length: 3 }) return false;
        var numbers = new int[3];
        for (int i = 0; i < 3; i++)
        {
            // No signs, no spaces, no leading zeros ("01"), as in semver.
            string p = parts[i];
            if (p.Length == 0 || (p.Length > 1 && p[0] == '0') || !p.All(char.IsAsciiDigit)) return false;
            if (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])) return false;
        }
        version = new SemVersion(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    public int CompareTo(SemVersion other) =>
        Major != other.Major ? Major.CompareTo(other.Major)
        : Minor != other.Minor ? Minor.CompareTo(other.Minor)
        : Patch.CompareTo(other.Patch);

    public static bool operator <(SemVersion a, SemVersion b) => a.CompareTo(b) < 0;
    public static bool operator >(SemVersion a, SemVersion b) => a.CompareTo(b) > 0;
    public static bool operator <=(SemVersion a, SemVersion b) => a.CompareTo(b) <= 0;
    public static bool operator >=(SemVersion a, SemVersion b) => a.CompareTo(b) >= 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}
