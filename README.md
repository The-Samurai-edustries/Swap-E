# Swap-E: Kingdom Hearts II voice swapper

![Swap-E](assets/banner.png)

Put your own voice in **Kingdom Hearts II Final Mix (PC, HD 1.5+2.5 ReMIX, Steam or Epic)**. Drag, drop, build an OpenKH mod.
- **Cutscenes** (new in 1.2.0): 6,104 lines in 560 in-game cutscenes, any character. Search for a line and drop your sound on it.
- **Battle voices**: what Sora, Riku and Roxas shout in a fight. One swap lands in every world's voice bank for you.

Made by E-Dustries for a friend, who also named all 42 of Sora's battle lines by ear.

**[Download the latest release](../../releases/latest)** (not "Source code"). Two flavours:
- **`Swap-E-x.y.z-no-checker.zip` is the main download:** just Swap-E. Get the things in the list below yourself.
- `Swap-E-x.y.z.zip` is for when you're not sure how to get those things. It's the same Swap-E plus **Install-E-r**, a checker
  that shows what's missing on your PC and links you to it.

## What you need
Unzip Swap-E anywhere (not inside the game folder), and get these:

- **Kingdom Hearts HD 1.5+2.5 ReMIX** on PC (Steam or Epic).
- **.NET 10 Desktop Runtime** (Swap-E) and **.NET 8 Desktop Runtime** (OpenKH), from Microsoft.
- **OpenKH** with its **Mods Manager**, with Panacea installed in the game folder by the Mods Manager's setup wizard.
  Without Panacea, KH2 loads no mods. https://openkh.dev/
- **FFmpeg** (`ffmpeg.exe`, to read your sound files): https://www.gyan.dev/ffmpeg/builds/
  Copy `ffmpeg.exe` from its `bin` folder into Swap-E's `tools` folder.

Then run `app\Swap-E.exe`, open **Settings...** and pick `OpenKh.Command.IdxImg.exe` (in your OpenKH folder, under `Apps`). You only do this once.

**Not sure how to get these?** Download the regular zip instead and run **`Install-E-r.exe`**: Mochi checks your PC
and gives you an official download link for anything that's missing. It installs nothing itself. It tells Swap-E where OpenKH is, too.

## Cutscene voices
1. Run `app\Swap-E.exe`. If it can't find something, open **Settings...** and point it at the game folder,
   `OpenKh.Command.IdxImg.exe` (in your OpenKH folder) and `ffmpeg.exe`.
2. Open the **Cutscenes** tab and press **1. Load cutscenes**. It only reads your game; nothing in the game folder changes.
3. **Search** (Ctrl+F) for a line, a character or a scene, or pick a world. Open the scene and press **Space** to hear the original.
4. **Drag a sound onto the line**: wav, mp3, ogg, flac, even a video. You see how long the original is and when the next line starts.
   Too long? **Squeeze to fit** speeds your clip up at the same pitch, **Trim to fit** cuts it, or keep it as it is.
5. **Play whole scene** plays all the scene's voices, new and original, with the game's timing (voices only, no music).
6. **2. Build mod**, then **3. Send to OpenKH**. In OpenKH Mods Manager pick Kingdom Hearts II, tick **Swap-E <your mod name>**,
   then **Build and Run**. The main menu's **Theater mode** is the quickest way to see your scene.

- The movies (the opening, the endings) can't be changed: their voices are part of the soundtrack.
- Lines without a subtitle show as "(no subtitle)". Press Space to hear what they are.

## Battle voices
1. Open the **Battle voices** tab.
2. **1. Load voices from game.** Swap-E pulls Sora's 15 battle voice banks out of the game and works out which clip is
   which. It only reads; nothing in the game folder changes. Takes about 15 seconds, and you only need to do it once.
3. **Pick a line** and press **Space** to hear the original. **F2** renames it.
4. **Drag a sound onto the line**: wav, mp3, ogg, flac, even a video. If it's longer than the original it gets
   **trimmed with a short fade** (the status turns red), so press **Enter** to hear how it'll sound.
   **Make it silent** mutes a line, and **Back to original** (Del) undoes a swap.
5. **2. Build mod**, then **3. Send to OpenKH**. In OpenKH Mods Manager pick Kingdom Hearts II, tick
   **Swap-E <your mod name>**, then **Build and Run**.

### Good to know
- In battle, a new sound can't be longer than the line it replaces, or the game cuts it off. That's why Swap-E trims.
- **Timeless River** plays Sora's lines through an old-cartoon filter. Swap-E matches that filter, so your new lines
  sound old-timey there too (on by default; untick "Old-cartoon sound in Timeless River" to keep them clean).
  **Play new, old-timey** previews it.
- Each world has 0-2 extra lines of its own (like the partner call: "Aladdin!", "Beast!"...). Swap-E lists all 42 and
  shows how many worlds use each one.
- **Match game loudness** (off by default) brings each new line to the same loudness as the line it replaces.
  Tick it if your recordings are too quiet in the game. **Louder** / **Quieter** nudge one line by 2 dB.
- **Battle characters:** `sora` (15 worlds, 42 lines), `riku` (The World That Never Was, 20 lines, named) and `roxas`
  (playable Roxas in the prologue, 35 lines; press F2 to name them). The box accepts other names (e.g. `donald`), but
  those are untested.

## Building from source
.NET 10 SDK, Windows: `dotnet publish src -c Release -o app`. The zip layout is `app\` (the build), `assets\`,
`tools\`, `labels\` and a blank `settings.json`.

## Licence
Swap-E is MIT licensed (`LICENSE`). The bundled tools (vgmstream, KHPC Sound Tools' MultiEncoder, oggenc) keep their own
licences. See `THIRD-PARTY-NOTICES.md` and `licenses\`. The source for the GPL'd oggenc is attached to each release.

Swap-E is a fan tool. It ships no game files, and isn't affiliated with Disney or Square Enix.
