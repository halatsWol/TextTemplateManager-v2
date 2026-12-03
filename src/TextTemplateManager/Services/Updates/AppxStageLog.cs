using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Text.RegularExpressions;

namespace TextTemplateManager.Services.Updates;

/// <summary>Which versions of the app Windows staged, from the AppXDeploymentServer log (readable without admin rights).
/// Needed because a version staged by someone else than the Store queue (Windows Update stages Store apps too, seen
/// 2026-10-21 with automatic Store updates off) never shows in the queue item, and the Store never names the version.</summary>
public static partial class AppxStageLog
{
    public const string LogName = "Microsoft-Windows-AppXDeploymentServer/Operational";

    /// <summary>Events 400/478: property 0 is the operation, property 1 the package full name. The message text is
    /// localized, so it can't be matched: on a German Windows nothing was ever found (2.8.2, 2026-12-03).</summary>
    public const uint StageOperation = 4;

    // <Name>_2.3.2.0_x64__<PublisherId>; the bundle (neutral_~_) has no files of its own to check.
    [GeneratedRegex(@"^(?<name>[^_\s]+)_(?<version>\d+\.\d+\.\d+\.\d+)_[^_\s]*__(?<publisher>[a-z0-9]+)$")]
    private static partial Regex FullNamePattern();

    /// <summary>The version a finished operation on <paramref name="packageFullName"/> staged for the package
    /// <paramref name="name"/> of <paramref name="publisherId"/>, else null.</summary>
    public static Version? ParseStaged(uint operation, string? packageFullName, string name, string publisherId)
    {
        if (operation != StageOperation || string.IsNullOrEmpty(packageFullName)) return null;
        var match = FullNamePattern().Match(packageFullName);
        return match.Success
            && string.Equals(match.Groups["name"].Value, name, StringComparison.OrdinalIgnoreCase)
            && string.Equals(match.Groups["publisher"].Value, publisherId, StringComparison.OrdinalIgnoreCase)
            && Version.TryParse(match.Groups["version"].Value, out var version) ? version : null;
    }

    /// <summary>The versions above <paramref name="running"/> the log says were staged, newest first. Whether each is
    /// still there is the caller's to check. Empty when the log can't be read.</summary>
    public static IReadOnlyList<Version> FindStaged(string name, string publisherId, Version running)
    {
        var found = new SortedSet<Version>(Comparer<Version>.Create((a, b) => b.CompareTo(a)));
        try
        {
            // 400 and 478: an operation that finished (bundle and architecture package).
            var query = new EventLogQuery(LogName, PathType.LogName, "*[System[(EventID=400 or EventID=478)]]");
            using var reader = new EventLogReader(query);
            for (var record = reader.ReadEvent(); record != null; record = reader.ReadEvent())
            {
                using (record)
                {
                    var properties = record.Properties;
                    if (properties.Count < 2 || properties[0].Value is not uint operation) continue;
                    if (ParseStaged(operation, properties[1].Value as string, name, publisherId) is { } version && version > running)
                        found.Add(version);
                }
            }
        }
        catch { }
        return [.. found];
    }
}
