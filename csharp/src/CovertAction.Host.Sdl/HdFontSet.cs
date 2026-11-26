namespace CovertAction.Host.Sdl;

/// <summary>
/// The TrueType fonts that draw the game's three bitmap fonts of FONTS.CV when the player has HD fonts on (display.hdFonts, D-690),
/// opened when first wanted from the fonts embedded in the program: Share Tech (Regular; SIL Open Font Licence) for the proportional
/// fonts 1 and 2 and DejaVu Sans Mono (Bitstream Vera / DejaVu licence) for font 3, whose letters all have one width.
/// </summary>
/// <remarks>
/// Not in the original: display only. The sizes follow the bitmap fonts' capitals, measured from FONTS.CV: font 1 is 8 rows high
/// with capitals of 7 rows standing on row 7, font 2 is 7 rows with capitals of 6 standing on row 6; the TrueType capitals of fonts 1
/// and 2 are a row shorter (6 and 5 rows, standing on the same row), so that the lines, as close as the game sets them, keep a gap between them; font 3 is 8 rows with capitals
/// of 6 standing on row 6 (its lower-case letters are as high as its capitals, a letter of one width in a box of 5 columns).
/// </remarks>
internal sealed class HdFontSet : IDisposable
{
    /// <summary>For each game font (1 to 3): the embedded file, the height of its capitals in rows, the row they stand on, whether its letters are placed one by one in their cells, and how far the bitmap font's space moves the pen (7 and 6 columns: its width and padding in FONTS.CV).</summary>
    private static readonly (string Resource, int CapitalRows, int BaselineRow, bool PerCell, int SpaceColumns)[] Fonts =
    [
        ("CovertAction.Host.Sdl.ShareTech-Regular.ttf", 6, 7, false, 7),
        ("CovertAction.Host.Sdl.ShareTech-Regular.ttf", 5, 6, false, 6),
        ("CovertAction.Host.Sdl.DejaVuSansMono.ttf", 6, 6, true, 0),
    ];

    private readonly HdTtf?[] _opened = new HdTtf?[Fonts.Length];

    /// <summary>The TrueType font for a game font number (1 to 3), or null for a number the game's FONTS.CV does not have.</summary>
    /// <param name="number">The font number.</param>
    public HdTtf? Font(int number)
    {
        if (number < 1 || number > Fonts.Length)
        {
            return null;
        }
        if (_opened[number - 1] is { } open)
        {
            return open;
        }
        var (resource, capitalRows, baselineRow, perCell, spaceColumns) = Fonts[number - 1];
        using var stream = typeof(HdFontSet).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidDataException($"The font {resource} is missing from the program.");
        var file = new byte[stream.Length];
        stream.ReadExactly(file);
        return _opened[number - 1] = new HdTtf(file, capitalRows, baselineRow, perCell, spaceColumns);
    }

    /// <summary>Frees the fonts that were opened.</summary>
    public void Dispose()
    {
        foreach (var font in _opened)
        {
            font?.Dispose();
        }
    }
}
