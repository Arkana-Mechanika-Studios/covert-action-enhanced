using CovertAction.Content;
using CovertAction.Core.Graphics;
using CovertAction.Drivers;
using CovertAction.Platform;

namespace CovertAction.Drivers.Tests;

/// <summary>
/// The player's HD fonts option (display.hdFonts, D-690) in the graphics driver: the letters it draws are noted, follow the
/// operations that move pixels between pages, and are handed to the host only while the screen still shows them. On the small
/// font the driver's own tests use ('A' two pixels wide, 'B' three, two rows high, a padding column).
/// </summary>
public sealed class HdGlyphRecordTests
{
    private static McgaGraphicsDriver Driver(bool hd = true)
    {
        var colours = new byte[3 * McgaDriverFile.Colours];
        return new McgaGraphicsDriver(new FontSet(McgaGraphicsDriverTests.FontFile), colours) { HdFonts = hd };
    }

    private static RasterPort Port(int page = 0, int x = 0, int y = 0) =>
        new() { PageNr = (short)page, XBgn = (short)x, YBgn = (short)y, Width1 = 319, Length1 = 199, APen = 7, BPen = 1, FontNr = 1 };

    private static (char Letter, int X, int Y, int Colour)[] Shown(McgaGraphicsDriver driver) =>
        [.. driver.HdGlyphs().ToArray().Select(g => ((char)g.Character, g.X, g.Y, (int)g.Foreground))];

    [Fact]
    public void WithTheOptionOffNothingIsRecorded()
    {
        var driver = Driver(hd: false);
        driver.DrawString(Port(), 1, 1, "AB");
        Assert.False(driver.HdFonts);
        Assert.True(driver.HdGlyphs().IsEmpty);
    }

    [Fact]
    public void TheOptionDoesNotChangeAPixelOfThePicture()
    {
        var (off, on) = (Driver(hd: false), Driver());
        foreach (var driver in new[] { off, on })
        {
            var port = Port();
            driver.DrawString(port, 1, 1, "AB\u0085A");
            port.DrawMode = 1;
            driver.DrawString(port, 20, 20, "BA");
        }
        Assert.Equal(off.Pages[0], on.Pages[0]);
    }

    [Fact]
    public void EachLetterIsRecordedWithItsPlaceAndTheColourItWasDrawnIn()
    {
        var driver = Driver();
        driver.DrawString(Port(x: 10, y: 20), 1, 2, "AB\u0085A");
        // the pen moves by each letter's width and the padding column: 3, then 4; a colour code of 128 + 5 changes the colour
        Assert.Equal([('A', 11, 22, 7), ('B', 14, 22, 7), ('A', 18, 22, 5)], Shown(driver));
        var glyph = driver.HdGlyphs()[1];
        Assert.Equal((1, 3, 4, false), (glyph.Font, glyph.Width, glyph.Advance, glyph.Opaque));
        Assert.Equal([0b1010_0000_0000_0000, 0b1110_0000_0000_0000], glyph.Ink.Select(row => (int)row));
    }

    [Fact]
    public void AnOpaqueTextRecordsItsBackgroundAndReplacesTheLettersItCovers()
    {
        var driver = Driver();
        driver.DrawString(Port(), 0, 0, "A");
        var port = Port();
        port.DrawMode = 1;
        driver.DrawString(port, 0, 0, "B");
        var shown = driver.HdGlyphs();
        Assert.Equal(1, shown.Length);
        Assert.Equal(('B', true, (byte)1), ((char)shown[0].Character, shown[0].Opaque, shown[0].Background));
    }

    [Fact]
    public void ALetterDrawnAgainInTheSamePlaceIsKeptOnce()
    {
        var driver = Driver();
        for (var i = 0; i < 5; i++)
        {
            driver.DrawString(Port(), 3, 3, "AB");
        }
        Assert.Equal(2, driver.HdGlyphs().Length);
    }

    [Fact]
    public void ATextClippedAtTheWindowIsNotRecorded()
    {
        var driver = Driver();
        driver.DrawString(Port(), 0, -1, "A");
        Assert.True(driver.HdGlyphs().IsEmpty);
    }

    // ---- what is under the letters ----

    private static void Pattern(McgaGraphicsDriver driver, int page = 0)
    {
        for (var i = 0; i < driver.Pages[page].Length; i++)
        {
            driver.Pages[page][i] = (byte)(20 + i % 11);
        }
    }

