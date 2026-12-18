# IPAC LED Bridge

A Windows 11 tray app that lights RGB arcade buttons on an **Ultimarc I-PAC Ultimate I/O** from **RetroBat**, in the same spirit as LEDBlinky. It lights only the buttons the current game uses, in colours you choose.

**Status: first version, MAME/arcade games only, untested on real hardware.** Expect to iterate. Other systems get the idle (menu) lighting for now.

## Panel layout it assumes

20 RGB buttons, each with 3 LED channels (red, green, blue), so 60 of the Ultimate I/O's 96 LED channels:

- Player 1 and Player 2: 6 buttons each
- Start and Coin for each player
- 4 menu buttons

## What it does

- Runs in the tray and drives the Ultimate I/O through Ultimarc's PacDrive SDK DLL.
- RetroBat events (game start, game end, ...) trigger tiny `.bat` hooks that tell the tray app what is happening.
- For arcade games it reads how many players and buttons the game uses (from `mame -listxml`, cached) and lights just those, with the colours from your palette.
- Per-game overrides (players, buttons, colours per button) in the **Games** tab.
- Frontend menus use your "idle" colours.
- A wiring wizard (quick fill, channel scanner, per-button flash test), so you don't have to know your channel numbers in advance.

## Setup

1. Download `IpacLed-win-x64.zip` from the latest GitHub Actions run (Actions tab, then the `build` run, then Artifacts) or from Releases, and unzip it anywhere permanent.
2. Get **PacDrive64.dll** and put it next to `IpacLed.exe` (or enter its path in the app). It is not included in this repo. Two sources:
   - Ultimarc's own SDK: https://www.ultimarc.com/PacDriveSDK.zip (listed on [their programming page](https://www.ultimarc.com/programmers-page)).
   - The MIT-licensed [PacDriveSDK repo](https://github.com/benbaker76/PacDriveSDK) by the SDK's developer: `dlls/PacDrive64.dll`. Use the 64-bit file, since this app is 64-bit.
3. Close Ultimarc's own LED software and LEDBlinky if they are running, so nothing else is talking to the board.
4. Run `IpacLed.exe`. **Status & setup** should say it is connected to the I-PAC Ultimate I/O.
5. **Wiring** tab: use *Quick fill* if your buttons are wired in order, otherwise the *Channel scanner*. Use *Flash R-G-B-white* on each row to check it.
6. **Colours** tab: set your palette.
7. **Status & setup** tab: pick `mame.exe` and click *Build MAME control data* (about a minute, once).
8. **Status & setup** tab: pick your RetroBat folder and click *Install hooks*, then restart RetroBat.
9. Launch an arcade game. The **event log** shows exactly what RetroBat sent and what the app decided.

## Things I could not verify (check these first)

- **RetroBat event arguments.** `game-start` and `game-end` script folders are documented for RetroBat; the arguments passed to them are not, so the app looks for the ROM path in whatever it receives (system = folder after `roms\`). `game-selected`, `system-select` and `quit` are best-effort names borrowed from Batocera's EmulationStation. The event log shows what really arrives; send me a few lines of it if something doesn't light.
- **LED channel numbering.** The SDK takes a 96-byte array for the Ultimate I/O. The channel scanner uses the same array, so whatever you see lit is what gets assigned, and any off-by-one is corrected automatically.
- **PacDrive DLL file name.** Assumed `PacDrive64.dll`. If your SDK names it differently, rename it or enter the path in the app.
- **Windows UI.** It was written without being able to compile or run it on Windows; the first GitHub Actions build is its first real compile, so build errors there are possible.

## Building yourself

```
dotnet publish IpacLed/IpacLed.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o out
```

## Files

Settings, MAME cache and the event log live in `%AppData%\IpacLed\`.

## Roadmap

- Console systems (button counts per system, per-system colours)
- LEDBlinky-style animations and button-press reactions
- Control labels from MAME's controls data
