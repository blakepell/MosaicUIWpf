/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Mosaic.UI.Wpf.Controls;

namespace MusicVault;

public partial class MainWindow
{
    private bool _artworkRequestActive;

    private void ArtworkMenuOpening(object sender, ContextMenuEventArgs e) =>
        e.Handled = _artworkRequestActive || _editor is not null || _vault.CurrentTrack is null;

    private void PopulateArtworkMenu(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        menu.Items.Clear();
        if (_vault.CurrentTrack is { } track)
        {
            AddSheetAction(menu, track);
            menu.Items.Add(new Separator());
            AddSongArtworkActions(menu, track);
        }
    }

    private void CollectionArtworkMenuOpening(object sender, ContextMenuEventArgs e) =>
        e.Handled = _artworkRequestActive || _editor is not null ||
            (CollectionArtwork.Track is null && CollectionArtwork.Playlist is null);

    private void PopulateCollectionArtworkMenu(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        menu.Items.Clear();
        var playlist = CollectionArtwork.Playlist;
        if (CollectionArtwork.Track is not null || playlist?.CoverPath is not null)
        {
            AddCopyArtworkAction(menu, CollectionArtwork.Track, playlist?.CoverPath);
        }
        if (playlist is not null)
        {
            AddPastePlaylistCoverAction(menu, playlist);
        }
    }

    private void AddCopyArtworkAction(ContextMenu menu, Track? track, string? playlistCoverPath = null) =>
        AddAction(menu, "Copy Album Art", () => RunArtworkRequestAsync(() => _vault.CopyArtworkAsync(track, playlistCoverPath)),
            enabled: !_artworkRequestActive, iconAsset: "picture-48.png");

    private void AddSongArtworkActions(ContextMenu menu, Track track)
    {
        if (Mp3Artwork.Supports(track.Path))
        {
            AddAction(menu, "Download Album Art", () => DownloadArtworkAsync(track),
                enabled: !_artworkRequestActive && _editor is null, iconAsset: "picture-48.png");
        }
        AddAction(menu, "Select Album Art from File", () => RunArtworkRequestAsync(async () =>
        {
            if (SelectCoverArtFile("Select Album Art", "SelectAlbumArt") is { } path)
            {
                await _vault.SaveArtworkFileAsync(track, path);
            }
        }), enabled: !_artworkRequestActive && _editor is null, iconAsset: "picture-48.png");
        AddCopyArtworkAction(menu, track);
        AddAction(menu, "Paste Album Art", () => RunArtworkRequestAsync(() => _vault.PasteArtworkAsync(track)),
            enabled: !_artworkRequestActive && ClipboardHasImage());
    }

    private void AddPastePlaylistCoverAction(ContextMenu menu, Playlist playlist) =>
        AddAction(menu, "Paste Playlist Cover Art", () => RunArtworkRequestAsync(() => _vault.PastePlaylistCoverAsync(playlist)),
            enabled: !_artworkRequestActive && ClipboardHasImage(), iconAsset: "picture-48.png");

    private static bool ClipboardHasImage()
    {
        try
        {
            return Clipboard.ContainsImage();
        }
        catch (ExternalException)
        {
            return false;
        }
    }

    private Task DownloadArtworkAsync(Track track) => RunArtworkRequestAsync(async () =>
    {
        using var lookup = new CancellationTokenSource();
        var picker = new ArtworkPicker();
        var dialog = new ModalDialog
        {
            Title = "Download Album Art",
            Description = string.IsNullOrWhiteSpace(track.Artist) ? track.Title : $"{track.Title} · {track.Artist}",
            Content = picker,
            BlurRadius = 6
        };
        var confirmation = ShowEditorAsync(dialog);
        var results = picker.LoadAsync(track, lookup.Token);
        var accepted = await confirmation;
        lookup.Cancel();
        await results;
        if (accepted == true && picker.SelectedArtwork is { } match)
        {
            await _vault.SaveArtworkAsync(track, match);
        }
    });

    private async Task RunArtworkRequestAsync(Func<Task> action)
    {
        if (_artworkRequestActive || _editor is not null)
        {
            return;
        }

        _artworkRequestActive = true;
        try
        {
            await action();
        }
        finally
        {
            _artworkRequestActive = false;
        }
    }

    private void PrepareContextMenu(object sender, RoutedEventArgs e)
    {
        if (sender is ListBoxItem { ContextMenu: null } row)
        {
            var menu = new ContextMenu();
            menu.Opened += PopulateContextMenu;
            row.ContextMenu = menu;
        }
    }