    private static byte[] Underneath(byte[] before, HdGlyph glyph)
    {
        var under = new List<byte>();
        for (var row = 0; row < glyph.Ink.Length; row++)
        {
            for (var column = 0; column < glyph.Width; column++)
            {
                if ((glyph.Ink[row] << column & 0x8000) != 0)
                {
                    under.Add(before[(glyph.Y + row) * McgaGraphicsDriver.Width + glyph.X + column]);
                }
            }
        }
        return [.. under];
    }

    [Fact]
    public void EachLetterKeepsThePicturesPixelsUnderItsInk()
    {
        var driver = Driver();
        Pattern(driver);
        var before = (byte[])driver.Pages[0].Clone();
        driver.DrawString(Port(), 5, 6, "AB");
        var shown = driver.HdGlyphs().ToArray();
        Assert.Equal(2, shown.Length);
        Assert.All(shown, g => Assert.Equal(Underneath(before, g), g.Under));
    }

    [Fact]
    public void AnOpaqueLetterHasItsBackgroundUnderItsInk()
    {
        var driver = Driver();
        Pattern(driver);
        var port = Port();
        port.DrawMode = 1;
        driver.DrawString(port, 5, 6, "B");
        Assert.All(driver.HdGlyphs()[0].Under!, u => Assert.Equal(1, u));
    }

    [Fact]
    public void ALetterDrawnOverAnotherLettersInkTakesTheOlderLettersUnderPixels()
    {
        var driver = Driver();
        Pattern(driver);
        var before = (byte[])driver.Pages[0].Clone();
        // the same label twice: the second time the pixels under the ink are the first label's, which the record did not keep
        driver.DrawString(Port(), 5, 6, "AB");
        driver.DrawString(Port(), 5, 6, "AB");
        // and a letter that only partly lies over a letter: 'B' one pixel to the right of the 'A' of an earlier text
        driver.DrawString(Port(), 40, 30, "A");
        driver.DrawString(Port(), 41, 30, "B");
        var shown = driver.HdGlyphs().ToArray();
        Assert.Equal(4, shown.Length);
        Assert.All(shown, g => Assert.Equal(Underneath(before, g), g.Under));
    }

    [Fact]
    public void TheUnderPixelsGoWithALetterThatIsCopied()
    {
        var driver = Driver();
        Pattern(driver, 1);
        var before = (byte[])driver.Pages[1].Clone();
        driver.DrawString(Port(page: 1), 5, 6, "AB");
        driver.CopyRect(Port(page: 1), 0, 0, 40, 20, Port(page: 0), 30, 50);
        // the copied letter's under pixels are those of the page it was drawn on, not of the place it was copied to
        var glyph = driver.HdGlyphs()[0];
        Assert.Equal(Underneath(before, glyph with { X = glyph.X - 25, Y = glyph.Y - 44 }), glyph.Under);
    }

