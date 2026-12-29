using System;
using System.Threading.Tasks;

namespace TextTemplateManager.Controls;

/// <summary>Reads the editor's content where the app must not wait for it forever (exit, sign-out): a page that hangs
/// never answers. After one read without an answer the next ones are skipped until the page has answered it.</summary>
internal sealed class EditorReadLimit(TimeSpan limit)
{
    private Task? _unanswered;

    /// <summary>What <paramref name="read"/> gives, or null when the page doesn't answer in time.</summary>
    public async Task<string?> ReadAsync(Func<Task<string?>> read)
    {
        if (_unanswered is { IsCompleted: false }) return null;
        var answer = read();
        if (await Task.WhenAny(answer, Task.Delay(limit)) == answer) return await answer;
        _unanswered = answer;
        return null;
    }
}
