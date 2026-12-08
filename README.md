# Swap-E: Kingdom Hearts II battle voice swapper

![Swap-E](assets/banner.png)

Swap-E changes what Sora shouts in battle in **Kingdom Hearts II Final Mix (PC, HD 1.5+2.5 ReMIX, Steam or Epic)**.
Drag any sound onto one of his lines and Swap-E puts it in **all 15 worlds' voice banks** for you, then builds an
OpenKH mod. The old way was renaming ~30 clips by hand in every world. This is drag, drop, build.

Made by E-Dustries for Shizue, who also named all 42 of Sora's battle lines by ear.

**[Download the latest release](../../releases/latest)** (a `Swap-E-x.y.z` zip, not "Source code"). Two flavours:
- `Swap-E-x.y.z.zip` comes with **Install-E-r**, a checker for everything Swap-E needs.
- `Swap-E-x.y.z-no-checker.zip` is just Swap-E. Check the list below yourself.

## What you need
Unzip Swap-E anywhere (not inside the game folder). With the regular zip, run **`Install-E-r.exe`**: Mochi checks your PC
and gives you an official download link for anything that's missing. It installs nothing itself. Or open `Read me first.html`.

- **Kingdom Hearts HD 1.5+2.5 ReMIX** on PC (Steam or Epic).
- **.NET 10 Desktop Runtime** (Swap-E) and **.NET 8 Desktop Runtime** (OpenKH), from Microsoft.
- **OpenKH** with its **Mods Manager**, with Panacea installed in the game folder by the Mods Manager's setup wizard.
  Without Panacea, KH2 loads no mods. https://openkh.dev/
- **FFmpeg** (`ffmpeg.exe`, to read your sound files): https://www.gyan.dev/ffmpeg/builds/

## How to use it
1. Run `app\Swap-E.exe`. If it can't find something, open **Settings...** and point it at the game folder,
   `OpenKh.Command.IdxImg.exe` (in your OpenKH folder) and `ffmpeg.exe`.
2. **1. Load voices from game.** Swap-E pulls Sora's 15 battle voice banks out of the game and works out which clip is
   which. It only reads; nothing in the game folder changes. Takes about 15 seconds, and you only need to do it once.
3. **Pick a line** and press **Space** to hear the original. **F2** renames it.
4. **Drag a sound onto the line**: wav, mp3, ogg, flac, even a video. If it's longer than the original it gets
   **trimmed with a short fade** (the status turns red), so press **Enter** to hear how it'll sound.
   **Make it silent** mutes a line, and **Back to original** (Del) undoes a swap.
5. **2. Build mod**, then **3. Send to OpenKH**. In OpenKH Mods Manager pick Kingdom Hearts II, tick
   **Swap-E <your mod name>**, then **Build and Run**.

### Good to know
- A new sound can't be longer than the line it replaces, or the game cuts it off. That's why Swap-E trims.
- **Timeless River** plays Sora's lines through an old-cartoon filter. Swap-E matches that filter, so your new lines
  sound old-timey there too (on by default; untick "Old-cartoon sound in Timeless River" to keep them clean).
  **Play new, old-timey** previews it.
- Each world has 0-2 extra lines of its own (like the partner call: "Aladdin!", "Beast!"...). Swap-E lists all 42 and
  shows how many worlds use each one.
- **Match game loudness** (top bar, on by default) brings each new line to the same loudness as the line it replaces,
  so quiet home recordings don't vanish in battle. **Louder** / **Quieter** nudge one line by 2 dB.
- **Characters:** `sora` (15 worlds, 42 lines), `riku` (The World That Never Was, 20 lines, named) and `roxas`
  (playable Roxas in the prologue, 35 lines; press F2 to name them). The box accepts other names (e.g. `donald`), but
  those are untested.

## Building from source
.NET 10 SDK, Windows: `dotnet publish src -c Release -o app`. The zip layout is `app\` (the build), `assets\`,
`tools\`, `labels\` and a blank `settings.json`.

## Licence
Swap-E is MIT licensed (`LICENSE`). The bundled tools (vgmstream, KHPC Sound Tools' MultiEncoder, oggenc) keep their own
licences. See `THIRD-PARTY-NOTICES.md` and `licenses\`. The source for the GPL'd oggenc is attached to each release.

Swap-E is a fan tool. It ships no game files, and isn't affiliated with Disney or Square Enix.
