/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using System.Text;
using System.Text.RegularExpressions;

namespace MusicVault.Chords;

public enum SheetFormat { Auto, PlainText, ChordPro }
public enum RowKind { Lyrics, Chords, Section, Comment }
public record SheetRow(RowKind Kind, string Text);
public record ChordMark(int Column, string Symbol);
public record SheetLine(RowKind Kind, string Text, IReadOnlyList<ChordMark>? Marks = null);

/// <summary>Source-relative chord positions, independent of the viewer and catalog.</summary>
public sealed class ChordDocument
{
    private static readonly Regex Chord = new(
        @"^(?<root>[A-G][#b♯♭]?)(?<quality>(?:maj|min|dim|aug|sus|add|omit|no|m|M|Δ|°|ø|[-+(),#b♯♭0-9])*)(?:/(?<bass>[A-G][#b♯♭]?|[0-9]+))?$",
        RegexOptions.NonBacktracking);
    private static readonly Regex Inline = new(@"\[([^\[\]]+)\]");
    private static readonly Regex Directive = new(@"^\{([\w-]+)(?:\s*:\s*(.*?))?\}$");
    private static readonly string[] Sharps = "C C# D D# E F F# G G# A A# B".Split();
    private static readonly string[] Flats = "C Db D Eb E F Gb G Ab A Bb B".Split();
    private readonly List<SheetLine> _lines = [];

    public string? Title { get; private set; }
    public string? Artist { get; private set; }
    public SheetFormat Format { get; private set; }
    public IReadOnlyList<SheetLine> Lines => _lines;

    public static ChordDocument Parse(string source, SheetFormat format = SheetFormat.Auto)
    {
        var lines = source.ReplaceLineEndings("\n").Split('\n');
        if (format == SheetFormat.Auto)
        {
            format = lines.Any(l => Directive.IsMatch(l.Trim()) || Inline.Matches(l).Any(IsChord))
                ? SheetFormat.ChordPro : SheetFormat.PlainText;
        }
        var doc = new ChordDocument { Format = format };
        foreach (var line in lines)
        {
            doc.ParseLine(ExpandTabs(line));
        }
        return doc;
    }

    private static string ExpandTabs(string line)
    {
        if (!line.Contains('\t')) return line;
        var result = new StringBuilder();
        foreach (var c in line)
        {
            if (c == '\t') result.Append(' ', 8 - result.Length % 8);
            else result.Append(c);
        }
        return result.ToString();
    }

    private static bool IsChord(Match match) => Chord.IsMatch(match.Groups[1].Value);

    private void ParseLine(string line)
    {
        var text = line.Trim();
        if (text.StartsWith("##"))
        {
            _lines.Add(new(RowKind.Comment, line));
            return;
        }
        if (Format == SheetFormat.ChordPro)
        {
            var directive = Directive.Match(text);
            var value = directive.Groups[2].Value.Trim();
            switch (directive.Groups[1].Value.ToLowerInvariant())
            {
                case "title": case "t": Title = value; return;
                case "artist": Artist = value; return;
                case "comment": case "c": _lines.Add(new(RowKind.Comment, "## " + value)); return;
                case "soc": case "start_of_chorus":
                    _lines.Add(new(RowKind.Section, value.Length > 0 ? $"[{value}]" : "[Chorus]")); return;
                case "sov": case "start_of_verse":
                    _lines.Add(new(RowKind.Section, value.Length > 0 ? $"[{value}]" : "[Verse]")); return;
                case "eoc": case "end_of_chorus": case "eov": case "end_of_verse": return;
            }
            var marks = new List<ChordMark>();
            var lyrics = new StringBuilder();
            int start = 0;
            foreach (Match match in Inline.Matches(line).Where(IsChord))
            {
                lyrics.Append(line, start, match.Index - start);
                marks.Add(new(lyrics.Length, match.Groups[1].Value));
                start = match.Index + match.Length;
            }
            if (marks.Count > 0)
            {
                lyrics.Append(line[start..]);
                _lines.Add(new(RowKind.Chords, lyrics.ToString(), marks));
                return;
            }
        }
        if (Regex.IsMatch(text, @"^\[[^\[\]]+\]$"))
        {
            _lines.Add(new(RowKind.Section, line));
            return;
        }
        var tokens = Regex.Matches(line, @"\S+");
        if (tokens.Any(m => Chord.IsMatch(m.Value)) &&
            tokens.All(m => Chord.IsMatch(m.Value) || m.Value is "|" or "||" or "/" or "N.C."))
        {
            _lines.Add(new(RowKind.Chords, "", tokens.Select(m => new ChordMark(m.Index, m.Value)).ToArray()));
        }
        else
        {
            _lines.Add(new(RowKind.Lyrics, line));
        }
    }

    internal static string Transpose(string symbol, int steps, bool flats)
    {
        var match = Chord.Match(symbol);
        if (steps % 12 == 0 || !match.Success) return symbol;

        string Shift(string note)
        {
            if (char.IsDigit(note[0])) return note;
            var pitch = Array.IndexOf(Sharps, note[..1]);
            if (note.Length > 1) pitch += note[1] is '#' or '♯' ? 1 : -1;
            return (flats ? Flats : Sharps)[(pitch + steps % 12 + 24) % 12];
        }

        var bass = match.Groups["bass"].Value;
        return Shift(match.Groups["root"].Value) + match.Groups["quality"].Value +
               (bass.Length == 0 ? "" : "/" + Shift(bass));
    }

    public IEnumerable<SheetRow> Render(int steps = 0, bool flats = false, bool sections = true, bool comments = true)
    {
        for (int i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            if ((!sections && line.Kind == RowKind.Section) || (!comments && line.Kind == RowKind.Comment)) continue;
            if (line.Marks == null)
            {
                yield return new(line.Kind, line.Text);
                continue;
            }
            var lyric = line.Text;
            if (lyric.Length == 0 && i + 1 < _lines.Count && _lines[i + 1].Kind == RowKind.Lyrics &&
                !string.IsNullOrWhiteSpace(_lines[i + 1].Text))
                lyric = _lines[++i].Text;

            var chords = new StringBuilder();
            int padding = 0;
            foreach (var mark in line.Marks)
            {
                var column = mark.Column + padding;
                var space = Math.Max(0, chords.Length + 1 - column);
                if (chords.Length > 0 && space > 0)
                {
                    if (column < lyric.Length) lyric = lyric.Insert(column, new string(' ', space));
                    padding += space;
                    column += space;
                }
                chords.Append(' ', column - chords.Length).Append(Transpose(mark.Symbol, steps, flats));
            }
            yield return new(RowKind.Chords, chords.ToString());
            if (!string.IsNullOrWhiteSpace(lyric)) yield return new(RowKind.Lyrics, lyric);
        }
    }

    public string Export(bool markdown, int steps, bool flats, bool sections, bool comments)
    {
        var body = string.Join(Environment.NewLine, Render(steps, flats, sections, comments).Select(r => r.Text));
        if (!markdown) return body;
        var fence = "~~~";
        while (body.Contains(fence)) fence += "~";
        return string.Join(Environment.NewLine, fence, body, fence);
    }
}
