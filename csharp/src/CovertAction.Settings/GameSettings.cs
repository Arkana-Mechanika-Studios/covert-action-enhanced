// Adapted from the Darklands Restoration Project, src/Darklands.Platform/GameSettings.cs; same author.
// Adapted: Covert Action's settings (the sound card and the controls, the picture's scaling, the keyboard's repeat); no
// packs, filters, mods or console.
namespace CovertAction.Settings;

/// <summary>
/// The player's settings file (covertaction.settings.json). Every value is optional: null means "not set", so the
/// host can tell what the player chose from what a default fills in. New code (the host's configuration, not part of
/// the original); csharp/docs/SETTINGS.md describes the file.
/// </summary>
internal sealed class GameSettings
{
    /// <summary>The sound cards the game can play on: the set-up screen's sound answer (D-603).</summary>
    public static readonly IReadOnlyList<string> SoundCards = ["none", "speaker", "tandy", "adlib", "mt32"];

    /// <summary>The sound card without a setting: the AdLib.</summary>
    public const string DefaultSoundCard = "adlib";

    /// <summary>
    /// The card of an older settings file whose set-up screen asked for the card: read as <see cref="DefaultSoundCard"/>,
    /// without a problem (the set-up screen no longer asks).
    /// </summary>
    public const string FormerSetupCard = "setup";

    /// <summary>The controls: "joystick" (keyboard and joystick) or "keyboard" (keyboard only): the set-up screen's controls answer (D-603).</summary>
    public static readonly IReadOnlyList<string> ControlChoices = ["joystick", "keyboard"];

    /// <summary>The controls without a setting: keyboard and joystick.</summary>
    public const string DefaultControls = "joystick";

    /// <summary>How the 320x200 picture is enlarged to the window: pixel art (even pixels), nearest (hard pixels), smooth.</summary>
    public static readonly IReadOnlyList<string> Scalings = ["pixelart", "nearest", "smooth"];

    /// <summary>How a held key repeats: as the PC keyboard did (10.9 a second after half a second), or at Windows' rate.</summary>
    public static readonly IReadOnlyList<string> KeyRepeats = ["pc", "windows"];

    public string? GameFolder { get; set; }

    public string? SavesFolder { get; set; }

    /// <summary>The window is 320x240 times this whole number (the picture's 4:3 shape).</summary>
    public int? Scale { get; set; }

    /// <summary>The window size, "WIDTHxHEIGHT"; when set it replaces <see cref="Scale"/>.</summary>
    public string? Resolution { get; set; }

    public bool? Fullscreen { get; set; }

    /// <summary>One of <see cref="Scalings"/>.</summary>
    public string? Scaling { get; set; }

    /// <summary>The game's text drawn again at the window's resolution with TrueType fonts (display.hdFonts, D-690; not in the original, off by default).</summary>
    public bool? HdFonts { get; set; }

    /// <summary>One of <see cref="SoundCards"/>.</summary>
    public string? SoundCard { get; set; }

    public string? Mt32Roms { get; set; }

    /// <summary>One of <see cref="ControlChoices"/>.</summary>
    public string? Controls { get; set; }

    /// <summary>One of <see cref="KeyRepeats"/>.</summary>
    public string? KeyRepeat { get; set; }

    /// <summary>In a building raid the grey arrow keys walk like the keypad's digits and Shift with them lunges (D-610; off: the original's keys).</summary>
    public bool? ArrowKeysWalk { get; set; }

    /// <summary>The key remapping "physical=original" (input.keyMap, D-671); null or empty: the original's keys.</summary>
    public List<string>? KeyMap { get; set; }

    /// <summary>The gamepad buttons beyond the joystick's mapped to keys "button=original" (input.padMap, D-672); null or empty: none.</summary>
    public List<string>? PadMap { get; set; }

    /// <summary>The cards the music or the effects can play on: "card" (the sound card plays both, as the original), else a card of its own (D-620).</summary>
    public static readonly IReadOnlyList<string> PartCards = ["card", "none", "speaker", "tandy", "adlib", "mt32"];

    /// <summary>
    /// The choices for the music: the cards of <see cref="PartCards"/> and "amiga", the Amiga version's music played from the
    /// player's own Amiga files (D-640).
    /// </summary>
    public static readonly IReadOnlyList<string> MusicChoices = [.. PartCards, "amiga"];