    [Fact]
    public void RecolouringTheBackgroundOfALetterChangesTheUnderPixelsToo()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "AB");
        // a highlight bar painted behind the text: the colour under the ink (0) becomes 3 everywhere in the rectangle
        driver.RecolorRect(Port(), 0, 0, 40, 20, 0, 3);
        Assert.All(driver.HdGlyphs().ToArray(), g => Assert.All(g.Under!, u => Assert.Equal(3, u)));
    }

    [Fact]
    public void EachCallHasItsOwnNumberAndTheLettersOfOneCallShareIt()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "AB");
        driver.DrawString(Port(), 30, 6, "AB");
        var calls = driver.HdGlyphs().ToArray().Select(g => g.Call).ToArray();
        Assert.Equal(calls[0], calls[1]);
        Assert.Equal(calls[2], calls[3]);
        Assert.NotEqual(calls[0], calls[2]);
    }

    [Fact]
    public void ALetterDrawnAgainStillJoinsTheWordItIsIn()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "AB");
        // the first letter of the line is drawn again (a field redrawn in part): its record moves to the end of the list
        driver.DrawString(Port(), 5, 6, "A");
        var shown = driver.HdGlyphs().ToArray();
        Assert.Equal(2, shown.Length);
        Assert.Equal(shown[0].Word, shown[1].Word);
        Assert.Equal([5, 8], shown.Select(g => g.X));
    }

    // ---- what is forwarded ----

    [Fact]
    public void ALetterOnAnotherPageIsNotShownUntilItsPixelsAreCopiedToTheScreen()
    {
        var driver = Driver();
        driver.DrawString(Port(page: 1), 5, 6, "AB");
        Assert.True(driver.HdGlyphs().IsEmpty);
        driver.CopyRect(Port(page: 1), 0, 0, 40, 20, Port(page: 0), 30, 50);
        Assert.Equal([('A', 35, 56, 7), ('B', 38, 56, 7)], Shown(driver));
    }

    [Fact]
    public void CopyRectTakesOnlyTheLettersInsideTheRectangle()
    {
        var driver = Driver();
        driver.DrawString(Port(page: 1), 5, 6, "A");
        driver.DrawString(Port(page: 1), 100, 6, "B");
        driver.CopyRect(Port(page: 1), 0, 0, 50, 20, Port(page: 0), 0, 0);
        Assert.Equal([('A', 5, 6, 7)], Shown(driver));
    }

    [Fact]
    public void CopyRectOverALetterTakesItAwayAndTheLetterOfTheSourceReplacesIt()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "B");
        driver.CopyRect(Port(page: 1), 0, 0, 40, 20, Port(page: 0), 0, 0);
        Assert.True(driver.HdGlyphs().IsEmpty);
    }

    [Fact]
    public void CopySpansCarriesTheLettersTheSpansHoldWholeAndRestoreTrackedSpansDoesToo()
    {
        var driver = Driver();
        driver.DrawString(Port(page: 1), 5, 6, "AB");
        var (left, right) = (new ushort[220], new ushort[220]);
        Array.Fill(left, ushort.MaxValue);
        // rows 6 and 7 from column 5 to 9: 'A' and the first column of 'B' lie in them, 'B' is cut by the span's end
        foreach (var row in new[] { 6, 7 })
        {
            (left[row], right[row]) = (5, 9);
        }
        driver.CopySpans(1, 0, 6, 7, left, right);
        Assert.Equal([('A', 5, 6, 7)], Shown(driver));
        foreach (var row in new[] { 6, 7 })
        {
            right[row] = 12;
        }
        driver.CopySpans(1, 0, 6, 7, left, right);
        Assert.Equal([('A', 5, 6, 7), ('B', 8, 6, 7)], Shown(driver));

        // the library's restore of what a moving image covered is a copy of spans
        var other = Driver();
        other.DrawString(Port(page: 1), 5, 6, "A");
        other.DrawImageTracked(Port(page: 0), 4, 5, other.CutImage(1, 40, 40, 8, 4));
        Assert.True(other.HdGlyphs().IsEmpty);
        other.RestoreTrackedSpans(1, 0);
        Assert.Equal([('A', 5, 6, 7)], Shown(other));
    }

    [Fact]
    public void AnImageCarriesTheLettersOfTheAreaItWasCut()
    {
        var driver = Driver();
        driver.DrawString(Port(page: 1), 10, 10, "AB");
        var image = driver.CutImage(1, 8, 8, 16, 8)!;
        driver.DrawImageUntracked(Port(page: 0, x: 100, y: 50), 4, 3, image);
        // cut at (8, 8): 'A' lies at (2, 2) in it, and the image goes to (104, 53) of the page
        Assert.Equal([('A', 106, 55, 7), ('B', 109, 55, 7)], Shown(driver));
    }

    [Fact]
    public void AnImageDrawnPartlyOutsideItsWindowKeepsOnlyTheLettersItDrawsWhole()
    {
        var driver = Driver();
        driver.DrawString(Port(page: 1), 10, 10, "AB");
        var image = driver.CutImage(1, 8, 8, 16, 8)!;
        // clipped by the window's left edge: the first two columns of the image are not drawn, and 'A' (from column 2) still is
        var port = Port(page: 0);
        port.XBgn = 0;
        driver.DrawImageUntracked(port, -2, 20, image);
        Assert.Equal([('A', 0, 22, 7), ('B', 3, 22, 7)], Shown(driver));
        var narrow = Port(page: 0);
        narrow.Width1 = 3;
        var other = Driver();
        other.DrawString(Port(page: 1), 10, 10, "AB");
        other.DrawImageUntracked(narrow, 0, 0, other.CutImage(1, 8, 8, 16, 8));
        // 'B' lies beyond the window's right edge: not drawn, so not shown
        Assert.Equal([('A', 2, 2, 7)], Shown(other));
    }

    [Fact]
    public void FillingOrClearingAPageTakesTheLettersAway()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "AB");
        driver.FillRect(Port(), 0, 0, 60, 30, 0);
        Assert.True(driver.HdGlyphs().IsEmpty);

        driver.DrawString(Port(), 5, 6, "AB");
        driver.FillPage(0, 0);
        Assert.True(driver.HdGlyphs().IsEmpty);
    }

    [Fact]
    public void RecolouringTheAreaOfALetterChangesTheColourItIsDrawnIn()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "AB");
        driver.RecolorRect(Port(), 0, 0, 100, 100, 7, 9);
        Assert.Equal([('A', 5, 6, 9), ('B', 8, 6, 9)], Shown(driver));
    }

    [Fact]
    public void ShowPageBringsThePagesLettersToTheScreen()
    {
        var driver = Driver();
        driver.DrawString(Port(), 1, 1, "A");
        driver.DrawString(Port(page: 2), 7, 7, "B");
        driver.ShowPage(2);
        Assert.Equal([('B', 7, 7, 7)], Shown(driver));
    }

    [Fact]
    public void APageGivenAnotherBufferShowsTheLettersOfThatBuffer()
    {
        var driver = Driver();
        var buffer = driver.AllocPageBuffer(1);
        driver.SetPageBuffer(2, buffer);
        driver.DrawString(Port(page: 2), 7, 7, "B");
        Assert.True(driver.HdGlyphs().IsEmpty);
        driver.SetPageBuffer(0, buffer);
        driver.FreePageBuffer(2);
        Assert.Equal([('B', 7, 7, 7)], Shown(driver));
    }

    // ---- what the records do not follow is caught when the screen is shown ----

    [Fact]
    public void ALetterWhoseInkIsOverwrittenIsNotShown()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "AB");
        // a pixel put by a write the records do not follow: a line across the first letter
        driver.DrawLinePort(Port(), 4, 6, 7, 6, 3);
        // 'A' and 'B' are one word, and a word is shown whole or not at all
        Assert.True(driver.HdGlyphs().IsEmpty);
    }

    [Fact]
    public void ALetterNotOnTheScreenTakesItsWholeWordAndOnlyItsWordWithIt()
    {
        var driver = Driver();
        // "AB" and the "A" after it (drawn by another call, the pen where the first left it) are one word; the "B" further on is another
        driver.DrawString(Port(), 5, 6, "AB");
        driver.DrawString(Port(), 12, 6, "A");
        driver.DrawString(Port(), 30, 6, "B");
        var shown = driver.HdGlyphs().ToArray();
        Assert.Equal([true, true, true, false], shown.Select(g => g.Word == shown[0].Word));
        driver.DrawLinePort(Port(), 12, 6, 12, 6, 3);
        Assert.Equal([('B', 30, 6, 7)], Shown(driver));
    }

    [Fact]
    public void LettersOnAnotherLineOrInAnotherColourAreAnotherWord()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "A\u0085A");
        driver.DrawString(Port(), 5, 20, "A");
        Assert.Equal(3, driver.HdGlyphs().ToArray().Select(g => g.Word).Distinct().Count());
    }

    [Fact]
    public void ALetterWhosePixelsAreWipedByAPictureLineIsNotShown()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "AB");
        var line = new byte[320];
        driver.PutPicLine(line, 0, 6, 0, 320);
        Assert.True(driver.HdGlyphs().IsEmpty);
        // and one a different colour comes back to is not the letter either
        Array.Fill(line, (byte)7);
        driver.PutPicLine(line, 0, 6, 0, 320);
        driver.PutPicLine(line, 0, 7, 0, 320);
        Assert.Equal(2, driver.HdGlyphs().Length);
    }

    [Fact]
    public void AClearedScreenHasNoLetters()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "AB");
        driver.SubCode0208(0x13);
        Assert.True(driver.HdGlyphs().IsEmpty);
    }

    [Fact]
    public void ATextDrawnOverOnTheBackPageDoesNotShowThroughAfterTheCopy()
    {
        var driver = Driver();
        driver.DrawString(Port(), 5, 6, "AB");
        driver.DrawString(Port(page: 1), 5, 6, "BA");
        driver.CopyRect(Port(page: 1), 0, 0, 40, 20, Port(page: 0), 0, 0);
        Assert.Equal([('B', 5, 6, 7), ('A', 9, 6, 7)], Shown(driver));
    }
}
