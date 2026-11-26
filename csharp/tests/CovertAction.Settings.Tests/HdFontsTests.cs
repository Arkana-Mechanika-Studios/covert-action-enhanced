using CovertAction.Host.Sdl;
using CovertAction.Platform;
using CovertAction.Settings.Drawing;
using Item = CovertAction.Settings.LauncherScreen.Item;
using Part = CovertAction.Settings.LauncherScreen.Part;

namespace CovertAction.Settings.Tests;

/// <summary>
/// The player option "HD fonts" (display.hdFonts, divergence D-690): its setting, its row on the launcher's General tab, and the
/// text layer the SDL host draws over the picture (the 320x200 picture itself is the game's, unchanged).
/// </summary>
public sealed class HdFontsTests
{
    private const string Game = "C:/Game";

    // ---- the setting ----

    [Fact]
    public void TheOptionIsOffByDefaultAndTheTemplateAsksForNothing()
    {
        foreach (var settings in new[] { new GameSettings(), SettingsFile.Parse(SettingsFile.Template).Settings })
        {
            Assert.False(StartSettings.Resolve(CommandLine.Parse([]), _ => null, settings).HdFonts);
        }
        Assert.Empty(SettingsFile.Parse(SettingsFile.Template).Problems);
    }

    [Fact]
    public void TheKeyIsReadFromTheFileAndAWrongValueIsReported()
    {
        var file = SettingsFile.Parse("""{ "display": { "hdFonts": true } }""");
        Assert.Empty(file.Problems);
        Assert.True(StartSettings.Resolve(CommandLine.Parse([]), _ => null, file.Settings).HdFonts);
        Assert.NotEmpty(SettingsFile.Parse("""{ "display": { "hdFonts": "yes" } }""").Problems);
    }

    [Fact]
    public void TheCommandLineSwitchesItOnAndOffOverTheFile()
    {
        var on = SettingsFile.Parse("""{ "display": { "hdFonts": true } }""").Settings;
        var off = StartSettings.Resolve(CommandLine.Parse(["--no-hd-fonts"]), _ => null, on);
        Assert.False(off.HdFonts);
        Assert.Equal("the command line (--no-hd-fonts)", off.FixedKeys["display.hdFonts"]);
        var cli = StartSettings.Resolve(CommandLine.Parse(["--hd-fonts"]), _ => null, new GameSettings());
        Assert.True(cli.HdFonts);
        Assert.Equal("the command line (--hd-fonts)", cli.FixedKeys["display.hdFonts"]);
        Assert.Null(CommandLine.Parse([]).HdFonts);
    }

    [Fact]
    public void TheScreenshotOptionsAreRead()
    {
        var cli = CommandLine.Parse(["--screenshot", "a.png", "--screenshot-frame", "12"]);
        Assert.Equal(("a.png", 12), (cli.Screenshot, cli.ScreenshotFrame));
        Assert.Equal(240, CommandLine.Parse(["--screenshot", "a.png"]).ScreenshotFrame);
        Assert.Null(CommandLine.Parse([]).Screenshot);
        Assert.NotNull(CommandLine.Parse(["--screenshot-frame", "0"]).Error);
    }

    // ---- the launcher's row ----

    private static LauncherContext Context(GameSettings? settings = null)
    {
        settings ??= new GameSettings { GameFolder = Game };
        var start = StartSettings.Resolve(CommandLine.Parse([]), _ => null, settings);
        return new LauncherContext(settings, start, "0.1.0", LauncherReason.Asked, null, LauncherHost.FontBytes(),
            folder => folder.Replace('\\', '/').TrimEnd('/') == Game ? Game : null,
            () => [],
            folder => new RomStatus(folder ?? "C:/Program/MT32_ROMS", false, false),
            "C:/Users/player/AppData/Local/CovertAction/Saves",
            null,
            "# Covert Action 0.1.0\n## Getting started\n",
            "C:/Program/covertaction.settings.json");
    }

    private sealed class Surface : ILauncherSurface
    {
        public (int Width, int Height)? DisplaySize => (1920, 1080);

        public void Present(ReadOnlySpan<uint> pixels, int width, int height)
        {
        }

        public IReadOnlyList<LauncherInput> Wait(TimeSpan? timeout) => [new CloseRequested()];

        public string? Clipboard() => null;

