/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.IO;

namespace MusicVault;

public partial class VaultViewModel
{
    private readonly SemaphoreSlim _scriptTrackSaves = new(1);

    internal async Task<ScriptTrack[]> SearchScriptTracksAsync(string search)
    {
        EnsureScriptCatalogReady();
        var tracks = await _store.TracksAsync(new(CatalogView.AllTracks, search), _lifetime.Token);
        return tracks.Select(track => new ScriptTrack(track)).ToArray();
    }

    internal async Task<Track> FindScriptTrackAsync(long id, string path)
    {
        EnsureScriptCatalogReady();
        var track = await _store.FindTrackAsync(id, _lifetime.Token);
        return track is not null && track.Path == path
            ? track
            : throw new IOException("This track is no longer in the catalog. Search for it again.");
    }

    internal async Task SaveScriptTrackAsync(ScriptTrack draft, bool database, bool file)
    {
        EnsureScriptCatalogReady();
        var token = _lifetime.Token;
        await _scriptTrackSaves.WaitAsync(token);
        try
        {
            var submitted = draft.ReadEdits();
            var edits = draft.Changes(submitted);
            if (edits.IsEmpty)
            {
                return;
            }

            var track = await FindScriptTrackAsync(draft.Id, draft.Path);
            var audit = AuditScriptTrackChanges;
            if (file)
            {
                await AudioTagFile.WriteScriptTagsAsync(track.Path, edits,
                    commit => CommitAudioFileAsync(track, commit, token),
                    (replace, stamp, fileChange) => _store.SaveScriptTrack(
                        track, database ? edits : null, audit, token, stamp, fileChange, replace), token);
            }
            else
            {
                await Task.Run(() => _store.SaveScriptTrack(track, edits, audit, token), token);
            }

            draft.AcceptChanges(submitted);
            await RefreshArtworkAsync(track);
        }
        finally
        {
            _scriptTrackSaves.Release();
        }
    }

    private void EnsureScriptCatalogReady()
    {
        if (!IsReady)
        {
            throw new InvalidOperationException("The Music Vault catalog is still loading.");
        }
    }
}
