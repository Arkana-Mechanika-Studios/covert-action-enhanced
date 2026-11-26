namespace CovertAction.Platform;

/// <summary>
/// One letter of the game's text as the graphics driver drew it into the screen's 320x200 picture, with what a host needs
/// to draw it again at the window's resolution with a TrueType font (the player's option display.hdFonts, D-690). The
/// picture itself is not changed by it: the driver hands over only the letters whose pixels it has checked are still
/// on the screen (<see cref="IVideo.Present(ReadOnlySpan{byte}, ReadOnlySpan{uint}, ReadOnlySpan{HdGlyph})"/>).
/// </summary>
/// <remarks>Not in the original: display only, the game plays the same.</remarks>
/// <param name="Font">The game's font number, 1 to 3 (FONTS.CV).</param>
/// <param name="Character">The character's code.</param>
/// <param name="X">The column of the letter's cell on the screen.</param>
/// <param name="Y">The row of the letter's cell on the screen.</param>
/// <param name="Foreground">The palette index the letter's pixels were drawn in (the colour code of the text, when it had one).</param>
/// <param name="Opaque">The letter was drawn as a full cell with a background colour (draw mode 1), not as its own pixels only.</param>
/// <param name="Background">The palette index of the cell's background when <paramref name="Opaque"/>.</param>
/// <param name="Advance">How far the letter moves the pen: its width and the font's padding column.</param>
/// <param name="Width">The width of the letter's own pixels (the advance less the padding column).</param>
/// <param name="Ink">The letter's pixel rows from the top, the left-most pixel in the highest bit of each word.</param>
/// <param name="Word">The number of the word the letter is in: the letters of one line, one font and one colour that follow each other without a space. The driver hands over a word whole or not at all, so a host may lay it out as one.</param>
/// <param name="Call">The number of the DrawString call that drew the letter. A host joins the words of one call that are up to two spaces apart into one line, those of different calls only when they touch (a string printed in pieces): two labels drawn apart are never joined.</param>
/// <param name="Under">The picture's palette indices under the letter's ink pixels as they were before the letter was drawn (the letter's background for an opaque letter, whose cell is filled first), one for each ink pixel in the order of the bits of <paramref name="Ink"/>, row by row and left to right; where the letter was drawn over another letter's ink, that letter's own value. A host that draws the letter again puts these back where the 1x ink was, so that what shows around the letters is the real picture. Null when not known: the letter's 1x pixels are then left as they are.</param>
public readonly record struct HdGlyph(int Font, byte Character, int X, int Y, byte Foreground, bool Opaque, byte Background, int Advance, int Width, ushort[] Ink, int Word = 0, int Call = 0, byte[]? Under = null);
