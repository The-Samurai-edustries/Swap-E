# Third-party notices

Swap-E itself is MIT licensed (see `LICENSE`). It ships these tools unmodified in `tools\` and runs each one as a
separate program. Each one keeps its own licence. Full licence texts are in `licenses\`.

| Tool | Where in the zip | Licence | Source |
|---|---|---|---|
| **vgmstream** r2168 (decodes the game's voice banks) | `tools\vgmstream\` | ISC-style (`tools\vgmstream\COPYING`) | https://github.com/vgmstream/vgmstream |
| ↳ FFmpeg libraries in vgmstream's build (`avcodec`/`avformat`/`avutil`/`swresample-vgmstream-*.dll`) | `tools\vgmstream\` | LGPL-2.1 or later (`licenses\LGPL-2.1.txt`) | https://ffmpeg.org/download.html (built by the vgmstream project: https://github.com/vgmstream/vgmstream/tree/master/ext_libs) |
| ↳ mpg123 (`libmpg123-0.dll`) | `tools\vgmstream\` | LGPL-2.1 (`licenses\LGPL-2.1.txt`) | https://www.mpg123.de/ |
| ↳ libvorbis (`libvorbis.dll`) | `tools\vgmstream\` | BSD-3-Clause (`licenses\libvorbis-COPYING.txt`) | https://xiph.org/vorbis/ |
| ↳ Speex (`libspeex-1.dll`) | `tools\vgmstream\` | BSD-3-Clause (`licenses\speex-COPYING.txt`) | https://www.speex.org/ |
| ↳ CELT (`libcelt-0061.dll`, `libcelt-0110.dll`) | `tools\vgmstream\` | BSD-2-Clause (`licenses\celt-COPYING.txt`) | https://gitlab.xiph.org/xiph/celt |
| **KHPC Sound Tools** 1.0.1, MultiEncoder by Leinxad (rebuilds the voice banks) | `tools\MultiEncoder\` | Apache-2.0 (`licenses\Apache-2.0.txt`) | https://github.com/Leinxad/KHPCSoundTools |
| **oggenc** from vorbis-tools 1.4.0, Xiph.Org Foundation (used by MultiEncoder) | `tools\MultiEncoder\tools\oggenc\` | GPL-2.0 (`licenses\GPL-2.0.txt`) | Exact source: `vorbis-tools-1.4.0.tar.gz`, attached to every Swap-E GitHub release and at https://downloads.xiph.org/releases/vorbis/vorbis-tools-1.4.0.tar.gz (SHA-256 `a389395baa43f8e5a796c99daf62397e435a7e73531c9f44d9084055a05d22bc`) |

## Not included
- **FFmpeg** (`ffmpeg.exe`, used to read the sound files you drop in) is **not** shipped. Install-E-r points you to the
  official Windows builds (https://www.gyan.dev/ffmpeg/builds/, linked from https://ffmpeg.org/download.html) and
  Swap-E finds it there or in Settings.
- **OpenKH** (extracts the banks and loads the mod) is **not** shipped. Get it from https://openkh.dev/.
- **Microsoft adpcmencode3.exe**, which KHPC Sound Tools normally bundles, is left out. It's a Windows SDK tool we can't
  redistribute, and KH2's battle voices are Ogg Vorbis, so Swap-E never needs it.
- **No game files.** Swap-E reads the voices from your own copy of Kingdom Hearts HD 1.5+2.5 ReMIX and never ships
  any. Kingdom Hearts is © Disney and Square Enix. Swap-E is a fan tool and isn't affiliated with either company.
