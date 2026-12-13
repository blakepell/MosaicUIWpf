/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

namespace MusicVault.Chords;

internal static class SheetPages
{
    internal static List<SheetRow[]> Split(SheetRow[] rows, int capacity)
    {
        capacity = Math.Max(3, capacity);
        var pages = new List<SheetRow[]>();
        int start = 0;
        while (start < rows.Length)
        {
            int end = Math.Min(start + capacity, rows.Length);
            if (end < rows.Length)
            {
                // Prefer a stanza boundary near the bottom of the page.
                for (int i = end; i > start + capacity * 3 / 4; i--)
                {
                    if (rows[i].Kind == RowKind.Section || string.IsNullOrWhiteSpace(rows[i - 1].Text))
                    {
                        end = i;
                        break;
                    }
                }
                while (end > start && (rows[end - 1].Kind == RowKind.Section ||
                       (rows[end - 1].Kind == RowKind.Chords && rows[end].Kind == RowKind.Lyrics)))
                    end--;
                if (end == start) end = start + capacity;
            }
            pages.Add(rows[start..end]);
            start = end;
        }
        return pages;
    }
}