        public Func<string, string, string?>? PickFolder => null;
    }

    private static (LauncherScreen Screen, LauncherModel Model, Canvas Canvas) Open(LauncherContext context)
    {
        var surface = new Surface();
        var model = new LauncherModel(context, surface.DisplaySize);
        var screen = new LauncherScreen(model, context, surface);
        var canvas = new Canvas(LauncherScreen.DesignWidth, LauncherScreen.DesignHeight);
        screen.Render(canvas);
        return (screen, model, canvas);
    }

    private static void Click(LauncherScreen screen, Canvas canvas, Item item)
    {
        var area = screen.Area(item, Part.Row);
        var (x, y) = (area.X + area.Width / 2, area.Y + area.Height / 2);
        _ = screen.Handle(new PointerPressed(x, y)) ?? screen.Handle(new PointerReleased(x, y));
        screen.Render(canvas);
    }

    [Fact]
    public void TheGeneralTabHasTheRowBesideTheDisplayRowsAndSavesItsChange()
    {
        var (screen, model, canvas) = Open(Context());
        Assert.True(screen.Shown(Item.HdFonts));
        Assert.True(screen.Area(Item.HdFonts).Y > screen.Area(Item.Scaling).Y);
        Assert.True(screen.Area(Item.HdFonts).Y < screen.Area(Item.Sound).Y);
        Assert.False(model.HdFonts);

        Click(screen, canvas, Item.HdFonts);
        Assert.True(model.HdFonts);
        var changes = model.Changes();
        Assert.Equal(["display.hdFonts"], changes.Keys);
        var saved = SettingsFile.Parse(SettingsFileEdits.Set(SettingsFile.Template, changes)).Settings;
        Assert.True(StartSettings.Resolve(CommandLine.Parse([]), _ => null, saved).HdFonts);

        Click(screen, canvas, Item.HdFonts);
        Assert.False(model.HdFonts);
        Assert.Empty(model.Changes());
    }

    [Fact]
    public void TheRowHasItsTooltipAndItStaysInsideThePanel()
    {
        var (screen, _, canvas) = Open(Context());
        var area = screen.Area(Item.HdFonts);
        screen.Handle(new PointerMoved(area.X + 2, area.Y + 2));
        screen.Render(canvas);
        Assert.Contains("TrueType", screen.DetailsShown, StringComparison.Ordinal);
        Assert.Contains("D-690", screen.DetailsShown, StringComparison.Ordinal);
        var panel = LauncherScreen.SettingsPanel;
        Assert.All(screen.Blocks, b => Assert.True(panel.Holds(b.Area), $"{b.What} at {b.Area} is outside the panel {panel}"));
    }

    [Fact]
    public void TheModelReadsTheSavedValueBack()
    {
        var (_, model, _) = Open(Context(new GameSettings { GameFolder = Game, HdFonts = true }));
        Assert.True(model.HdFonts);
        Assert.Empty(model.Changes());
    }

    // ---- the text layer ----

    private const int Paper = 1, InkColour = 2;

    /// <summary>The ink of a capital H in a box of 5 columns and 6 rows.</summary>
    private static readonly ushort[] CapitalH = [0x8800, 0x8800, 0x8800, 0xF800, 0x8800, 0x8800];

    private static (byte[] Pixels, uint[] Palette, HdGlyph[] Glyphs) Frame(int font = 3, bool words = false)
    {
        var pixels = new byte[320 * 200];
        Array.Fill(pixels, (byte)Paper);
        var palette = new uint[256];
        palette[Paper] = 0x203040;
        palette[InkColour] = 0xE0E060;
        var glyphs = new List<HdGlyph>();
        // letters at every offset of a few pixels, so that their cells fall on every kind of boundary between window pixels
        for (var line = 0; line < 12; line++)
        {
            for (var i = 0; i < 6; i++)
            {
                int x = 3 + line % 7 + i * 6, y = 4 + line * 15;
                glyphs.Add(new HdGlyph(font, (byte)'H', x, y, InkColour, false, 0, 6, 5, CapitalH, words ? line + 1 : 0, Under: Under(CapitalH, Paper)));
                for (var row = 0; row < CapitalH.Length; row++)
                {
                    for (var column = 0; column < 5; column++)
                    {
                        if ((CapitalH[row] << column & 0x8000) != 0)
                        {
                            pixels[(y + row) * 320 + x + column] = InkColour;
                        }
                    }
                }
            }
        }
        return (pixels, palette, [.. glyphs]);
    }

