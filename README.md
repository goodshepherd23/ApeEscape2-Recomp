# Ape Escape 2 Recomp

An unofficial Windows build of **Ape Escape 2** (PlayStation 2, USA), made by static recompilation. It contains **no game files and
no game code**: setup translates and builds the game on your PC from your own disc image.

![Level 1, the quick gadget roulette, a cutscene and the title](https://raw.githubusercontent.com/goodshepherd23/ApeEscape2-Recomp/main/docs/pictures/game.jpg)

It is built on [ps2-native-recomp](https://github.com/exoteric33/ps2-native-recomp), which translates the game's MIPS code to
C++ and draws with PCSX2's graphics code. This package adds nothing to that engine: it is the setup, the launcher files and a
warm-up run, so the game installs and starts with one click. Code the game loads later, vector programs and sound-processor code
are translated while you play and kept for the next time, so a place you visit for the first time can stutter for a moment.

## Play

You need Windows 10 or 11 (x64), about 5 GB of free space, an internet connection for setup, and your disc as one `.iso` file:

| Game | Serial |
| --- | --- |
| Ape Escape 2 (USA) | SLUS-20685 |

Double-click **ApeEscape2.cmd**. A window opens: choose the disc, press **Set up**, and **Play** when it is done. From then on the
same file starts the game. The same without a window:

```
ApeEscape2.cmd --prepare --disc="D:\path\Ape Escape 2.iso"
ApeEscape2.cmd --play
```

Setup downloads its own compiler and tools (nothing has to be installed) and takes about 15 minutes. Keep the image where it is;
the game reads it while you play. Press **F1** in the game for controls, resolution, widescreen and sound. A controller with two
sticks is the way to play this game: the right stick swings the gadgets. Saves are in `data\saves`, logs in `data\logs`.

The folder must be on a local drive, without `;`, `%`, `[` or `]` in its path. A deep folder is fine: a data folder with a long path
is used through a short link in `%LOCALAPPDATA%\AE2Recomp`. After an update of this package, start the game as usual; if it has to
be built again, it says so, and you run setup once more. Saves are kept.

The first time you save, the game may offer to format the empty memory card: choose **Yes**.

## Quick Gadget Swap and other patches

The game is built from the program on **your** disc image. An image that already has a mod patched in, such as WillMidia's
*Quick Gadget Swap* (the gadget roulette of the Japanese version: tap the button of the gadget you hold again), keeps it.

For a plain disc image, put the mod's `.pnach` file (the PCSX2 patch format) into a folder named `pnach` beside `ApeEscape2.cmd`
**before** setup. Every `.pnach` file there is built into the game. No patch file is included here. Adding or removing one later
means running setup again.

## HD textures

Texture packs made for PCSX2 work here as well. None is included. Unpack one into `data\textures` (setup makes this folder; in a
launcher, the *HD textures* button opens it), start the game, press **F1** and raise the resolution to 2x or more.

## C# or C++

The setup program comes in two versions that do the same, and either one goes on with what the other has built:

| | |
| --- | --- |
| **C#** (`ApeEscape2-Recomp-...-windows-x64.zip`) | Source only, in `scripts\src`. The compiler that is part of Windows makes the program on your PC on the first start. |
| **C++** (`ApeEscape2-App-...-tool.zip`) | The same package with `ApeEscape2-App.exe`, ready-made from `scripts\cpp`. Nothing is compiled for setup itself. |

The C# program is made anew on every PC, so no virus scanner has seen that very file before, and some take it for something bad by
mistake. If that happens, or setup says it could not make its own program, use the C++ version: put `ApeEscape2-App.exe` beside
`ApeEscape2.cmd`, and it is used from then on. Deleting it goes back to C#.

## State of the port

Checked so far, in scripted runs without a window: the intro, the title, *Continue* reading the memory card, a new game through its
opening scenes into Liberty Island, and there walking, jumping, the net, the pause menu and the quick gadget roulette.

Not checked yet: sound by ear, saving after a level, real controllers, and anything after the first level. The engine's own list
has this game as running at a steady 60 fps in level 1.

Known: a quick state (**F5**) saved while a video plays loads to a black screen. Save states during play instead.

## AI

This port was mostly made with an AI assistant (Claude), and is labelled that way wherever it is listed.

## Credits and licence

- [ps2-native-recomp](https://github.com/exoteric33/ps2-native-recomp) by exoteric33, Samir Nuri and contributors, and
  [PCSX2](https://github.com/PCSX2/pcsx2), whose renderer it contains. ripsnortntear found and fixed what stopped this game in
  level 1.
- *Quick Gadget Swap* is by WillMidia. It is not part of this package.

GPL-3.0-or-later, see `LICENSE`, `LICENSE-MIT.txt` and `NOTICE.txt`. Ape Escape is a trademark of its owner. This project is not
connected with or endorsed by Sony Interactive Entertainment.
