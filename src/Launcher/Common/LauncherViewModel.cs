/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Argus.Memory;

namespace Launcher.Common;

/// <summary>
/// Holds the launcher's state while it runs. Anything that must outlive the process is in <see cref="AppSettings"/>.
/// </summary>
public sealed class LauncherViewModel : ObservableObject
{
    private LaunchItem? _completedScript;
    private bool _isCompleting;

    public AppSettings Settings { get; } = AppServices.GetRequiredService<AppSettings>();

    public ObservableCollection<LaunchItem> Items => this.Settings.Items;

    public string SearchText
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value))
            {
                // Completing a name keeps the results, so the user can still move to another one.
                if (!_isCompleting)
                {
                    this.UpdateResults();
                }

                this.UpdateArgumentItem();
            }
        }
    } = "";

    public bool IsSearching { get; private set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets the items that match <see cref="SearchText"/>, best match first.
    /// </summary>
    public IReadOnlyList<LaunchItem> Results { get; private set => this.SetProperty(ref field, value); } = [];

    /// <summary>
    /// Gets or sets the search result that is selected.
    /// </summary>
    public LaunchItem? SelectedResult
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value))
            {
                this.UpdateArgumentItem();
            }
        }
    }

    /// <summary>
    /// Gets the selected script or edit command when <see cref="SearchText"/> is its name or alias and a space, so that
    /// the user is typing what it needs. The search box shows its icon.
    /// </summary>
    public LaunchItem? ArgumentItem { get; private set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets or sets a value that indicates whether the launcher stays open when it loses focus. This lasts until it closes.
    /// </summary>
    public bool IsPinned { get; set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets or sets the folder that is open, if any.
    /// </summary>
    public LaunchItem? OpenFolder { get; set => this.SetProperty(ref field, value); }

    public void UpdateResults()
    {
        this.IsSearching = !string.IsNullOrWhiteSpace(this.SearchText);
        var results = LauncherLibrary.Search(this.Items, this.SearchText, out var scripts);

        // Once the user chose a script, what follows its name can only be its arguments.
        if (_completedScript is not null && scripts.Contains(_completedScript))
        {
            this.Results = [_completedScript];
            return;
        }

        _completedScript = null;
        this.Results = results;
    }

    /// <summary>
    /// Replaces the search text with a script's name or alias and a space, which are followed by any arguments that were already
    /// typed for it. An edit command is completed with the name of the item it edits.
    /// </summary>
    public void CompleteScript(LaunchItem script)
    {
        _completedScript = script;

        // An edit command without an item has to look for one.
        _isCompleting = script.Kind != LaunchItemKind.EditCommand || script.EditTarget is not null;
        this.SearchText = LauncherLibrary.Complete(script, this.SearchText);
        _isCompleting = false;
    }

    /// <summary>
    /// Returns what was typed after a script's name or alias, or an empty string when the search text is neither.
    /// </summary>
    public string GetArguments(LaunchItem script) => LauncherLibrary.GetArguments(script, this.SearchText) ?? "";

    private void UpdateArgumentItem()
    {
        var arguments = this.SelectedResult switch
        {
            null => null,
            { Kind: LaunchItemKind.EditCommand } => LauncherLibrary.GetEditQuery(this.SearchText),
            var item => LauncherLibrary.GetArguments(item, this.SearchText)
        };
        this.ArgumentItem = arguments is null ? null : this.SelectedResult;
    }
}