    /// <summary>One of <see cref="MusicChoices"/>: the card the tunes play on, or "amiga".</summary>
    public string? MusicCard { get; set; }

    /// <summary>The folder with the player's Amiga files, the music's and the sound effects' (sound.amigaFiles); null: found beside the program or the game (D-640, D-641).</summary>
    public string? AmigaFiles { get; set; }

    /// <summary>The Amiga music and effects play only where the Amiga game had them (sound.amigaOriginalOnly, D-640, D-641).</summary>
    public bool? AmigaOriginalOnly { get; set; }

    /// <summary>The choices for the sound effects: the same as for the music (D-641): the cards, and "amiga", the Amiga version's effects from the player's own Amiga files.</summary>
    public static readonly IReadOnlyList<string> EffectsChoices = MusicChoices;

    /// <summary>One of <see cref="EffectsChoices"/>: the card the sound effects play on, or "amiga".</summary>
    public string? EffectsCard { get; set; }

    /// <summary>The mouse in the menus, lists and maps (input.mouse; not in the original, off by default).</summary>
    public bool? Mouse { get; set; }

    /// <summary>The mouse in the car chase, as well (input.mouseChase; needs input.mouse; not in the original, off by default; D-670).</summary>
    public bool? MouseChase { get; set; }

    /// <summary>The game's pictures are replaced, where the Amiga version has the same one, by the Amiga version's, from the player's own Amiga files (graphics.amiga, D-642; off by default).</summary>
    public bool? AmigaPictures { get; set; }

    /// <summary>Fix the original's bugs: the safe group (fixes.originalBugs; not in the original, off by default).</summary>
    public bool? FixOriginalBugs { get; set; }

    /// <summary>Also fix the bugs of the campaign's logic (fixes.campaignBugs; not in the original, off by default).</summary>
    public bool? FixCampaignBugs { get; set; }

    /// <summary>The captured cast member's dossier, CAPTRD01.PAN, plays after an arrest (cutContent.capturedDossier, D-660; not in the original, off by default).</summary>
    public bool? CutCapturedDossier { get; set; }

    /// <summary>The practice menu offers the car chase on its own (cutContent.standaloneChase, D-661; not in the original, off by default).</summary>
    public bool? CutStandaloneChase { get; set; }

    /// <summary>The electronics board may have its dormant difficulty 4 (cutContent.hardestCircuit, D-662; not in the original, off by default).</summary>
    public bool? CutHardestCircuit { get; set; }

    /// <summary>The coded messages' filler is drawn from all 16 sentences of TEXT.DTA (cutContent.fillerTexts, D-663; not in the original, off by default).</summary>
    public bool? CutFillerTexts { get; set; }

    /// <summary>The car chase's map draws from all 20 ground pictures of CHASE.PIC (cutContent.chaseGrounds, D-664; not in the original, off by default).</summary>
    public bool? CutChaseGrounds { get; set; }

    /// <summary>A building's rooms may be a Bed Room or a Kitchen (cutContent.homeRooms, D-665; not in the original, off by default).</summary>
    public bool? CutHomeRooms { get; set; }

    /// <summary>A copy (a change to it leaves this one as it is).</summary>
    public GameSettings Copy()
    {
        var copy = (GameSettings)MemberwiseClone();
        copy.KeyMap = KeyMap is null ? null : [.. KeyMap];
        copy.PadMap = PadMap is null ? null : [.. PadMap];
        return copy;
    }

    /// <summary>The letter for the Amiga version's music (D-640) and sound effects (D-641): not a sound card of the set-up; the launcher's <c>SoundDriverChoice.AmigaMusic</c> is the same letter.</summary>
    public const char AmigaMusicLetter = 'G';

    /// <summary>The sound driver's letter of a sound card (the set-up's letters: N, I, T, A, R); the AdLib's for any other.</summary>
    public static char SoundLetter(string? card) => card switch
    {
        "none" => 'N',
        "speaker" => 'I',
        "tandy" => 'T',
        "mt32" => 'R',
        "amiga" => AmigaMusicLetter,
        _ => 'A',
    };

    /// <summary>
    /// The driver's letter of the music's or the effects' card (D-620): null for "card" (or none set), which plays on the
    /// sound card as the original; else the letter of the card of its own.
    /// </summary>
    public static char? PartLetter(string? part) => part is null || part == "card" ? null : SoundLetter(part);
}
