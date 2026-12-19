# RetroBat to LEDBlinky hooks

Small scripts that tell **LEDBlinky** what RetroBat is launching, so LEDBlinky lights your buttons with the colours *you* define in LEDBlinky. No custom app: LEDBlinky already talks to your I-PAC Ultimate I/O.

```
RetroBat game-start  ->  ledblinky-nowait.bat  ->  ledblinky-hook.ps1  ->  LEDBlinky.exe "sf2" "MAME"
RetroBat game-end    ->  ledblinky-nowait.bat  ->  ledblinky-hook.ps1  ->  LEDBlinky.exe 4
```

The script finds the ROM and system in whatever RetroBat sends (it looks for the ROM path, and takes the system from `...\roms\<system>\...`), turns the system into an LEDBlinky "emulator" name (editable table in the config), and runs LEDBlinky's documented command line.

**Status: untested.** I could not run PowerShell or RetroBat where I wrote this. The LEDBlinky command line comes from LEDBlinky's own documentation. What RetroBat passes to its scripts is not documented anywhere I could find, so the script logs every event it receives. If a game doesn't light, the log tells us why.

## Install

1. Unzip this folder anywhere.
2. Double-click `Install.bat`. Enter your RetroBat folder (e.g. `C:\RetroBat`) and your LEDBlinky folder (e.g. `C:\LEDBlinky`).
3. Restart RetroBat and launch a game.
4. Open `<RetroBat>\emulationstation\.emulationstation\scripts\_ledblinky\ledblinky-hook.log`. You should see lines like:

```
EVENT game-start  args: [mame] [mame] [C:\RetroBat\roms\mame\sf2.zip]
  parsed: system='mame' rom='sf2' emulator='MAME' path='C:\RetroBat\roms\mame\sf2.zip'
  -> LEDBlinky.exe "sf2" "MAME"
```

Before using RetroBat, you can run `Test-Hook.bat`. It does a dry run and prints what would be sent, without calling LEDBlinky.

To remove the hooks: `powershell -ExecutionPolicy Bypass -File Install-RetroBat-LEDBlinky.ps1 -Uninstall`.

## Colours and fallback colours (done in LEDBlinky)

The scripts never choose colours. LEDBlinky does, from what you set up in its **Controls Editor**:

- Your physical layout (5 buttons per player, Start and Coin per player, the 4 system buttons) lives in LEDBlinky's own input setup. Nothing in these scripts depends on button counts.
- **Fallback colours:** per LEDBlinky's documentation, an unknown game lights nothing *unless* you define a default control layout, which can be set per emulator or for all emulators. That default layout is your fallback colour. Set it in the Controls Editor; see LEDBlinky's [Installation and Configuration Guide](https://www.ledblinky.net/downloads/Install%20and%20Config.pdf) for the exact steps.
- LEDBlinky records unknown games it sees and lets you import them in the Controls Editor, so you can colour them later.
- `FallbackRom` in `ledblinky-hook.json` is only used when the script cannot find any ROM in what RetroBat sent. Leave it empty unless you create a "default" entry in LEDBlinky and want it used then.

## Emulator names

LEDBlinky treats any emulator whose name contains "MAME" as MAME, using MAME's built-in control data. That is why `fbneo`, `neogeo`, `cps1/2/3`, `naomi`, `atomiswave` and `model2/3` are mapped to names starting with "MAME " in `ledblinky-hook.json`: their ROM names are MAME names. Systems not in the table (consoles, etc.) are sent under their RetroBat system name (`snes`, `megadrive`, ...), and you define layouts for those in LEDBlinky as you like. Edit `SystemToEmulator` to match how you've named emulators in LEDBlinky.

## Extra events (experimental)

`Install.bat` installs only `game-start` and `game-end`, the two RetroBat script events I could confirm. If you want lighting while browsing (game or system selected) or at RetroBat start and quit, install with:

```
powershell -ExecutionPolicy Bypass -File Install-RetroBat-LEDBlinky.ps1 -Experimental
```

That also creates `game-selected`, `system-selected`, `startup` and `quit` folders. I could not confirm RetroBat fires events with those names; if it doesn't, the folders are simply ignored and nothing breaks. The log shows which events actually arrive.

## If something doesn't work

Send me the last lines of `ledblinky-hook.log`. Most useful: the `EVENT ... args:` line for a game start, since that shows exactly what RetroBat sends.

Common causes: wrong `LEDBlinkyExe` path in the config (the log says so); the system isn't in `SystemToEmulator` and the name sent doesn't match an emulator in LEDBlinky; LEDBlinky has no layout defined for the game and no default layout.
