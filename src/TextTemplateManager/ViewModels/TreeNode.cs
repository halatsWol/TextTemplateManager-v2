using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using TextTemplateManager.Helpers;
using TextTemplateManager.Models;
using TextTemplateManager.Services.Pasting;

namespace TextTemplateManager.ViewModels;

/// <summary>One row of the main tree: the item, the children shown under it (all of them, or only the
/// search matches) and whether it is expanded. One node per item, kept across refreshes.</summary>
public sealed partial class TreeNode : ObservableObject
{
    public TreeNode(BaseItem item)
    {
        Item = item;
        if (item is Template template)
            template.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(Template.DefaultPasteMode) or nameof(Template.PasteProfile) or nameof(Template.PasteFallback))
                {
                    OnPropertyChanged(nameof(MissingProfile));
                    OnPropertyChanged(nameof(HasMissingProfile));
                }
            };
    }

    public BaseItem Item { get; }

    /// <summary>Set when the template's paste profile isn't installed here; the tree shows it as a badge.</summary>
    public string? MissingProfile => Item is Template t ? PasteOptions.MissingText(PasteService.Profiles, t.Paste, PasteService.AutoText()) : null;

    public bool HasMissingProfile => MissingProfile != null;

    /// <summary>The installed profiles changed: the badge is worked out again.</summary>
    public void RefreshMissingProfile()
    {
        OnPropertyChanged(nameof(MissingProfile));
        OnPropertyChanged(nameof(HasMissingProfile));
    }

    public ObservableCollection<TreeNode> Children { get; } = new();

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>Part of a selection of several items (the tree itself only highlights the focused one).</summary>
    [ObservableProperty]
    public partial bool IsMultiSelected { get; set; }

    public string Icon => ItemIconConverter.For(Item);

    // The tree row's accessible name (what a screen reader announces), instead of the class name.
    public override string ToString() => Item.Title;
}