    /// <summary>The under pixels of a letter's ink, all one colour.</summary>
    private static byte[] Under(ushort[] ink, int colour) => Enumerable.Repeat((byte)colour, ink.Sum(row => System.Numerics.BitOperations.PopCount(row))).ToArray();

    /// <summary>The window columns where the layer is clearly inked (alpha from a half up).</summary>
    private static int[] InkedColumns(uint[] layer, int width, int height) =>
        [.. Enumerable.Range(0, width).Where(x => Enumerable.Range(0, height).Any(y => layer[y * width + x] >> 24 >= 0x80))];

    private static HdTextLayer Layer(HdFontSet fonts) => new(fonts.Font);

    [Theory]
    [InlineData(1280, 960, 3)]
    [InlineData(1013, 760, 3)]
    [InlineData(1366, 1024, 3)]
    [InlineData(1021, 766, 3)]
    [InlineData(1920, 1440, 3)]
    [InlineData(800, 600, 3)]
    [InlineData(1280, 960, 1)]
    [InlineData(1013, 760, 1)]
    [InlineData(1366, 1024, 2)]
    [InlineData(1021, 766, 1)]
    [InlineData(1920, 1440, 1)]
    [InlineData(800, 600, 2)]
    public void NoPixelOfTheLowResolutionLettersIsLeftUnderTheHdLettersAtAnySize(int width, int height, int font)
    {
        using var fonts = new HdFontSet();
        var (pixels, palette, glyphs) = Frame(font, words: font != 3);
        var layer = new uint[width * height];
        var text = Layer(fonts);
        Assert.True(text.Compose(pixels, palette, glyphs, width, height, layer));

        // the picture as the host shows it: the letters' own pixels taken out
        var shown = (byte[])pixels.Clone();
        var frame = new uint[320 * 200];
        for (var i = 0; i < frame.Length; i++)
        {
            frame[i] = 0xFF000000u | palette[shown[i]];
        }
        foreach (var (at, colour) in text.Erasures)
        {
            frame[at] = colour;
        }
        Assert.DoesNotContain(frame, c => c == (0xFF000000u | palette[InkColour]));

        // the layer holds only the letters: each of its pixels has the text's colour, and the stretched picture shows the letters
        // nowhere else (the 1x ink is all taken out of it)
        Assert.All(layer.Where(c => c != 0), c => Assert.Equal(palette[InkColour], c & 0xFFFFFFu));
    }

    [Fact]
    public void WithoutTheErasureTheLowResolutionLettersWouldShowBesideTheHdOnesAtASizeThatIsNotWhole()
    {
        // the control of the test above: the same frame, not erased, stretched by centres at 1013x760, has ink the layer does not cover
        using var fonts = new HdFontSet();
        var (pixels, palette, glyphs) = Frame();
        var (width, height) = (1013, 760);
        var layer = new uint[width * height];
        Assert.True(Layer(fonts).Compose(pixels, palette, glyphs, width, height, layer));
        double sx = width / 320.0, sy = height / 200.0;
        var leaks = 0;
        for (var py = 0; py < height; py++)
        {
            for (var px = 0; px < width; px++)
            {
                int cx = Math.Min(319, (int)((px + 0.5) / sx)), cy = Math.Min(199, (int)((py + 0.5) / sy));
                leaks += layer[py * width + px] == 0 && pixels[cy * 320 + cx] == InkColour ? 1 : 0;
            }
        }
        Assert.True(leaks > 0);
    }

