using System;
using System.Collections.Generic;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Models;

namespace TextTemplateManager.Services.Pasting;

/// <summary>Which missing paste profiles, or composites with missing parts, have had their notice this session: each
/// one once.</summary>
public sealed class MissingProfileNotices
{
    private readonly HashSet<string> _shown = new(StringComparer.Ordinal);

    public bool FirstTime(ProfileSet profiles, PasteChoice paste) =>
        (profiles.Resolve(paste.ProfileId, paste.FallbackId).Missing || profiles.MissingParts(paste.ProfileId).Count > 0)
        && _shown.Add(paste.ProfileId);
}
