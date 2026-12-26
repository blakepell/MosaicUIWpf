/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Text.Json.Serialization;

namespace Launcher.Models;

/// <summary>
/// Specifies what a launch item opens.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<LaunchItemKind>))]
public enum LaunchItemKind
{
    /// <summary>
    /// A program, document, directory, or web address that Windows can open.
    /// </summary>
    File,

    /// <summary>
    /// An installed app that is identified by its application user model ID, such as a Microsoft Store app.
    /// </summary>
    App,

    /// <summary>
    /// A group of other launch items.
    /// </summary>
    Folder,

    /// <summary>
    /// A Mosaic script that the launcher runs itself.
    /// </summary>
    Script,

    /// <summary>
    /// The launcher's own command that edits an item. It is only a search result and is never saved.
    /// </summary>
    EditCommand
}

/// <summary>
/// Specifies how a program's first window opens.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<LaunchWindowState>))]
public enum LaunchWindowState
{
    Normal,
    Minimized,
    Maximized
}

/// <summary>
/// An entry in the launcher: something to open, or a folder of entries.
/// </summary>
public sealed class LaunchItem : ObservableObject
{
    private const int PreviewCount = 4;

    private ImageSource? _icon;
    private bool _iconRequested;
    private int _iconVersion;

    /// <summary>
    /// Initializes a new instance of the <see cref="LaunchItem"/> class.
    /// </summary>
    public LaunchItem()
    {
        this.Items = [];
    }

