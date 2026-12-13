/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using MusicVault.Chords;
using Xunit;

namespace MusicVault.Tests;

public class ChordTests
{
    private const string Song = """
        [Verse]
        C             E
        Ripple in the midnight clouds
        F               C
        No stars on the horizon
        C               E
        Flicker from an old street light
        F                                C
        Attracts the moths who claim the night

        C               E
        Satellites that pass overhead
        F                C
        In the rib caged sky
        C                   E
        If they stop, we’re good as dead
        F                    C
        So then what good am I

        [Chorus]
        E                      F
        ‘Cause I’ve heard from encounters with the past
        Dm                   G
        The creatures gentle glowing never lasts
        E                C
        So won’t someone tell me after all
        F                    G            C
        What happened to the fireflies of Montreal

        [Verse]
        C               E
        Darkness in the alleyway
        F            C
        At least for some
        C              E
        In the sixties flew away
        F                         C
        Left a few, now there are none

        [Chorus]
        E                   F
        But I’ve heard from encounters with the past
        Dm                   G
        The creatures gentle glowing never lasts
        E                C
        So won’t someone tell me after all
        F                    G            C
        What happened to the fireflies of Montreal
        """;

    [Fact]
    public void PlainTextRoundTrips()
    {
        var doc = ChordDocument.Parse(Song);
        Assert.Equal(SheetFormat.PlainText, doc.Format);
        Assert.Equal(4, doc.Lines.Count(l => l.Kind == RowKind.Section));
        Assert.Equal(20, doc.Lines.Count(l => l.Kind == RowKind.Chords));
        Assert.Equal("D             F#", doc.Render(2).ElementAt(1).Text);
        Assert.Equal(Song.ReplaceLineEndings(), doc.Export(false, 0, false, true, true));
        Assert.DoesNotContain("[Verse]", doc.Export(true, 0, false, false, true));
    }

    [Fact]
    public void InlineChordsAndDirectives()
    {
        var doc = ChordDocument.Parse("{t: Example}\n{artist: Test}\n{soc}\n## Capo 2\n[C]Ripple in the [E]midnight clouds\n{eoc}");
        Assert.Equal("Example", doc.Title);
        Assert.Equal("Test", doc.Artist);
        Assert.Equal(SheetFormat.ChordPro, doc.Format);
        Assert.Equal("[Chorus]", doc.Render().First().Text);
        Assert.Equal("~~~\nC             E\nRipple in the midnight clouds\n~~~",
            doc.Export(true, 0, false, false, false).ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("C/E", 2, false, "D/F#")]
    [InlineData("C#m7/G#", -2, true, "Bm7/Gb")]
    [InlineData("Bsus4", 1, false, "Csus4")]
    [InlineData("D7(b9)", -1, true, "Db7(b9)")]
    [InlineData("Bbmaj7", 0, false, "Bbmaj7")]
    [InlineData("C6/9", 1, false, "C#6/9")]
    [InlineData("E♭dim", -1, false, "Ddim")]
    public void Transposition(string input, int steps, bool flats, string expected) =>
        Assert.Equal(expected, ChordDocument.Transpose(input, steps, flats));

    [Fact]
    public void CollisionAndUnknownText()
    {
        var doc = ChordDocument.Parse("C D\nA word\nA day in May\n{unknown: xyz}\nC\tEm");
        var rows = doc.Render(1).ToArray();
        Assert.Equal("C# D#", rows[0].Text);
        Assert.Equal("A  word", rows[1].Text);
        Assert.Equal("A day in May", rows[2].Text);
        Assert.Equal("{unknown: xyz}", rows[3].Text);
        Assert.Equal("C#      Fm", rows[4].Text);
    }

    [Fact]
    public void PageBreaksKeepPairsTogether()
    {
        var rows = ChordDocument.Parse(Song).Render().ToArray();
        for (int height = 3; height < 50; height++)
        {
            var pages = SheetPages.Split(rows, height);
            Assert.Equal(rows, pages.SelectMany(p => p));
            Assert.All(pages, p =>
            {
                Assert.InRange(p.Length, 1, height);
                Assert.Equal(RowKind.Lyrics, p.Last().Kind);
            });
        }
    }
}
