DeadTint 2.5.0 - looks, tracers, crosshair, map, sky and sounds for Deadlock (Windows 10/11, 64-bit)

HOW TO USE
1. Run DeadTint.exe. It finds Deadlock through Steam. If it can't, use Game Folder > Browse.
2. Choose your settings on the pages at the left.
3. Close Deadlock, press Apply to Deadlock, then start the game.

HEROES
- Surfaces: solid colour, original detail, camo, carbon, stripes, hex, lava, galaxy or your own picture (PNG, JPG, WEBP).
- Glow on the whole body, the edges or the pattern, in its own colour, still or flowing.
- One look for everyone, or a different one per hero. Save looks under a name to use them again.
- The 3D preview uses the game's models and glow formula, but its lighting is simpler, so colours differ a little in game.
  Guns get the same look but are left out of the preview.
- Enemies only: your team keeps the original look. With glow on, small lights that your team's heroes have by default go out.
- Glow only shows on heroes you can already see. It never shows anyone through walls.

TRACERS
- One colour for the bullet tracers of every hero, with muzzle flashes and impacts if you like.
- Size from 50% to 600%. It only changes how bullets look, not what they hit. Flashes and impacts keep their size.
- Solid colour covers what is behind it. Without it tracers add light, which cannot be seen on a white map.
- Tracers of both teams change. Troopers, NPCs and bosses keep theirs.

SOUND
- Up to 6 sounds (OGG, WAV, MP3) each for headshots, body shots and killing blows. The game picks one at random.
- The Sound Library lists the files in the Sounds folder next to DeadTint.exe. Add your own files there.
  Only share sounds you have the right to share.
- Quiet files are raised to full level. Above 100% the sound gets denser instead of being cut off.
- You can also hear your sound when you take damage or a headshot yourself, because the game uses the same sound event for both.
- Hit sounds start at their loud part ("Start instantly"), because the game cuts them off at the next hit. After updating DeadTint, press Apply again.

SKINS
- Skins are not included. Download them yourself, for example from GameBanana, and drop the file on the Skins page. They belong to
  their makers and are left out when you save a pack to share.

CROSSHAIR
- The crosshair is saved in your own Deadlock settings. DeadTint remembers the old one and puts it back when you turn it off and
  press Apply, or remove DeadTint. If HUD++ has its own crosshair switched on, that one covers yours.

PERFORMANCE
- Field of view, frozen cloth, no ragdolls, fewer small details, sound update cap, fewer particles, low-detail map,
  brighter lighting, added-up damage numbers, health bar colours, enemy health numbers and no health tick lines.
- Field of view and engine settings are lines in gameinfo.gi, inside a block marked "DeadTint settings". Lines from
  other mods that set the same thing are commented out while yours are on, and come back when you turn them off.
- The FPS gain depends on your PC and has not been measured. CompLock (deadlockconfig.com, by jcStani and HoppCX)
  worked out which engine settings help. DeadTint makes its own files and contains none of theirs.

PRESETS
- Save Preset on the Home page puts your whole setup in one file, including sounds, pictures, graphics options and a
  CompLock setup. A friend presses Open Preset, then Use and Apply. Only share files you have the right to share.
- Mods by CompLock are not in the file. DeadTint downloads them from deadlockconfig.com and checks them.
- Your previous setup is saved first in %APPDATA%\DeadTint\Presets. Resolution, window mode and skins stay as they are.

GOOD TO KNOW
- Deadlock locks its files while it is open. If you press Apply then, DeadTint waits and finishes once you close it.
- Press Apply again after a Deadlock update, or after you change your other packs or mod tools.
- DeadTint installs to its own folder, game\citadel\deadtint, and lists it first in gameinfo.gi, so it
  goes ahead of packs in the addons folder. The previous file is kept as gameinfo.gi.deadtint-backup.
- Where another pack changes the same file, DeadTint starts from that pack's version to keep its changes.
- Remove deletes only DeadTint's pack and its line in gameinfo.gi. Other packs are never changed.
- "Save Pack As" makes a normal addon pack for sharing. It contains your sounds and pictures, but no folder names. It goes in game\citadel\addons.
- See-through and cut-out hero parts (hair, flames) are tinted instead of getting a surface.
- With a map theme, glowing parts, signs and windows keep their original look.
- Map themes cover the main map, hero testing and the tutorial, not the hideout.
- Settings from version 1.2 carry over. Close the old version before you open this one.
- Windows may warn about an unknown publisher because the app is not code-signed.

This is an unofficial fan tool, not made or endorsed by Valve. Use mods at your own risk.

BUILDING FROM SOURCE (.NET 11 SDK)
  dotnet publish src -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o dist