    public LaunchItemKind Kind
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value))
            {
                this.OnPropertyChanged(nameof(this.IsFolder));
                this.OnPropertyChanged(nameof(this.Description));
            }
        }
    }

    public string Name
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value))
            {
                this.OnPropertyChanged(nameof(this.Summary));
            }
        }
    } = "";

    /// <summary>
    /// Gets or sets an optional second name that searches also find the item by. Folders do not use it.
    /// </summary>
    public string Alias { get; set => this.SetProperty(ref field, value ?? ""); } = "";

    /// <summary>
    /// Gets or sets the keys that open the item while the user works in any program, or <see langword="null"/> when it
    /// has none. Folders do not use it.
    /// </summary>
    [JsonConverter(typeof(OptionalHotKeyJsonConverter))]
    public HotKey? MacroKey { get; set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets or sets the path or address to open, or the application user model ID of an app.
    /// </summary>
    public string Target
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value))
            {
                this.OnPropertyChanged(nameof(this.Description));
            }
        }
    } = "";

    /// <summary>
    /// Gets or sets the source code of a script. It is empty for every other kind of item.
    /// </summary>
    public string Script
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value ?? ""))
            {
                this.OnPropertyChanged(nameof(this.Description));
            }
        }
    } = "";

    /// <summary>
    /// Gets or sets the command line arguments that are passed to the target.
    /// </summary>
    public string Arguments { get; set => this.SetProperty(ref field, value); } = "";

    /// <summary>
    /// Gets or sets the directory the program starts in. When it is empty, the target's own directory is used.
    /// </summary>
    public string WorkingDirectory { get; set => this.SetProperty(ref field, value); } = "";

    public LaunchWindowState WindowState { get; set => this.SetProperty(ref field, value); }

    public bool RunAsAdministrator { get; set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets or sets the icon that a shortcut chose for itself, as a path that can end with a comma and an icon index.
    /// </summary>
    public string? IconLocation { get; set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets or sets the image or icon file the user chose to replace the icon that Windows supplies.
    /// </summary>
    public string? CustomIcon
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value))
            {
                this.OnPropertyChanged(nameof(this.HasCustomIcon));
                this.ReloadIcon();
            }
        }
    }

    /// <summary>
    /// Gets or sets how many times the item was launched.
    /// </summary>
    public int LaunchCount
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value))
            {
                this.OnPropertyChanged(nameof(this.Summary));
            }
        }
    }

    /// <summary>
    /// Gets or sets when the item was last launched, or <see langword="null"/> when it never was.
    /// </summary>
    public DateTimeOffset? LastLaunched
    {
        get;
        set
        {
            if (this.SetProperty(ref field, value))
            {
                this.OnPropertyChanged(nameof(this.Summary));
            }
        }
    }

    public DateTimeOffset DateAdded { get; set; } = DateTimeOffset.Now;

    /// <summary>
    /// Gets or sets the contents of a folder. It is empty for every other kind of item.
    /// </summary>
    public ObservableCollection<LaunchItem> Items
    {
        get;
        set
        {
            if (field is not null)
            {
                field.CollectionChanged -= this.Items_OnCollectionChanged;
            }

            field = value ?? [];
            field.CollectionChanged += this.Items_OnCollectionChanged;
            this.Items_OnCollectionChanged(null, null);
        }
    }

    /// <summary>
    /// Gets the item that an edit command edits, or <see langword="null"/> when the user has not typed which one yet.
    /// </summary>
    [JsonIgnore]
    public LaunchItem? EditTarget { get; init; }

    [JsonIgnore]
    public bool IsFolder => this.Kind == LaunchItemKind.Folder;

    /// <summary>
    /// Gets what the item opens, which is shown under its name in the search results.
    /// </summary>
    [JsonIgnore]
    public string Description => this.Kind switch
    {
        LaunchItemKind.Script => ScriptArguments.IsUsedBy(this.Script) ? "Script. Press Tab to type arguments." : "Script",
        LaunchItemKind.EditCommand => this.EditTarget?.Kind switch
        {
            null => "Type the name of an item to edit it.",
            LaunchItemKind.Script => "Open the script editor",
            LaunchItemKind.Folder => "Open the folder's properties",
            _ => "Open its properties"
        },
        _ => this.Target
    };

    [JsonIgnore]
    public bool HasCustomIcon => !string.IsNullOrEmpty(this.CustomIcon);

    /// <summary>
    /// Gets the items whose icons are drawn on a folder's tile.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<LaunchItem> PreviewItems => this.Items.Take(PreviewCount).ToList();

    /// <summary>
    /// Gets the item's name and a short description of how it was used.
    /// </summary>
    [JsonIgnore]
    public string Summary
    {
        get
        {
            if (this.IsFolder)
            {
                return $"{this.Name}\n{this.Items.Count} {(this.Items.Count == 1 ? "item" : "items")}";
            }

            return this.LaunchCount == 0
                ? $"{this.Name}\nNot launched yet"
                : $"{this.Name}\nLaunched {this.LaunchCount:N0} {(this.LaunchCount == 1 ? "time" : "times")}, last on {this.LastLaunched?.LocalDateTime:g}";
        }
    }

    /// <summary>
    /// Gets or sets a value that indicates whether the user is dragging this item.
    /// </summary>
    [JsonIgnore]
    public bool IsDragging { get; set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets or sets a value that indicates whether dropping now would combine another item with this one.
    /// </summary>
    [JsonIgnore]
    public bool IsDropTarget { get; set => this.SetProperty(ref field, value); }

    /// <summary>
    /// Gets the item's icon. It loads in the background the first time it is read, so it can be <see langword="null"/>.
    /// </summary>
    [JsonIgnore]
    public ImageSource? Icon
    {
        get
        {
            // Every search creates new commands, whose icon would flicker if it loaded in the background.
            if (this.Kind == LaunchItemKind.EditCommand)
            {
                return IconService.EditIcon;
            }

            if (!_iconRequested)
            {
                _iconRequested = true;
                this.LoadIcon();
            }

            return _icon;
        }
    }

    /// <summary>
    /// Reads the icon again, for use after the target or the custom icon changed.
    /// </summary>
    public void ReloadIcon()
    {
        // An icon that nothing has asked for yet is read when a tile first shows it.
        if (_iconRequested)
        {
            this.LoadIcon();
        }
    }

    /// <summary>
    /// Records that the item was launched.
    /// </summary>
    public void RecordLaunch(DateTimeOffset when)
    {
        this.LastLaunched = when;
        this.LaunchCount++;
    }

    /// <summary>
    /// Creates a copy whose properties can be edited without changing this item.
    /// </summary>
    public LaunchItem CreateDraft()
    {
        var draft = new LaunchItem { LaunchCount = this.LaunchCount, LastLaunched = this.LastLaunched, DateAdded = this.DateAdded };
        draft.ApplyDraft(this);
        return draft;
    }

    /// <summary>
    /// Copies the properties the user can edit from another item. The script is not one of them, because it has its own
    /// editor, which can be open and save at the same time.
    /// </summary>
    public void ApplyDraft(LaunchItem draft)
    {
        var targetChanged = this.Target != draft.Target || this.IconLocation != draft.IconLocation;
        this.Kind = draft.Kind;
        this.Name = draft.Name;
        this.Alias = draft.Alias;
        this.MacroKey = draft.MacroKey;
        this.Target = draft.Target;
        this.Arguments = draft.Arguments;
        this.WorkingDirectory = draft.WorkingDirectory;
        this.WindowState = draft.WindowState;
        this.RunAsAdministrator = draft.RunAsAdministrator;
        this.IconLocation = draft.IconLocation;
        this.CustomIcon = draft.CustomIcon;

        if (targetChanged)
        {
            this.ReloadIcon();
        }
    }

    public override string ToString() => this.Name;

    private async void LoadIcon()
    {
        // A slow result for an earlier target must not replace a newer one.
        var version = ++_iconVersion;
        var target = this.Target;
        await ShowAsync();

        // Show the general icon while the website is asked for its own.
        if (version == _iconVersion && IconService.IsLinkIcon(_icon) && WebsiteIcons.IsWebsite(target)
            && await WebsiteIcons.Default.DownloadAsync(target) && version == _iconVersion)
        {
            await ShowAsync();
        }

        async Task ShowAsync()
        {
            var icon = await IconService.GetIconAsync(this.Kind, target, this.IconLocation, this.CustomIcon);
            if (version == _iconVersion)
            {
                _icon = icon;
                this.OnPropertyChanged(nameof(this.Icon));
            }
        }
    }

    private void Items_OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs? e)
    {
        this.OnPropertyChanged(nameof(this.PreviewItems));
        this.OnPropertyChanged(nameof(this.Summary));
    }
}