    [Fact]
    public void TheLettersTakeTheirColourFromThePaletteAsItIsAndTheErasuresTheirUnderPixels()
    {
        using var fonts = new HdFontSet();
        var (pixels, palette, glyphs) = Frame();
        var layer = new uint[960 * 720];
        var text = Layer(fonts);
        Assert.True(text.Compose(pixels, palette, glyphs, 960, 720, layer));
        Assert.Contains(layer, c => c == (0xFF000000u | palette[InkColour]));
        Assert.All(layer.Where(c => c != 0), c => Assert.Equal(palette[InkColour], c & 0xFFFFFFu));
        Assert.Contains(layer, c => c != 0 && c >> 24 != 0xFF);
        Assert.All(text.Erasures, e => Assert.Equal(0xFF000000u | palette[Paper], e.Colour));

        // a fade changes the palette: the same letters, drawn in the new colour
        palette[InkColour] = 0x706030;
        palette[Paper] = 0x101820;
        Assert.True(text.Compose(pixels, palette, glyphs, 960, 720, layer));
        Assert.DoesNotContain(layer, c => c != 0 && (c & 0xFFFFFFu) == 0xE0E060u);
        Assert.Contains(layer, c => c == 0xFF706030u);
        Assert.All(text.Erasures, e => Assert.Equal(0xFF101820u, e.Colour));
    }

    [Fact]
    public void ALetterIsDrawnInsideItsOwnBoxAndAnUnknownFontOrNoLettersDrawNothing()
    {
        using var fonts = new HdFontSet();
        var (pixels, palette, glyphs) = Frame();
        var layer = new uint[960 * 720];
        var text = Layer(fonts);
        Assert.False(text.Compose(pixels, palette, [], 960, 720, layer));
        Assert.Empty(text.Erasures);
        var unknown = glyphs.Select(g => g with { Font = 9 }).ToArray();
        Assert.False(text.Compose(pixels, palette, unknown, 960, 720, layer));
        Assert.Empty(text.Erasures);

        // one letter alone: its HD pixels lie within a cell's width of its box
        var one = new[] { glyphs[0] };
        Assert.True(text.Compose(pixels, palette, one, 960, 720, layer));
        double sx = 3.0, sy = 3.6;
        var (first, last) = (Array.FindIndex(layer, c => c != 0), Array.FindLastIndex(layer, c => c != 0));
        Assert.InRange(first % 960, (int)(one[0].X * sx) - 3, (int)((one[0].X + one[0].Advance) * sx) + 3);
        Assert.InRange(last / 960, (int)(one[0].Y * sy) - 3, (int)((one[0].Y + 8) * sy) + 3);
    }

    [Fact]
    public void TheErasuresPutBackThePixelsRecordedUnderTheInkAndNoGuessedBackground()
    {
        // a letter over a varied picture: each ink pixel is erased to its own recorded under pixel, not to a colour taken from its neighbours
        using var fonts = new HdFontSet();
        var (pixels, palette, _) = Frame(font: 1, words: true);
        for (var i = 0; i < 256; i++)
        {
            palette[i] = (uint)(i * 0x010203 & 0xFFFFFF);
        }
        // a T: a bar of five pixels and a stem; 7 ink pixels
        ushort[] ink = [0xF800, 0x2000, 0x2000];
        byte[] under = [10, 20, 30, 40, 50, 60, 70];
        var glyph = new HdGlyph(1, (byte)'T', 50, 50, InkColour, false, 0, 6, 5, ink, 1, Under: under);
        var text = Layer(fonts);
        Assert.True(text.Compose(pixels, palette, [glyph], 960, 720, new uint[960 * 720]));
        var cells = new[] { (0, 0), (0, 1), (0, 2), (0, 3), (0, 4), (1, 2), (2, 2) };
        var expected = cells.Select((c, i) => (At: (50 + c.Item1) * 320 + 50 + c.Item2, Colour: 0xFF000000u | palette[under[i]])).ToArray();
        Assert.Equal(expected.OrderBy(e => e.At), text.Erasures.OrderBy(e => e.At));
    }

    [Fact]
    public void TheLayerIsClearOutsideTheLettersCoverageOverAVariedPicture()
    {
        using var fonts = new HdFontSet();
        var (pixels, palette, glyphs) = Frame();
        var rng = new Random(5);
        for (var i = 0; i < pixels.Length; i++)
        {
            if (pixels[i] != InkColour)
            {
                pixels[i] = (byte)(10 + rng.Next(20));
            }
        }
        var (width, height) = (960, 720);
        var layer = new uint[width * height];
        var one = new[] { glyphs[0] };
        Assert.True(Layer(fonts).Compose(pixels, palette, one, width, height, layer));
        // nothing but the letter: the pixels beside it and the gap between its stems are clear, whatever the picture is
        var nonzero = layer.Count(c => c != 0);
        Assert.InRange(nonzero, 1, 5 * 4 * 6 * 4);
        Assert.All(layer.Where(c => c != 0), c => Assert.Equal(palette[InkColour], c & 0xFFFFFFu));
        double sx = width / 320.0, sy = height / 200.0;
        var cell = (X: (int)(one[0].X * sx), Y: (int)(one[0].Y * sy));
        Assert.Equal(0u, layer[(cell.Y + 3) * width + cell.X + (int)(2.5 * sx)]);
        Assert.Equal(0u, layer[(cell.Y + 3) * width + cell.X - 1]);
    }

