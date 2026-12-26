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
    /// The name of the built-in command that edits the item whose name follows it.
    /// </summary>
    private const string EditCommandName = "Edit";

    /// <summary>
    /// Finds the folder that holds an item.
    /// </summary>
    /// <returns>The folder, or <see langword="null"/> when the item is not in a folder.</returns>
    public static LaunchItem? FindFolder(IEnumerable<LaunchItem> root, LaunchItem item)
    {
        return root.FirstOrDefault(x => x.IsFolder && x.Items.Contains(item));
    }

    /// <summary>
    /// Finds the first item that a macro key opens. Items in folders are included.
    /// </summary>
    /// <param name="root">The launcher's items.</param>
    /// <param name="key">The macro key.</param>
    /// <param name="except">An item to leave out, such as the one that is being edited.</param>
    /// <returns>The item, or <see langword="null"/> when no item has the key.</returns>
    public static LaunchItem? FindByMacroKey(IEnumerable<LaunchItem> root, HotKey key, LaunchItem? except = null) =>
        GetLaunchable(root).FirstOrDefault(x => x != except && x.MacroKey == key);

    /// <summary>
    /// Returns the macro keys of all items, each one once.
    /// </summary>
    public static IEnumerable<HotKey> GetMacroKeys(IEnumerable<LaunchItem> root) => GetLaunchable(root).Select(x => x.MacroKey).OfType<HotKey>().Distinct();

    /// <summary>
    /// Returns every item that is not a folder, including those in folders.
    /// </summary>
    private static IEnumerable<LaunchItem> GetLaunchable(IEnumerable<LaunchItem> root) =>
        root.SelectMany(x => x.IsFolder ? x.Items : (IEnumerable<LaunchItem>)[x]);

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
    /// Finds items by name or alias, best match first. Items in folders are included, and folders themselves are not.
    /// </summary>
    public static IReadOnlyList<LaunchItem> Search(IEnumerable<LaunchItem> root, string? query) => Search(root, query, out _);

    /// <summary>
    /// Finds items by name or alias, best match first, and before them the scripts that the query passes arguments to.
    /// The built-in edit command is also found, once for each item that it could edit.
    /// </summary>
    /// <param name="root">The launcher's items.</param>
    /// <param name="query">The text the user typed.</param>
    /// <param name="scripts">The scripts whose whole name or alias the query starts with, followed by a space.</param>
    public static IReadOnlyList<LaunchItem> Search(IEnumerable<LaunchItem> root, string? query, out IReadOnlyList<LaunchItem> scripts)
    {
        var text = query ?? "";
        query = text.Trim();

        if (query.Length == 0)
        {
            scripts = [];
            return [];
        }

        var items = GetLaunchable(root).ToList();

        // With scripts named "kb" and "kb add", "kb add test" most likely means the second one.
        var named = scripts = items.Where(x => GetArguments(x, text) is not null)
            .OrderByDescending(x => GetTypedName(x, text)!.Length)
            .ThenByDescending(x => x.LaunchCount)
            .ToList();

        var matches = FindMatches(items.Except(named), query);
        var results = GetEditQuery(text) is { Length: > 0 } editQuery
            ? named.Concat(FindEditCommands(root, editQuery)).Concat(matches)
            : named.Concat(matches);

        if (EditCommandName.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            // It is last, so an item of the user's that is also named "Edit" wins.
            results = results.Append(new LaunchItem { Kind = LaunchItemKind.EditCommand, Name = EditCommandName });
        }

        // An item with exactly the typed name or alias comes first, even when a script's name is the start of it.
        return results.OrderByDescending(x => x.EditTarget is null && IsNamed(x, query)).ToList();
    }

    /// <summary>
    /// Returns what follows the edit command in the text the user typed.
    /// </summary>
    /// <returns>
    /// The name to look for, which can be empty, or <see langword="null"/> when the text is not the command and a space.
    /// </returns>
    public static string? GetEditQuery(string text)
    {
        text = text.TrimStart();
        return text.Length > EditCommandName.Length && char.IsWhiteSpace(text[EditCommandName.Length])
               && text.StartsWith(EditCommandName, StringComparison.OrdinalIgnoreCase)
            ? text[EditCommandName.Length..].Trim()
            : null;
    }

    /// <summary>
    /// Creates an edit command for every item that matches, best match first. Folders are included, because they also
    /// have properties.
    /// </summary>
    private static IEnumerable<LaunchItem> FindEditCommands(IEnumerable<LaunchItem> root, string query)
    {
        return FindMatches(root.SelectMany(x => x.Items.Prepend(x)), query)
            .OrderByDescending(x => IsNamed(x, query))
            .Select(x => new LaunchItem { Kind = LaunchItemKind.EditCommand, Name = $"{EditCommandName} {x.Name}", EditTarget = x });
    }

    private static IEnumerable<LaunchItem> FindMatches(IEnumerable<LaunchItem> items, string query)
    {
        return items.Select(x => (Item: x, Rank: GetRank(x, query)))
            .Where(x => x.Rank >= 0)
            .OrderBy(x => x.Rank)
            .ThenByDescending(x => x.Item.LaunchCount)
            .ThenBy(x => x.Item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Item);
    }

    private static bool IsNamed(LaunchItem item, string name) => GetNames(item).Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns what follows a script's name or alias in the text the user typed.
    /// </summary>
    /// <returns>
    /// The arguments, which can be empty, or <see langword="null"/> when the text is not the name or alias of the script and
    /// a space.
    /// </returns>
    public static string? GetArguments(LaunchItem item, string text)
    {
        return GetTypedName(item, text) is { } name ? text.TrimStart()[name.Length..].Trim() : null;
    }

    /// <summary>
    /// Returns the text that Tab puts in the search box for a script: its name or alias and a space, followed by any
    /// arguments that were already typed for it. For an edit command it is the command and the name of the item.
    /// </summary>
    /// <param name="script">The script or edit command.</param>
    /// <param name="text">The text the user typed.</param>
    public static string Complete(LaunchItem script, string text)
    {
        if (script.Kind == LaunchItemKind.EditCommand)
        {
            return $"{EditCommandName} {script.EditTarget?.Name.Trim()}";
        }

        var query = text.Trim();
        var names = GetNames(script).ToList();

        // Keep the one the user is typing, and prefer the name when it could be either.
        var name = GetTypedName(script, text)
                   ?? names.Find(x => x.Equals(query, StringComparison.OrdinalIgnoreCase))
                   ?? names.Find(x => x.StartsWith(query, StringComparison.CurrentCultureIgnoreCase))
                   ?? script.Name.Trim();

        return $"{name} {GetArguments(script, text)}";
    }

    /// <summary>
    /// Returns the name and the alias of an item, without the ones that are empty.
    /// </summary>
    private static IEnumerable<string> GetNames(LaunchItem item) => new[] { item.Name.Trim(), item.Alias.Trim() }.Where(x => x.Length > 0);

    /// <summary>
    /// Returns the name or alias of a script that the text starts with, followed by a space. When both fit, the longer
    /// one is what the user most likely means.
    /// </summary>
    private static string? GetTypedName(LaunchItem item, string text)
    {
        text = text.TrimStart();

        return item.Kind != LaunchItemKind.Script ? null : GetNames(item)
            .Where(x => text.Length > x.Length && char.IsWhiteSpace(text[x.Length]) && text.StartsWith(x, StringComparison.OrdinalIgnoreCase))
            .MaxBy(x => x.Length);
    }

    /// <summary>
    /// Returns how well an item matches, where 0 is best and -1 is no match.
    /// </summary>
    private static int GetRank(LaunchItem item, string query)
    {
        var rank = GetNames(item).Select(x => GetRank(x, query)).Where(x => x >= 0).DefaultIfEmpty(-1).Min();

        return rank < 0 && item.Kind == LaunchItemKind.File
               && Path.GetFileName(item.Target).Contains(query, StringComparison.CurrentCultureIgnoreCase)
            ? 4
            : rank;
    }

    /// <summary>
    /// Returns how well a name or an alias matches, where 0 is best and -1 is no match.
    /// </summary>
    private static int GetRank(string name, string query)
    {
        const StringComparison ignoreCase = StringComparison.CurrentCultureIgnoreCase;

        if (name.StartsWith(query, ignoreCase))
        {
            return 0;
        }

        var words = name.Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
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

        return terms.All(term => name.Contains(term, ignoreCase)) ? 3 : -1;
    }
}
