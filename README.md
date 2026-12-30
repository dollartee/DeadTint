<p align="center"><img src="docs/banner.png" alt="DeadTint: your colours, crosshair and hit sounds for Deadlock" width="100%"></p>

<h1 align="center">DeadTint: Deadlock mod tool for hero colours, hit sounds, tracers and crosshairs</h1>

<p align="center">
  <a href="https://github.com/dollartee/DeadTint/releases/latest"><img src="https://img.shields.io/github/v/release/dollartee/DeadTint?label=download&color=8a2bff" alt="Latest release"></a>
  <a href="https://github.com/dollartee/DeadTint/actions/workflows/build.yml"><img src="https://github.com/dollartee/DeadTint/actions/workflows/build.yml/badge.svg" alt="Build status"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4" alt="Windows 10 and 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-MIT-ff2bd6" alt="MIT licence"></a>
</p>

DeadTint is a free, open-source Windows app for customising [Deadlock](https://store.steampowered.com/app/1422450/Deadlock/), Valve's hero shooter. Recolour heroes, add your own hit sounds, make bullet tracers easier to see, turn the map white and the sky black, or build a crosshair. Pick what you like, see it in 3D and press one button, without editing game files by hand. Only you see and hear the changes.

<p align="center"><b><a href="https://github.com/dollartee/DeadTint/releases/latest/download/DeadTint.exe">Download DeadTint.exe</a></b> · <a href="docs/GUIDE.md">Guide</a> · <a href="https://github.com/dollartee/DeadTint/issues/new/choose">Report a problem</a></p>

![Four heroes with a galaxy, hex, lava and carbon look](docs/looks.webp)
<p align="center"><sub>3D render with DeadTint's patterns, not gameplay footage.</sub></p>

## In the game

| Original | DeadTint |
|---|---|
| ![Deadlock map with its original look](docs/map-before.jpg) | ![Deadlock with a white map mod, black sky and purple Vyper](docs/map-after.jpg) |

Real screenshots from hero testing, with a white map theme, a pitch black sky and a purple hero. The white takes on the colour of the game's lights, so it looks blue at night and warmer near lamps.

## Get started

1. Download **[DeadTint.exe](https://github.com/dollartee/DeadTint/releases/latest/download/DeadTint.exe)**. That one file is the whole app, with nothing to unpack or install.
2. Open it. It finds Deadlock through Steam.
3. Choose what you want to change.
4. Close Deadlock, press **Apply to Deadlock** and start the game.

You need Windows 10 or 11 (64-bit). Windows may warn about an unknown publisher, because the app isn't code-signed. If you'd rather not trust the download, [build it yourself](#build-it-yourself).

## What you can change

| | |
|---|---|
| **Heroes** | Colours, 8 surfaces, your own picture and glow. One look for everyone, or a different one per hero. |
| **Tracers** | Colour and size, with a solid mode that stays visible on bright maps. |
| **Hit sounds** | Your own headshot, body shot and kill sounds, up to 6 each. The game picks one at random. |
| **Map and sky** | Flat colour themes and a one-colour sky, so heroes stand out. |
| **Crosshair** ¹ | 8 shapes, 12 presets from CS2 and Valorant pros, and your own hit marker. |
| **Skins** ¹ | Drop in a hero skin you downloaded (`.zip`, `.rar`, `.7z`, `.vpk`) and see it in 3D. |
| **Enemies only** ¹ | Colours the enemy team and leaves yours alone. |
| **Performance** ¹ | Field of view, fewer particles, low-detail map, health bar colours and more. |
| **Presets** ¹ | Your whole setup in one file, including your CompLock setup. A friend takes it over with one click. |

¹ New and not fully tested in matches yet. [Tell me](https://github.com/dollartee/DeadTint/issues/new/choose) how it works for you.

## Screenshots

| Heroes | Crosshair |
|---|---|
| ![Deadlock hero colour changer with a 3D preview](docs/heroes.png) | ![Deadlock crosshair editor with a hit marker preview](docs/crosshair.png) |
| **Tracers** | **Map and sky** |
| ![Deadlock bullet tracer colour and size](docs/tracers.png) | ![Deadlock map themes and sky colour](docs/map.png) |

## How to

Each of these ends the same way: close Deadlock, press **Apply to Deadlock** and start the game.

**Change hit sounds in Deadlock.** Open **Sound** and add your own OGG, WAV or MP3 files for headshots, body shots or kills.

**Change hero colours in Deadlock.** Open **Heroes**, pick a colour and a surface, and use it for everyone or for one hero.

**Make bullet tracers bigger or brighter.** Open **Tracers** and choose a colour and size. On a white map, turn on the solid colour.

**Get a white map and a black sky.** Open **Map & Sky**, pick a white theme and set the sky to black.

**Get a custom crosshair.** Open **Crosshair** and start from a shape or a pro preset. You don't need console commands.

**Install a Deadlock skin.** Download one, for example from GameBanana, and drop the file on the **Skins** page.

**Share your whole setup.** Press **Save Preset** on the Home page and send the file. Your friend presses **Open Preset**, then **Use and Apply**.

## Questions

<details><summary><b>Is this a cheat? Can I get banned?</b></summary>

DeadTint has no aimbot or wallhack. It adds a pack and a few settings to your game folder. It doesn't touch the running game, and it never shows anyone through walls. Valve hasn't approved it though, so you use it at your own risk.
</details>

<details><summary><b>Nothing changed in the game. Why?</b></summary>

Deadlock only loads packs when it starts, so restart it. After a Deadlock update, press **Apply to Deadlock** again.
</details>

<details><summary><b>How do I undo everything?</b></summary>

Press **Remove from Deadlock** on the Home page. That deletes DeadTint's pack, takes its lines out of `gameinfo.gi` and brings your old crosshair and graphics options back. Other mods stay as they are.
</details>

<details><summary><b>Does it work with other mods?</b></summary>

Yes. DeadTint loads first and builds on top of other packs where they change the same files. Press Apply again after you change your other mods.
</details>

<details><summary><b>Where are the sounds?</b></summary>

DeadTint doesn't come with any. Make a folder called `Sounds` next to `DeadTint.exe` and put OGG, WAV or MP3 files in it. They show up under **Sound > Sound Library**.
</details>

<details><summary><b>What does it send over the internet?</b></summary>

Nothing about you. Your settings stay in `%APPDATA%\DeadTint`. DeadTint only goes online when a preset uses mods by CompLock, which it downloads from deadlockconfig.com. Packs and presets you save contain the sounds and pictures you picked, but not where they were stored on your PC.
</details>

The [guide](docs/GUIDE.md) explains every page in detail.

## Build it yourself

You need Windows and the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/dollartee/DeadTint.git
cd DeadTint
dotnet publish src -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o dist
```

[CONTRIBUTING.md](CONTRIBUTING.md) covers the code layout and the tests.

## Credits

- [ValveResourceFormat](https://github.com/ValveResourceFormat/ValveResourceFormat) and ValvePak read and write the game's files.
- [NAudio](https://github.com/naudio/NAudio) handles sound, [SkiaSharp](https://github.com/mono/SkiaSharp) handles images and [SharpCompress](https://github.com/adamhathcock/sharpcompress) opens archives.
- [CompLock](https://deadlockconfig.com/) by jcStani and HoppCX worked out which engine settings help. DeadTint includes none of their files.

DeadTint is released under the [MIT licence](LICENSE). The libraries have [their own](THIRD-PARTY-NOTICES.txt).

DeadTint is an unofficial fan project. It isn't made or endorsed by Valve. Deadlock and its heroes belong to Valve.
