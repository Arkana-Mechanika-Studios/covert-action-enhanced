# Covert Action (C# rewrite) 1.4.0

A new round on top of 1.3.2, the faithful rewrite of Sid Meier's Covert Action (1990). It is an unofficial fan project
that rebuilds the original from its own code, part by part. It reads your own copy of the game; none of the game's
files come with it. Everything new is a player option, off by default but for the mouse in the menus: with the options
off, 1.4.0 plays exactly as 1.0 and the original.

## What's new

- **HD fonts.** The game's text drawn sharp at the window's resolution, in place of the 320x200 letters.
- **Simpler controls.** The mouse on in the menus from the start, a joystick used when plugged in.
- **A crash fixed.** The flight to a city near the top of the Central America map.
- **Everything of 1.3.2 and before.** The cut content, the controls, the Amiga version, Linux and the whole faithful game.

## Getting started

1. Unpack the release into a folder of your own (not into the game's folder): the zip on Windows; on Linux the
   tar.gz, with `tar -xzf` (README-linux.txt in it says more).
2. Start **CovertAction.exe** (on Linux `./CovertAction`). If your copy of Covert Action is not found, the launcher asks
   for its folder (the one with COVERT.EXE, INTRO.EXE, FINAL.EXE, MGRAPHIC.EXE and FONTS.CV).
3. **CovertAction Launcher.exe** (on Linux `CovertAction Launcher`) opens the settings at any time, as does Shift held
   while the game starts. The player options are on its General, Advanced, Cut content and Controls tabs. Its **Play**
   starts the game.

Saves made with 1.0 to 1.3.2 (or with the original) load as they are. A settings file of 1.3.2 is read as it is.

## What's new in detail

**HD fonts** (`display.hdFonts`, `--hd-fonts`, the launcher's General tab; D-690): on a large window the game's letters
are blocks of pixels six wide. With the option, the text is drawn again at the window's resolution from TrueType fonts,
Share Tech for the game's two proportional fonts and DejaVu Sans Mono for the code-breaking screen's cipher, in the same
places and colours, fades included. The game's own 320x200 picture is unchanged: the new letters are a layer over it,
and where the game draws over a letter or moves it in a way the program does not follow, that letter keeps its original
shape. The words of a line are set with the font's own spacing from where the game starts the line, and the letters are
a little smaller than the originals so that the lines, as close as the game sets them, keep a gap between them. Titles
that are part of a picture (the training screen's, for one) stay as they are.

**Simpler controls** (D-630): the launcher no longer asks "Keyboard and joystick" or "Keyboard only", the set-up
screen's question of 1990, which read as if it switched the mouse too. A joystick or gamepad plugged in at the start is
used, as the default answer always did; with none the game plays from the keyboard (Alt-J switches the joystick in the
game, and `input.controls` set to `keyboard` in the settings file still turns it off). The mouse now has its place on
the Controls tab, beside the keyboard's rows, as Off, Menus or Menus and car chase, and it is on in the menus by default:
pointing at a choice highlights it and a click takes it, and the keys work as ever. A settings file that turned it off
keeps it off.

**A crash fixed** (GitHub issue #3, CA-68; the fix is a contributor's pull request #4, thanks to pmmolinar): picking a
destination at the airport could close the game, on the Central America map. The flight's plane climbs out of a city
near the map's top edge (Washington) up to eleven rows above the screen, and the 1990 driver looks those rows up without
a check, reading the bytes in front of its table; the rewrite stopped there with an error. It now reads the same bytes
as the original, from your own MGRAPHIC.EXE, and the plane flies as it did in 1990.

## Differences from the original a player could notice

With the player options off, the same as 1.0: see its release notes (csharp/releases/1.0.0/release-notes.md) and
csharp/docs/faithfulness/. With them on, the options above and those of 1.1 to 1.3.2 (D-610, D-620, D-630 to D-636,
D-640 to D-642, D-650, D-660 to D-665, D-670 to D-672, D-680 to D-690).

## Known limits

- HD fonts was checked over a recorded game (character creation, briefings, the line-up, city menus, a building watched,
  a long car chase) and by tests; the data files, coded messages, raids and the electronics workbench are not yet
  checked by eye. The launcher's own text is not part of it.
- As in 1.3.2: Linux is experimental (tried in Ubuntu 22.04 and 24.04 containers, sound and real desktops untried);
  there is no macOS build; the Amiga options need the Amiga version's own files; the joystick's readings of a real
  stick are still a model (U-12).