    private void PopulateContextMenu(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu)
        {
            return;
        }
        menu.Items.Clear();
        var entry = menu.PlacementTarget switch
        {
            ListBoxItem row => row.DataContext,
            SideMenuItemControl { MenuItem: PlaylistMenuItem item } => item.Tag,
            _ => null
        };
        switch (entry)
        {
            case LibraryEntry libraryEntry:
                FillEntryMenu(menu, libraryEntry, showExplorer: ReferenceEquals(Ancestor<ListBox>(menu.PlacementTarget), CatalogList));
                break;
            case Playlist playlist:
                AddAction(menu, "Play playlist", () => _vault.PlayPlaylistCommand.ExecuteAsync(playlist), iconAsset: "play-48.png");
                AddAction(menu, "Rename or edit…", () => EditPlaylistAsync(playlist));
                AddAction(menu, "Select Playlist Cover Art…", () => SelectPlaylistCoverAsync(playlist), iconAsset: "picture-48.png");
                AddPastePlaylistCoverAction(menu, playlist);
                if (playlist.CoverPath is { } coverPath)
                {
                    AddCopyArtworkAction(menu, null, coverPath);
                }
                menu.Items.Add(new Separator());
                AddAction(menu, "Favorite All", () => ConfirmPlaylistFavoritesAsync(playlist, true),
                    enabled: playlist.TrackCount > 0, iconAsset: "favorite-48.png");
                AddAction(menu, "Unfavorite All", () => ConfirmPlaylistFavoritesAsync(playlist, false),
                    enabled: playlist.TrackCount > 0, iconAsset: "favorite-grey-48.png");
                menu.Items.Add(new Separator());
                AddAction(menu, "Delete playlist…", () => DeletePlaylistAsync(playlist), iconAsset: "delete-48.png");
                break;
            case QueueItem item:
                AddAction(menu, "Play", () => _vault.PlayQueueItemCommand.ExecuteAsync(item));
                AddAction(menu, "Remove from queue", () => _vault.RemoveFromQueueCommand.ExecuteAsync(item));
                menu.Items.Add(new Separator());
                FillEntryMenu(menu, item.Track, queueRow: true, showExplorer: true);
                break;
        }
    }

    private void FillEntryMenu(ContextMenu menu, LibraryEntry entry, bool queueRow = false, bool showExplorer = false)
    {
        if (!queueRow)
        {
            AddAction(menu, entry is Album ? "Play album" : "Play", () => _vault.PlayEntryCommand.ExecuteAsync(entry));
        }
        if (entry is Album album)
        {
            AddAction(menu, "Open album", () => _vault.OpenAlbumCommand.ExecuteAsync(album));
        }
        AddAction(menu, "Play next", () => _vault.AddToQueueAsync(entry, next: true));
        AddAction(menu, "Add to queue", () => _vault.AddToQueueAsync(entry, next: false));
        menu.Items.Add(new Separator());

        var playlists = new MenuItem { Header = "Add to playlist" };
        foreach (var playlist in _vault.Playlists)
        {
            AddAction(playlists, playlist.Name.Replace("_", "__"), () => _vault.AddToPlaylistAsync(playlist, entry));
        }
        if (playlists.Items.Count > 0)
        {
            playlists.Items.Add(new Separator());
        }
        AddAction(playlists, "New playlist…", () => CreatePlaylistAsync(entry));
        menu.Items.Add(playlists);

        if (entry is Track track)
        {
            AddSheetAction(menu, track);
            AddAction(menu, track.IsFavorite ? "Remove from favorites" : "Add to favorites",
                () => _vault.ToggleFavoriteAsync(track));
            if (showExplorer)
            {
                AddAction(menu, "Open in Explorer", () => OpenInExplorerAsync(track.Path), iconAsset: "folder-documents-48.png");
            }
        }
        AddAction(menu, entry.Pinned ? "Unpin from home" : "Pin to home", () => _vault.TogglePinAsync(entry));
        AddAction(menu, entry is Track ? "Edit song details…" : "Edit album details…", () => EditEntryAsync(entry));
        menu.Items.Add(new Separator());
        if (entry is Track song)
        {
            AddSongArtworkActions(menu, song);
        }
        else
        {
            AddCopyArtworkAction(menu, entry.Cover);
        }

        if (!queueRow && entry is Track { PlaylistEntryId: > 0 } item && _vault.IsPlaylist)
        {
            menu.Items.Add(new Separator());
            var index = CatalogList.Items.IndexOf(item);
            if (index > 0 && CatalogList.Items[index - 1] is Track previous)
            {
                AddAction(menu, "Move before previous track", () => _vault.MovePlaylistEntryAsync(item, previous, after: false));
            }
            if (index >= 0 && index + 1 < CatalogList.Items.Count && CatalogList.Items[index + 1] is Track next)
            {
                AddAction(menu, "Move after next track", () => _vault.MovePlaylistEntryAsync(item, next, after: true));
            }
            AddAction(menu, "Remove from playlist", () => _vault.RemovePlaylistEntryAsync(item));
        }

        if (entry is Track properties)
        {
            menu.Items.Add(new Separator());
            AddAction(menu, "Properties", () => ShowPropertiesAsync(properties), enabled: _editor is null);
        }
    }

    private async Task OpenInExplorerAsync(string path)
    {
        nint item = 0;
        try
        {
            var parsed = await Task.Run(() =>
            {
                var result = SHParseDisplayName(path, 0, out var itemId, 0, 0);
                return (Result: result, Item: itemId);
            });
            item = parsed.Item;
            Marshal.ThrowExceptionForHR(parsed.Result);
            // Passing one absolute item with a zero count opens its parent and selects the item.
            Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(item, 0, 0, 0));
        }
        catch (Exception ex)
        {
            _vault.Status = $"Could not open the audio file in Explorer. {ex.Message}";
        }
        finally
        {
            Marshal.FreeCoTaskMem(item);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string path, nint bindContext, out nint item,
        uint requestedAttributes, nint attributes);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHOpenFolderAndSelectItems(nint item, uint count, nint children, uint flags);

    private static void AddAction(ItemsControl parent, string title, Func<Task> action, bool enabled = true, string? iconAsset = null)
    {
        var item = new MenuItem { Header = title, IsEnabled = enabled };
        if (iconAsset is not null)
        {
            item.Icon = new Image
            {
                Width = 16,
                Height = 16,
                Source = new BitmapImage(new Uri($"pack://application:,,,/MusicVault;component/Assets/{iconAsset}"))
            };
        }
        item.Click += async (_, _) => await action();
        parent.Items.Add(item);
    }

    private async void CreatePlaylist(object sender, RoutedEventArgs e) => await CreatePlaylistAsync();

    private async Task CreatePlaylistAsync(LibraryEntry? entry = null)
    {
        var values = await EditFieldsAsync("New playlist", "Create", [("Name", ""), ("Description", "")]);
        if (values is not null && await _vault.CreatePlaylistAsync(values[0], values[1]) is { } playlist && entry is not null)
        {
            await _vault.AddToPlaylistAsync(playlist, entry);
        }
    }

    private async void EditCollection(object sender, RoutedEventArgs e)
    {
        if (_vault.ActivePlaylist is { } playlist)
        {
            await EditPlaylistAsync(playlist);
        }
        else if (_vault.ActiveAlbum is { } album)
        {
            await EditEntryAsync(album);
        }
    }

    private async Task EditPlaylistAsync(Playlist playlist)
    {
        var values = await EditFieldsAsync("Edit playlist", "Save",
            [("Name", playlist.Name), ("Description", playlist.Description)]);
        if (values is not null)
        {
            await _vault.EditPlaylistAsync(playlist, values[0], values[1]);
        }
    }

    private async Task SelectPlaylistCoverAsync(Playlist playlist)
    {
        if (SelectCoverArtFile("Select Playlist Cover Art", "SelectPlaylistCover") is { } path)
        {
            await _vault.SavePlaylistCoverAsync(playlist, path);
        }
    }

    private string? SelectCoverArtFile(string title, string dialogKey)
    {
        var picker = new OpenFileDialog
        {
            Title = title,
            Filter = "Image files (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
        };
        return ShowRememberedDialog(picker, dialogKey) ? picker.FileName : null;
    }

    private async Task ConfirmPlaylistFavoritesAsync(Playlist playlist, bool favorite)
    {
        var action = favorite ? "Favorite All" : "Unfavorite All";
        var question = favorite ? $"Add all songs in “{playlist.Name}” to your library favorites?"
            : $"Remove all songs in “{playlist.Name}” from your library favorites?";
        var content = new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap };
        if (await ShowDialogAsync(action, "", action, content) == true)
        {
            await _vault.SetPlaylistFavoritesAsync(playlist, favorite);
        }
    }

    private async void ToggleAlbumPin(object sender, RoutedEventArgs e)
    {
        if (_vault.ActiveAlbum is { } album)
        {
            await _vault.TogglePinAsync(album);
        }
    }

    private async Task EditEntryAsync(LibraryEntry entry)
    {
        if (entry is Track track)
        {
            var number = track.TrackNumber > 0 ? track.TrackNumber.ToString(CultureInfo.InvariantCulture) : "";
            var values = await EditFieldsAsync("Edit song details", "Save",
                [("Title", track.Title), ("Artist", track.Artist), ("Album", track.Album), ("Album artist", track.AlbumArtist),
                    ("Track number", number)],
                "Changes are saved in Music Vault and written to the audio file when its tags are writable.",
                fields => fields[^1].Length == 0 || int.TryParse(fields[^1], NumberStyles.None, CultureInfo.InvariantCulture, out _)
                    ? null : "Enter a whole track number of zero or higher, or leave it blank.");
            if (values is not null)
            {
                var trackNumber = values[^1].Length == 0 ? 0 : int.Parse(values[^1], CultureInfo.InvariantCulture);
                await _vault.EditTrackAsync(track, new(values[0], values[1], values[2], values[3], track.Disc, trackNumber, track.Duration));
            }
        }
        else if (entry is Album album)
        {
            var values = await EditFieldsAsync("Edit album details", "Save", [("Title", album.Title), ("Album artist", album.Artist)],
                "Changes apply to the album’s tracks in Music Vault.");
            if (values is not null)
            {
                await _vault.EditAlbumAsync(album, values[0], values[1]);
            }
        }
    }

    private Task ShowPropertiesAsync(Track track) => _vault.RunUiAsync(async () =>
    {
        var properties = await _vault.LoadTrackPropertiesAsync(track);
        if (_editor is not null)
        {
            return;
        }
        await ShowEditorAsync(new ModalDialog
        {
            Title = "Properties",
            Content = new TrackPropertiesPanel(properties,
                (file, database) => _vault.SaveTrackPropertiesAsync(properties.Track, file, database)),
            MaxWidth = 860,
            BlurRadius = 6
        });
    });

    private async Task DeletePlaylistAsync(Playlist playlist)
    {
        var content = new TextBlock { Text = $"Delete “{playlist.Name}”?", TextWrapping = TextWrapping.Wrap };
        if (await ShowDialogAsync("Delete playlist", "", "Delete", content) == true)
        {
            await _vault.DeletePlaylistAsync(playlist);
        }
    }

    private async Task<string[]?> EditFieldsAsync(string title, string accept, (string Label, string Value)[] fields,
        string description = "", Func<string[], string?>? validate = null)
    {
        var panel = new StackPanel { MinWidth = 330 };
        var boxes = new List<TextBox>();
        foreach (var (label, value) in fields)
        {
            var box = new TextBox { Text = value, Margin = new Thickness(0, 2, 0, 10), Padding = new Thickness(6, 4, 6, 4) };
            AutomationProperties.SetName(box, label);
            panel.Children.Add(new TextBlock { Text = label });
            panel.Children.Add(box);
            boxes.Add(box);
        }
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        AutomationProperties.SetLiveSetting(error, System.Windows.Automation.AutomationLiveSetting.Polite);
        panel.Children.Add(error);
        string[]? result = null;
        var confirmation = ShowDialogAsync(title, description, accept, panel, () =>
        {
            var values = boxes.Select(box => box.Text.Trim()).ToArray();
            if (values[0].Length == 0)
            {
                boxes[0].Focus();
                return false;
            }
            if (validate?.Invoke(values) is { } message)
            {
                error.Text = message;
                error.Visibility = Visibility.Visible;
                boxes[^1].Focus();
                return false;
            }
            result = values;
            return true;
        });
        boxes[0].SelectAll();
        await Dispatcher.InvokeAsync(() => boxes[0].Focus(), System.Windows.Threading.DispatcherPriority.Input);
        return await confirmation == true ? result : null;
    }

    private ModalDialog? _editor;

    private async Task<bool?> ShowDialogAsync(string title, string description, string accept, UIElement form,
        Func<bool>? validate = null)
    {
        if (_editor is not null)
        {
            return null;
        }
        var panel = new StackPanel { MaxWidth = 490 };
        panel.Children.Add(form);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 13, 0, 0)
        };
        panel.Children.Add(buttons);
        var dialog = new ModalDialog { Title = title, Description = description, Content = panel, BlurRadius = 6 };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = accept, Padding = new Thickness(12, 4, 12, 4), IsDefault = true };
        cancel.Click += (_, _) => dialog.Close(false);
        save.Click += (_, _) =>
        {
            if (validate?.Invoke() != false)
            {
                dialog.Close(true);
            }
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        return await ShowEditorAsync(dialog);
    }

    private async Task<bool?> ShowEditorAsync(ModalDialog dialog)
    {
        _editor = dialog;
        try
        {
            return await dialog.ShowAsync(Shell);
        }
        finally
        {
            _editor = null;
        }
    }
}
