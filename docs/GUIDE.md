# DeadTint guide: customising Deadlock

How to change hero colours, skins, tracers, the crosshair, the map, the sky and hit sounds in Deadlock with [DeadTint](../README.md).

[Heroes](#heroes) · [Skins](#skins) · [Tracers](#tracers) · [Crosshair](#crosshair) · [Map and sky](#map-and-sky) · [Sound](#sound) · [Performance](#performance) · [Installing and removing](#installing-and-removing)

## Heroes

- **Surfaces:** solid colour, original detail, camo, carbon, stripes, hex, lava, galaxy, or your own picture (PNG, JPG, WEBP).
- **Glow:** on the whole body, the edges or the pattern, in its own colour, still or flowing. It only shows on heroes you can already see, never through walls.
- **Per hero:** use one look for everyone or a different one for each hero. Save looks under a name to use them again.
- **Enemies only:** your team keeps the original look. With glow on, small lights that your team's heroes have by default go out.
- **Preview:** it uses the game's models and glow formula with simpler lighting, so colours differ a little in game. Guns get the same look but are left out of the preview.
- See-through and cut-out parts such as hair and flames are tinted instead of getting a surface.

## Skins

Download a Deadlock hero skin, for example from GameBanana, and drop the file on the Skins page as it is. DeadTint finds the hero by itself.

Skins belong to the people who made them. They stay on your PC and are left out when you save a pack to share.

## Tracers

- One colour for the bullet tracers of every hero, with muzzle flashes and impacts if you like.
- Size from 50% to 600%. It only changes how bullets look, not what they hit. Flashes and impacts keep their size.
- **Solid colour** covers what is behind it. Without it, tracers add light, which can't be seen on a white map.
- Tracers of both teams change. Troopers, NPCs and bosses keep theirs.

## Crosshair

- Choose a shape or a pro preset, then change length, thickness, gap, dot, circle, outline and colour.
- The hit marker has its own colour and size.
- The crosshair is saved in your own Deadlock settings. DeadTint remembers the old one and puts it back when you turn yours off and press Apply, or remove DeadTint.
- If HUD++ has its own crosshair switched on, that one covers yours.

## Map and sky

![White map with a black sky in the game](map-after.jpg)

- Map themes replace busy surfaces with flat colours. The game's lights still tint them.
- The sky can be any single colour, for example pitch black.
- Map themes cover the main map, hero testing and the tutorial, not the hideout.
- Glowing parts, signs and windows keep their original look.

## Sound

- Add up to 6 sounds (OGG, WAV, MP3) each for headshots, body shots and killing blows. The game picks one at random.
- The **Sound Library** lists the files in a folder called `Sounds` next to `DeadTint.exe`. Only share sounds you have the right to share.
- Quiet files are raised to full level. Above 100%, the sound gets denser instead of being cut off.
- Sounds start at their loud part (**Start instantly**), because the game cuts them off at the next hit.
- You can also hear your sound when you take damage yourself, because the game uses the same sound event for both.
- The kill sound also plays when you finish off troopers and creatures.

## Performance

- Field of view, frozen cloth, no ragdolls, fewer small details, sound update cap, fewer particles, low-detail map, brighter lighting, added-up damage numbers, health bar colours, enemy health numbers and no health tick lines.
- How much FPS you gain depends on your PC. It hasn't been measured.
- Field of view and engine settings are lines in `gameinfo.gi`, inside a block marked "DeadTint settings". Lines from other mods that set the same thing are commented out while yours are on, and come back when you turn them off.

## Presets

- **Save Preset** on the Home page puts your whole setup in one `.deadtint` file: looks, tracers, map, sky, crosshair, sounds, pictures, engine settings and graphics options. Only share sounds and pictures you have the right to share.
- If you use [CompLock](https://deadlockconfig.com/), its engine settings come along too. Its mods aren't in the file. DeadTint downloads them from CompLock's site and checks each one against CompLock's checksum.
- **Open Preset** shows what a preset contains. Nothing changes until you press **Use and Apply**.
- Your previous setup is saved first, in `%APPDATA%\DeadTint\Presets`. Open that file to go back.
- Resolution, window mode, skins and saved looks aren't part of a preset.
- Presets can't set anything for servers, networking or cheats. DeadTint leaves such lines out.

## Installing and removing

- Deadlock locks its files while it is open. If you press Apply then, DeadTint waits and finishes once you close the game.
- Press Apply again after a Deadlock update, after updating DeadTint, or after changing your other mods.
- DeadTint installs to its own folder, `game\citadel\deadtint`, and lists it first in `gameinfo.gi`. The previous file is kept as `gameinfo.gi.deadtint-backup`.
- Where another pack changes the same file, DeadTint starts from that pack's version to keep its changes.
- **Remove from Deadlock** deletes DeadTint's pack and its lines in `gameinfo.gi`. Other packs are never changed.
- **Save Pack As** makes a normal addon pack for sharing. It contains your sounds and pictures, but no folder names. It goes in `game\citadel\addons`.