    [Fact]
    public void TwoLabelsOfDifferentCallsWithSpacesBetweenAreNotJoinedButTheyAreWithinOneCall()
    {
        using var fonts = new HdFontSet();
        var pixels = new byte[320 * 200];
        Array.Fill(pixels, (byte)Paper);
        var palette = new uint[256];
        palette[Paper] = 0x203040;
        palette[InkColour] = 0xE0E060;
        HdGlyph Letter(int x, int word, int call) => new(1, (byte)'H', x, 20, InkColour, false, 0, 6, 5, CapitalH, word, call, Under(CapitalH, Paper));
        var (width, height) = (1280, 960);
        double sx = width / 320.0;
        int Second(HdGlyph[] glyphs)
        {
            var layer = new uint[width * height];
            Assert.True(Layer(fonts).Compose(pixels, palette, glyphs, width, height, layer));
            return InkedColumns(layer, width, height).Where(x => x >= 28 * sx).Min();
        }
        // "HH" and a second "HH" two spaces on (14 columns): of one call they close up on the TrueType space, of two they keep their places
        var one = Second([Letter(10, 1, 1), Letter(16, 1, 1), Letter(36, 2, 1), Letter(42, 2, 1)]);
        var two = Second([Letter(10, 1, 1), Letter(16, 1, 1), Letter(36, 2, 2), Letter(42, 2, 2)]);
        Assert.InRange(two, 36 * sx - 2, 36 * sx + 3);
        Assert.True(one < two - 8, $"joined {one}, apart {two}");
    }

    [Fact]
    public void WordsThatTouchAreJoinedWhateverCallsDrewThem()
    {
        using var fonts = new HdFontSet();
        var pixels = new byte[320 * 200];
        Array.Fill(pixels, (byte)Paper);
        var palette = new uint[256];
        palette[Paper] = 0x203040;
        palette[InkColour] = 0xE0E060;
        HdGlyph Letter(int x, int word, int call) => new(1, (byte)'H', x, 20, InkColour, false, 0, 6, 5, CapitalH, word, call, Under(CapitalH, Paper));
        var (width, height) = (1280, 960);
        var layer = new uint[width * height];
        // two pieces of a string printed in two calls, the second beginning where the first ends; the text is narrowed to the bitmap's width as one run
        Assert.True(Layer(fonts).Compose(pixels, palette, [Letter(10, 1, 1), Letter(16, 1, 1), Letter(22, 2, 2), Letter(28, 2, 2)], width, height, layer));
        var inked = InkedColumns(layer, width, height);
        double sx = width / 320.0;
        Assert.True(inked.Max() <= (28 + 5) * sx + 1);
        // the gap between the two pieces is the font's own advance: no hole of a space's width
        var gaps = inked.Zip(inked.Skip(1), (a, b) => b - a).Max();
        Assert.True(gaps < 6 * sx, $"a gap of {gaps} columns");
    }

    [Fact]
    public void TheLettersAreJoinedInTheOrderOfTheLineWhateverTheOrderOfTheList()
    {
        using var fonts = new HdFontSet();
        var pixels = new byte[320 * 200];
        Array.Fill(pixels, (byte)Paper);
        var palette = new uint[256];
        palette[Paper] = 0x203040;
        palette[InkColour] = 0xE0E060;
        HdGlyph Letter(int x, int word) => new(1, (byte)'H', x, 20, InkColour, false, 0, 6, 5, CapitalH, word, 1, Under(CapitalH, Paper));
        var (width, height) = (1280, 960);
        var inOrder = new uint[width * height];
        var outOfOrder = new uint[width * height];
        Assert.True(Layer(fonts).Compose(pixels, palette, [Letter(10, 1), Letter(16, 1), Letter(22, 1)], width, height, inOrder));
        // the last letter first, as when a field's last character was drawn again: the same layer
        Assert.True(Layer(fonts).Compose(pixels, palette, [Letter(22, 1), Letter(10, 1), Letter(16, 1)], width, height, outOfOrder));
        Assert.Equal(inOrder, outOfOrder);
    }

