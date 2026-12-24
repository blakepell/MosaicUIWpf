/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

namespace Launcher.Models;

/// <summary>
/// Describes a removed item so the removal can be undone.
/// </summary>
/// <param name="Item">The item that was removed.</param>
/// <param name="Index">The item's position in its folder, or in the launcher when it was not in a folder.</param>
/// <param name="Folder">The folder that held the item.</param>
/// <param name="FolderIndex">The folder's position in the launcher.</param>
public sealed record RemovedItem(LaunchItem Item, int Index, LaunchItem? Folder, int FolderIndex);

/// <summary>
/// Rearranges launch items. Folders hold items but never other folders.
/// </summary>
public static class LauncherLibrary
{
    /// <summary>
    /// Finds the folder that holds an item.
    /// </summary>
    /// <returns>The folder, or <see langword="null"/> when the item is not in a folder.</returns>
    public static LaunchItem? FindFolder(IEnumerable<LaunchItem> root, LaunchItem item)
    {
        return root.FirstOrDefault(x => x.IsFolder && x.Items.Contains(item));
    }

    /// <summary>
    /// Drops an item on another one. A folder receives the item; anything else becomes a new folder with both.
    /// </summary>
    /// <returns>The folder that now holds the item, or <see langword="null"/> when the two cannot be combined.</returns>
    public static LaunchItem? Combine(ObservableCollection<LaunchItem> root, LaunchItem target, LaunchItem item)
    {
        if (ReferenceEquals(target, item) || item.IsFolder || !root.Contains(target))
        {
            return null;
        }

        (FindFolder(root, item)?.Items ?? root).Remove(item);

        if (!target.IsFolder)
        {
            var folder = new LaunchItem { Kind = LaunchItemKind.Folder, Name = "New folder" };
            folder.Items.Add(target);
            root[root.IndexOf(target)] = folder;
            target = folder;
        }

        target.Items.Add(item);
        return target;
    }

    /// <summary>
    /// Removes an item, and its folder when that leaves the folder empty.
    /// </summary>
    /// <returns>What <see cref="Restore"/> needs to undo this, or <see langword="null"/> when the item was not found.</returns>
    public static RemovedItem? Remove(ObservableCollection<LaunchItem> root, LaunchItem item)
    {
        var folder = FindFolder(root, item);
        var parent = folder?.Items ?? root;
        var index = parent.IndexOf(item);

        if (index < 0)
        {
            return null;
        }

        var removed = new RemovedItem(item, index, folder, folder is null ? -1 : root.IndexOf(folder));
        parent.RemoveAt(index);
        RemoveEmptyFolders(root);
        return removed;
    }

    /// <summary>
    /// Puts a removed item back where it was, along with its folder if that is gone.
    /// </summary>
    public static void Restore(ObservableCollection<LaunchItem> root, RemovedItem removed)
    {
        if (removed.Folder is { } folder)
        {
            if (!root.Contains(folder))
            {
                root.Insert(Math.Min(removed.FolderIndex, root.Count), folder);
            }

            folder.Items.Insert(Math.Min(removed.Index, folder.Items.Count), removed.Item);
            return;
        }

        root.Insert(Math.Min(removed.Index, root.Count), removed.Item);
    }

    /// <summary>
    /// Replaces a folder with the items it holds.
    /// </summary>
    public static void Ungroup(ObservableCollection<LaunchItem> root, LaunchItem folder)
    {
        var index = root.IndexOf(folder);

        if (index < 0 || !folder.IsFolder)
        {
            return;
        }

        root.RemoveAt(index);

        foreach (var item in folder.Items.ToList())
        {
            folder.Items.Remove(item);
            root.Insert(index++, item);
        }
    }

    /// <summary>
    /// Moves an item out of its folder to the position after it.
    /// </summary>
    public static void MoveOutOfFolder(ObservableCollection<LaunchItem> root, LaunchItem item)
    {
        if (FindFolder(root, item) is not { } folder)
        {
            return;
        }

        folder.Items.Remove(item);
        root.Insert(root.IndexOf(folder) + 1, item);
        RemoveEmptyFolders(root);
    }

    public static void RemoveEmptyFolders(ObservableCollection<LaunchItem> root)
    {
        for (int i = root.Count - 1; i >= 0; i--)
        {
            if (root[i] is { IsFolder: true, Items.Count: 0 })
            {
                root.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// Finds items by name, best match first. Items in folders are included, and folders themselves are not.
    /// </summary>
    public static IReadOnlyList<LaunchItem> Search(IEnumerable<LaunchItem> root, string? query) => Search(root, query, out _);

    /// <summary>
    /// Finds items by name, best match first, and before them the scripts that the query passes arguments to.
    /// </summary>
    /// <param name="root">The launcher's items.</param>
    /// <param name="query">The text the user typed.</param>
    /// <param name="scripts">The scripts whose whole name the query starts with, followed by a space.</param>
    public static IReadOnlyList<LaunchItem> Search(IEnumerable<LaunchItem> root, string? query, out IReadOnlyList<LaunchItem> scripts)
    {
        var text = query ?? "";
        query = text.Trim();

        if (query.Length == 0)
        {
            scripts = [];
            return [];
        }

        var items = root.SelectMany(x => x.IsFolder ? x.Items : (IEnumerable<LaunchItem>)[x]).ToList();

        // With scripts named "kb" and "kb add", "kb add test" most likely means the second one.
        var named = scripts = items.Where(x => GetArguments(x, text) is not null)
            .OrderByDescending(x => x.Name.Trim().Length)
            .ThenByDescending(x => x.LaunchCount)
            .ToList();

        var matches = items.Except(named)
            .Select(x => (Item: x, Rank: GetRank(x, query)))
            .Where(x => x.Rank >= 0)
            .OrderBy(x => x.Rank)
            .ThenByDescending(x => x.Item.LaunchCount)
            .ThenBy(x => x.Item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Item);

        // An item with exactly the typed name comes first, even when a script's name is the start of it.
        return named.Concat(matches).OrderByDescending(x => string.Equals(x.Name.Trim(), query, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>
    /// Returns what follows a script's name in the text the user typed.
    /// </summary>
    /// <returns>
    /// The arguments, which can be empty, or <see langword="null"/> when the text is not the name of the script and a space.
    /// </returns>
    public static string? GetArguments(LaunchItem item, string text)
    {
        var name = item.Name.Trim();
        text = text.TrimStart();

        return item.Kind == LaunchItemKind.Script && name.Length > 0 && text.Length > name.Length && char.IsWhiteSpace(text[name.Length])
               && text.StartsWith(name, StringComparison.OrdinalIgnoreCase)
            ? text[name.Length..].Trim()
            : null;
    }

    /// <summary>
    /// Returns how well an item matches, where 0 is best and -1 is no match.
    /// </summary>
    private static int GetRank(LaunchItem item, string query)
    {
        const StringComparison ignoreCase = StringComparison.CurrentCultureIgnoreCase;

        if (item.Name.StartsWith(query, ignoreCase))
        {
            return 0;
        }

        var words = item.Name.Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (terms.All(term => words.Any(word => word.StartsWith(term, ignoreCase))))
        {
            return 1;
        }

        // Matches "vsc" to "Visual Studio Code".
        if (string.Concat(words.Select(x => x[0])).StartsWith(query, ignoreCase))
        {
            return 2;
        }

        if (terms.All(term => item.Name.Contains(term, ignoreCase)))
        {
            return 3;
        }

        return item.Kind == LaunchItemKind.File && Path.GetFileName(item.Target).Contains(query, ignoreCase) ? 4 : -1;
    }
}
