using System;
using Microsoft.UI.Xaml.Controls;
using TextTemplateManager.Models;
using TextTemplateManager.Services.Pasting;

namespace TextTemplateManager.Helpers;

/// <summary>Fills a paste mode drop-down and reports what the user picks in it, never what was filled in.</summary>
public sealed class PastePicker
{
    private readonly ComboBox _box;
    private readonly Action<PasteChoice?> _chosen;
    private bool _busy;

    public PastePicker(ComboBox box, Action<PasteChoice?> chosen)
    {
        (_box, _chosen) = (box, chosen);
        box.SelectionChanged += Box_SelectionChanged;
    }

    /// <summary>Shows <paramref name="current"/>; <paramref name="appDefault"/> is the text of the entry for null.</summary>
    public void Show(PasteChoice? current, string? appDefault = null)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var (options, selected) = PasteOptions.For(PasteService.Profiles, current, appDefault);
            _box.Items.Clear();
            foreach (var option in options) _box.Items.Add(new ComboBoxItem { Content = option.Label, Tag = option });
            _box.SelectedIndex = selected;
        }
        finally { _busy = false; }
    }

    // The three paste fields change one after the other, and each change asks for Show again: ignored until all are set.
    private void Box_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_busy || _box.SelectedItem is not ComboBoxItem { Tag: PasteOption option }) return;
        _busy = true;
        try { _chosen(option.Paste); }
        finally { _busy = false; }
    }
}
