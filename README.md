# BatLedBlinky (beta)

<img src="assets/icon-256.png" width="96" align="right" alt="BatLedBlinky icon">

A Windows app that connects **RetroBat** to **LEDBlinky**, so your arcade buttons light up with the colours you define in LEDBlinky for whichever game is starting. No custom lighting engine: LEDBlinky already talks to your I-PAC Ultimate I/O. This app installs and manages the small RetroBat hooks that tell it what is launching.

```
RetroBat starts a game  ->  ledblinky-hook.exe  ->  LEDBlinky.exe "sf2" "MAME"
RetroBat ends a game    ->  ledblinky-hook.exe  ->  LEDBlinky.exe 4
```

**Status: first beta, working on the author's own cabinet** (RetroBat, LEDBlinky, I-PAC Ultimate I/O). Other setups may differ. What RetroBat passes to its scripts is not documented anywhere I could find, so the hook logs everything it receives. If a game doesn't light, the log shows why.

## Get the app

1. Open the **Actions** tab on GitHub, open the latest green `build` run, and download **BatLedBlinky-win-x64** from Artifacts. (Or download `BatLedBlinky.exe` from Releases once a release exists.)
2. Unzip it and double-click `BatLedBlinky.exe`. It is one self-contained file: nothing else to install.
3. Windows will probably show a blue **"Windows protected your PC"** screen. See *Why Windows SmartScreen warns about this app* below. Click **More info**, then **Run anyway**.

## Use it

- **Setup:** pick your RetroBat folder and `LEDBlinky.exe` (or press *Find it*), then **Install / update hooks**. Restart RetroBat afterwards.
- **Systems:** the table that turns a RetroBat system into the emulator name LEDBlinky knows, plus the fallback options.
- **Test:** runs the real hook for a made-up game. *Preview* shows what would be sent; the other buttons really send it to LEDBlinky.
- **Log:** the hook's own log, refreshing live while you launch games.

- **About:** version, year made, author, and links to the project page and issue tracker. It also holds the update check (see below).

Website: <https://glassbox-sco.github.io/BatLedBlinky/> (served from the `docs` folder).

## Update check

When the app starts it asks GitHub once for the latest release of this project. If there is a newer version, a bar at the top of the window says so and links to the download. It never downloads or installs anything by itself.

This is the only thing the app sends over the internet. The request is GitHub's public "latest release" address, and it carries the app name and version, as any web request carries who is asking. Nothing about your games, folders or settings is sent. To turn it off, untick **Check for a new version when the app starts** on the About tab. **Check now** on the same tab checks on demand.

## Why Windows SmartScreen warns about this app

The first time you run BatLedBlinky, Microsoft SmartScreen will probably stop it with a blue "Windows protected your PC" message. This is expected, and it is not a virus verdict.

SmartScreen doesn't scan the file for malware here. It judges how well known a program is. A new app that is not digitally signed and has been downloaded by very few people has no track record yet, so Windows asks you to confirm. Signing an app needs a paid code-signing certificate, which this free hobby project doesn't have. As more people run it, the warning may fade, but it may never fully go away.

To run it anyway, click **More info**, then **Run anyway**. You only need to do this once per downloaded copy.

If you would rather not trust a download, you don't have to. The full source is in this repository, and the exe is built from it by GitHub Actions, so you can read the code and build it yourself (see *Building it yourself* below).

## Colours and fallback colours live in LEDBlinky

The app never chooses colours. LEDBlinky does, from what you set up in its **Controls Editor**:

- Your physical layout (6 buttons per player, Start and Coin per player, the 4 system buttons) is part of LEDBlinky's own setup.
- **Fallback colours:** per LEDBlinky's documentation, an unknown game lights nothing *unless* you define a default control layout, which can be set per emulator or for all emulators. That default layout is your fallback colour. See LEDBlinky's [Installation and Configuration Guide](https://www.ledblinky.net/downloads/Install%20and%20Config.pdf) for the exact steps.
- LEDBlinky treats any emulator whose name contains "MAME" as MAME and uses MAME's own control data. That is why `fbneo`, `neogeo`, `cps1/2/3` and similar systems are mapped to names starting with "MAME " by default: their ROM names are MAME names.

## Events

BatLedBlinky installs hooks for six RetroBat script events: `game-start` and `game-end` (LEDBlinky game start and stop), `game-selected` and `system-selected` (LEDBlinky events 9 and 8, so your buttons follow what you highlight in the menus), and `startup` and `quit` (LEDBlinky events 1 and 2, for RetroBat opening and closing). All six work on the author's cabinet.

The hooks run **`ledblinky-hook.exe`**, a tiny program compiled ahead of time, so it starts in a few milliseconds. (Earlier versions ran a PowerShell script, which takes a noticeable moment to start for every game you scroll past.) It reads the same `ledblinky-hook.json`, makes the same decisions and writes the same log. The PowerShell script is still installed alongside it, as a fallback. To get the fast hook, press **Install / update hooks** once after updating the app.

If the buttons still lag a second behind the menu, that's LEDBlinky's own *Demo Scroll Delay* setting (its wait after you stop scrolling): set it to 0 in LEDBlinky's configuration or in [BatLedColours](https://github.com/glassbox-sco/BatLedColours).

## If something doesn't work

Open the **Log** tab after launching a game and look for the `EVENT game-start  args: ...` line: it shows exactly what RetroBat sent. Common causes: a wrong LEDBlinky path (the log says so), a system missing from the Systems table so the name sent doesn't match an emulator in LEDBlinky, or LEDBlinky having no layout for the game and no default layout. If the app itself crashes, it saves `crash.log` in `%AppData%\BatLedBlinky`.

## No app? Scripts only

`Install.bat` and `Install-RetroBat-LEDBlinky.ps1` do the same install without a window, and `Test-Hook.bat` does a dry run. Both use the PowerShell version, `hook/ledblinky-hook.ps1`, which the app also installs as a fallback.

## Building it yourself

```
dotnet publish BatLedBlinky/BatLedBlinky.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o out
dotnet run --project BatLedBlinky.SelfTest
```

Version 0.1.8 (beta). Made in 2026 by Calum Roberts, built with Claude (see [CONTRIBUTORS](CONTRIBUTORS.md)). The version and author live in `Directory.Build.props`. To release, push a tag such as `v0.1.8` and the workflow attaches `BatLedBlinky.exe` to a GitHub release.

Layout: `BatLedBlinky` is the window, `BatLedBlinky.Core` is the logic (install, config, log, test runner), `BatLedBlinky.Hook` is the fast hook program RetroBat runs (its logic is in `BatLedBlinky.Core/HookLogic.cs`), `BatLedBlinky.SelfTest` checks it, `hook` holds the PowerShell version and the default settings, `assets` holds the icon.
