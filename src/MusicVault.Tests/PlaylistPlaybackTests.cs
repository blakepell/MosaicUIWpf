/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Xunit;

namespace MusicVault.Tests;

public class PlaylistPlaybackTests
{
    private static readonly Track Song = new(1, "song.mp3", 0, "Song", "", "", "", 0, 0, 0, false, false);

    [Fact]
    public void JumpUsesTheExactPlaylistOccurrenceEvenAfterReordering()
    {
        var first = new QueueItem(1, Song with { PlaylistEntryId = 10 }) { SourcePlaylistId = 5 };
        var second = new QueueItem(2, Song with { PlaylistEntryId = 11 }) { SourcePlaylistId = 5 };
        var clicked = second.Track with { Position = 1 };

        Assert.Same(second, VaultViewModel.FindPlaylistItem([first, second], clicked, 5));
        Assert.Null(VaultViewModel.FindPlaylistItem([first], clicked, 5));
        Assert.Null(VaultViewModel.FindPlaylistItem([first, second], clicked, 6));
    }

    [Fact]
    public void LibrarySongsMatchOnlyTracksFromTheLoadedPlaylist()
    {
        var item = new QueueItem(1, Song with { PlaylistEntryId = 10 }) { SourcePlaylistId = 5 };

        Assert.Same(item, VaultViewModel.FindPlaylistItem([item], Song, null));
        Assert.Null(VaultViewModel.FindPlaylistItem([item], Song with { Id = 2 }, null));
        Assert.Null(VaultViewModel.FindPlaylistItem([item with { SourcePlaylistId = null }], item.Track, 5));
    }
}