    [Fact]
    public void AWordIsLaidOutWithTheFontsOwnAdvancesFromWhereTheBitmapWordStartsAndNotWiderThanIt()
    {
        using var fonts = new HdFontSet();
        var (pixels, palette, glyphs) = Frame(font: 1, words: true);
        var word = glyphs.Where(g => g.Word == 1).ToArray();
        Assert.Equal(6, word.Length);
        var (width, height) = (1280, 960);
        var layer = new uint[width * height];
        Assert.True(Layer(fonts).Compose(pixels, palette, word, width, height, layer));
        // the letters' ink in the layer (the colour of the text) spans no more than the bitmap word's columns, and begins where it begins
        var inked = Enumerable.Range(0, layer.Length).Where(i => layer[i] >> 24 >= 0x80).ToArray();
        var (left, right) = (inked.Min(i => i % width), inked.Max(i => i % width));
        double sx = width / 320.0;
        Assert.InRange(left, word[0].X * sx - 1, word[0].X * sx + 2);
        Assert.True(right <= (word[^1].X + word[^1].Width) * sx + 1, $"the word ends at {right}");
        // a letter's cells are not its own box: the second letter of the word starts beyond the first letter's cell box when the
        // font's advance is wider than the bitmap's, which it is not here after the narrowing; the whole word is one run of letters
        Assert.True(right - left > 4 * 6 * sx);
    }

    [Fact]
    public void TheWordsOfALineOneSpaceApartAreSetWithTheFontsOwnSpaceAndAWiderGapKeepsItsColumn()
    {
        using var fonts = new HdFontSet();
        var pixels = new byte[320 * 200];
        Array.Fill(pixels, (byte)Paper);
        var palette = new uint[256];
        palette[Paper] = 0x203040;
        palette[InkColour] = 0xE0E060;
        HdGlyph Letter(int x, int word) => new(1, (byte)'H', x, 20, InkColour, false, 0, 6, 5, CapitalH, word, 1, Under(CapitalH, Paper));
        // "HH HH   HH" in font 1, whose space moves the pen 7 columns: one space, then three
        HdGlyph[] glyphs = [Letter(10, 1), Letter(16, 1), Letter(29, 2), Letter(35, 2), Letter(62, 3), Letter(68, 3)];
        var (width, height) = (1280, 960);
        var layer = new uint[width * height];
        Assert.True(Layer(fonts).Compose(pixels, palette, glyphs, width, height, layer));
        var inked = InkedColumns(layer, width, height);
        double sx = width / 320.0;
        // the second word follows the first at the TrueType font's space, well left of where the bitmap word ends
        Assert.True(inked.Where(x => x < 55 * sx).Max() < (35 + 5) * sx - 8, "the second word was not drawn closer to the first");
        // the third, three spaces on, starts where the bitmap word starts
        Assert.InRange(inked.Where(x => x >= 55 * sx).Min(), 62 * sx - 2, 62 * sx + 3);
    }

    [Fact]
    public void AWordWithALetterTheFontLacksStaysBitmapWhole()
    {
        using var fonts = new HdFontSet();
        var (pixels, palette, glyphs) = Frame(font: 1, words: true);
        var word = glyphs.Where(g => g.Word == 2).ToArray();
        word[3] = word[3] with { Character = 1 };
        var text = Layer(fonts);
        Assert.False(text.Compose(pixels, palette, word, 960, 720, new uint[960 * 720]));
        Assert.Empty(text.Erasures);
    }

    [Fact]
    public void ThreeFontsAreEmbeddedAndEachHasTheCapitalsAndDigitsOfTheGame()
    {
        using var fonts = new HdFontSet();
        foreach (var number in new[] { 1, 2, 3 })
        {
            var font = fonts.Font(number);
            Assert.NotNull(font);
            Assert.All("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.,:;!?-+#'/()", c => Assert.True(font!.Has(c), $"font {number} lacks {c}"));
        }
        Assert.Null(fonts.Font(0));
        Assert.Null(fonts.Font(4));
    }
}
