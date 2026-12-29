using System;
using System.Threading.Tasks;
using TextTemplateManager.Controls;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>Reading the editor's content before the app closes: a page that hangs must not keep it open.</summary>
public class EditorReadLimitTests
{
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task An_answer_in_time_is_returned()
    {
        var limit = new EditorReadLimit(Long);
        Assert.Equal("<p>a</p>", await limit.ReadAsync(() => Task.FromResult<string?>("<p>a</p>")));
    }

    [Fact]
    public async Task A_page_that_does_not_answer_gives_no_content()
    {
        var limit = new EditorReadLimit(TimeSpan.FromMilliseconds(20));
        var page = new TaskCompletionSource<string?>();
        Assert.Null(await limit.ReadAsync(() => page.Task).WaitAsync(Long));
    }

    [Fact]
    public async Task A_page_that_hangs_is_not_asked_again_until_it_has_answered()
    {
        var limit = new EditorReadLimit(TimeSpan.FromMilliseconds(20));
        var page = new TaskCompletionSource<string?>();
        await limit.ReadAsync(() => page.Task).WaitAsync(Long);

        int asked = 0;
        Task<string?> Read() { asked++; return Task.FromResult<string?>("<p>b</p>"); }
        Assert.Null(await limit.ReadAsync(Read));
        Assert.Equal(0, asked);

        page.SetResult("<p>late</p>");
        Assert.Equal("<p>b</p>", await limit.ReadAsync(Read));
        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task Two_reads_at_once_both_get_their_answer()
    {
        var limit = new EditorReadLimit(Long);
        TaskCompletionSource<string?> first = new(), second = new();
        var a = limit.ReadAsync(() => first.Task);
        var b = limit.ReadAsync(() => second.Task);
        first.SetResult("a");
        second.SetResult("b");
        Assert.Equal(("a", "b"), (await a, await b));
    }
}
