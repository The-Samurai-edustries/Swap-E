# Swap-E changelog

## v1.2.0 - cutscene voices, new look, search
- **Cutscene voices:** a new **Cutscenes** tab with 6,104 lines in 560 in-engine cutscenes. Pick a world and a scene, find the line by its subtitle, drop a sound on it. Movies (the opening, the endings) can't be swapped: their voices are part of the soundtrack.
- You see how long the original is and when the next line starts. Too long? **Squeeze to fit** speeds your clip up at the same pitch, **Trim to fit** cuts it, or keep it as it is.
- **Play whole scene** plays the scene's voices, new and original, with the game's timing.
- New look in E-Dustries grey and slate. The big banner is now one slim strip with the tabs, **Report a problem** and **Settings** in it, so the lists show about six more lines.
- New **search bar** at the top (Ctrl+F). In Cutscenes it looks through every world for a line, a character or a scene; in Battle voices it searches the lines on screen.
- A **loading bar** now shows how far along it is while Swap-E reads the game, converts sounds or builds your mod.
- **Match game loudness** now starts unticked for new mods. Mods you already made keep their setting. Tick it if your recordings are too quiet in the game.
- Fixed: opening Swap-E twice at the same moment could bring up an error window about `settings.json`.
- Battle voices work exactly as before.

## v1.1.1 - loudness by ear, window fix
- **Match game loudness** now goes by how loud a line sounds, not by its raw level. Deeper voices came out up to 2 dB too quiet before.
  Lines you already have keep their loudness until you untick and tick **Match game loudness** once.
- The window is wider, so the **Match game loudness** switch and the **Open mod folder** button are no longer cut off.
- The status column shows the whole text.

## v1.1.0 - Riku, Roxas and loudness matching
- **Riku** is in the Character list: his 20 battle lines in The World That Never Was, all named.
- **Roxas** (playable, the prologue in Twilight Town): 35 battle lines.
- **Match game loudness**, on by default: new lines are brought to the loudness of the line they replace, with a limiter so they don't clip. Home recordings no longer come out too quiet in battle. **Louder** / **Quieter** nudge a single line by 2 dB. Lines from older projects are matched when you open them.
- Each mod holds one character: switching character opens that character's mod (or starts a new one, like "My Riku voice").

## v1.0.1 - report button and update notice
- **Report a problem** link at the bottom of the window: opens a GitHub issue with your Swap-E version and Install-E-r's results filled in (your user folder blanked out). You read it and press Submit yourself; nothing is sent on its own.
- Swap-E asks once whether to check GitHub for new versions when it starts. Say yes and it tells you when there's a newer one, with a button to the download page. It only asks GitHub for the newest version number. Change it any time in Settings.

## v1.0.0 - first public release
- Swap any of Sora's 42 battle lines across all 15 worlds.
- Old-cartoon filter for Timeless River, measured from the game's own clips.
- Rebuilt banks stay no bigger than the originals, so KH2 plays them without crashing.
- Ships with the Install-E-r.
