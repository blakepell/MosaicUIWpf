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
    public AppSettings Settings { get; } = AppServices.GetRequiredService<AppSettings>();

    public ObservableCollection<LaunchItem> Items => this.Settings.Items;

    public string SearchText
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value))
            {
                this.UpdateResults();
            }
        }
    } = "";

    public bool IsSearching { get; private set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets the items that match <see cref="SearchText"/>, best match first.
    /// </summary>
    public IReadOnlyList<LaunchItem> Results { get; private set => this.SetProperty(ref field, value); } = [];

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
        this.Results = LauncherLibrary.Search(this.Items, this.SearchText);
    }
}
