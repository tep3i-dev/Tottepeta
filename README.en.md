<div align="center">

[日本語](README.md) | **English**

<img src="docs/images/icon.png" alt="" width="128">

# Tottepeta

<sub><i>Snap it, stick it.</i></sub>

### Record it, then just copy and paste

A Windows app that records your screen and turns it into a **light MP4 file you can drop straight into an email or chat**.<br>
Just pick one of three presets, and you get the right balance without worrying about quality or size settings.

![Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4?logo=windows&logoColor=white)
![No admin rights](https://img.shields.io/badge/admin%20rights-not%20needed-22C55E)
![ffmpeg bundled](https://img.shields.io/badge/ffmpeg-bundled-6366F1)

<img src="docs/images/en/demo.gif" alt="Recording Blender by selecting a region, then saving it with a destination preset" width="800">

<sub>Example: record your steps in a 3D app and share them right away</sub>

</div>

> [!NOTE]
> The app is available in English and Japanese. By default it follows your Windows display language (Japanese if Windows is in Japanese, English otherwise), and you can switch it under ⚙ → 言語 / Language. In English, the default file name starts with "Recording".

---

## ❋ Features

- **Start recording right away** — just pick Window, Region, or Full screen
- **Three recording recipes** — *Mail* (≤ 10 MB), *Standard* (≤ 25 MB), and *High quality*
- **Share instantly** — the saved file can be put on the clipboard, ready to paste straight into Teams or PowerPoint
- **Cut the start and end** — remove the unneeded beginning and end, keeping only the part you want to show
- **Cursor and clicks (on/off)** — clicks are highlighted, so walkthroughs are easy to follow
- **Mic and PC audio (on/off)** — record your narration and the app's sound together
- **Portable version available** — no installation, and no admin rights needed

## ❋ How it works

### 1. Record

Choose how to record: **Window**, **Region**, or **Full screen**. Drag to select a region.

<img src="docs/images/en/launcher.png" alt="The launcher with large Window, Region and Full screen buttons, plus Mic, PC audio and Cursor toggles" width="640">

While recording, a small bar and a red frame appear. **Neither of them shows up in the video.** Pause and stop from the bar or with hotkeys (`Ctrl+Shift+Alt+P` / `Ctrl+Shift+Alt+S`).

<img src="docs/images/en/recording.png" alt="Recording in progress: a red frame around the region, with a bar showing elapsed time, pause and stop" width="720">

### 2. Trim and choose

Trim the start and end, then pick a recording recipe: **Mail**, **Standard**, or **High quality**. Each option shows its estimated size.

<img src="docs/images/en/preview.png" alt="The save screen: video preview, trim timeline, and the Mail / Standard / High quality options with estimated sizes" width="720">

### 3. Send

Click **Copy** and paste it into your email or chat. That's it.

<img src="docs/images/en/completion.png" alt="The saved screen showing the file name and size, with Copy and Open folder buttons" width="560">

Here is an actual video saved this way (Standard, 1.5 MB).

https://github.com/user-attachments/assets/73db9b63-cce6-45c8-ae64-ff4b44d6a55f

## ✎ Fine-tuning

### Record your mic and PC audio

Turn on **Mic** and **PC audio** on the launcher's bottom row (they turn blue) to record sound along with the video. The mic is your Windows default microphone. PC audio is just that app's sound when you record a window, or the whole PC's sound for a region or full screen. With both on, they are mixed into a single audio track. If your PC has no microphone, the Mic button doesn't appear.

<img src="docs/images/en/launcher-toggles.png" alt="The launcher with Mic, PC audio and Cursor all turned on (blue) on the bottom row" width="640">

While recording, a level meter for each input appears next to the stop button on the recording bar. On the save screen you can choose, per input, whether to include it; the meter next to each shows whether there's sound at the playback position.

<img src="docs/images/en/audio-options.png" alt="The bottom of the save screen: checkboxes for mic audio, PC audio and include mouse cursor, with level meters" width="720">

### Show the cursor and clicks

With **Cursor** on, the cursor in the video gets a translucent circle around it, and a ring spreads out where you click, showing what was pressed. The cursor isn't burned into the recording; it's added when you save. This means that even after recording, you can change whether it's included with **Include mouse cursor** on the save screen.

<img src="docs/images/cursor.gif" alt="A clip from the video saved above: a yellow circle around the cursor, and a red ring spreading out the moment the cube is clicked" width="600">

### Keep the launcher on top

Click the pin at the bottom right of the launcher (it turns blue) to keep the launcher in front of other windows instead of hiding behind them. You can start recording right away while working in the app you want to capture. Click it again to turn it off.

<img src="docs/images/en/pin.png" alt="The pin at the bottom right of the launcher turned on (blue), with the Always on top tooltip" width="640">

### Start recording when you're ready

By default, recording starts as soon as you select the region. To get set up first, open ⚙ on the launcher and, under **Start recording**, choose **Bar button (Ctrl+Shift+Alt+S)**.

<img src="docs/images/en/menu.png" alt="The launcher's ⚙ menu: pick the language on the left, and under Start recording on the right choose between starting right after selecting the region and starting with the recording bar button (Ctrl+Shift+Alt+S)" width="640">

Then, after you select the region, the recording bar shows **Standing by**. Press **Start recording** or `Ctrl+Shift+Alt+S` to begin; the same key stops it. Press × to cancel the recording without saving.

<img src="docs/images/en/standby.png" alt="The recording bar standing by, with Start recording (Ctrl+Shift+Alt+S) and × buttons above the region" width="720">

### Trim the video length

On the save screen, drag the handles at either end of the timeline to cut unwanted time from the start and end. The kept range and its length appear below the timeline on the right, and the estimated sizes are recalculated for the new length. Only the start and end can be cut; you can't remove a section from the middle.

<img src="docs/images/en/trim.png" alt="Trimming: both timeline handles moved inward to keep 21.0 seconds, from 0:05.8 to 0:26.9, with estimated sizes for the kept length" width="720">

### Crop to just the area you want

To send only part of the picture, check **Crop video**. A frame appears over the video: drag its corners or edges to resize it, and drag inside it to move it. Dragging outside the frame draws a new one. Everything outside the frame is dimmed, and the estimated sizes are recalculated for the cropped video.

<img src="docs/images/en/crop.png" alt="Crop video: a white frame on the preview surrounds only the 3D viewport, the area outside is dimmed, and the estimated sizes reflect the cropped video" width="720">

## ▷ Works with anything on screen

Record what you do on the desktop and in all kinds of apps.

<table>
<tr>
<td align="center" width="33%"><img src="docs/images/demo-sheet.gif" alt="Entering sales figures in a spreadsheet app, adding a total and creating a chart" width="100%"><br><sub><b>Spreadsheet steps</b><br>How to make the total and chart</sub></td>
<td align="center" width="33%"><img src="docs/images/demo-paint.gif" alt="Drawing a sun, a house and hills in Paint" width="100%"><br><sub><b>Drawing process</b><br>How to use the palette and tools</sub></td>
<td align="center" width="33%"><img src="docs/images/demo-solitaire.gif" alt="Moving cards in Solitaire and placing them on the foundation" width="100%"><br><sub><b>Game screens</b><br>For tutorials</sub></td>
</tr>
</table>

## ⇩ Download

Get one of these from [Releases](../../releases/latest).

| | File | Best for |
|---|---|---|
| **Portable** | `Tottepeta-<version>-portable.zip` | Unzip and run `Tottepeta.exe`. Works from a USB stick, too |
| **Installer** | `Tottepeta-<version>-setup.exe` | Launch from the Start menu. No admin rights needed |

Both include ffmpeg for exporting, so there's nothing else to set up.
Keep the portable version's folder together (if you move `Tottepeta.exe` on its own, it can't find ffmpeg and won't work).

> [!NOTE]
> The app isn't code-signed yet, so Windows SmartScreen may warn you on first launch. Click "More info" → "Run anyway" to start it.

### Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11
- Exports use your PC's GPU (NVIDIA / AMD / Intel) or Windows' built-in encoder

## ➢ Questions you might have

<details>
<summary>Will the recording bar or the red frame appear in my video?</summary>

No. They're excluded from capture using a Windows feature (Windows 10 version 2004 or later).
</details>

<details>
<summary>Which GPU is being used?</summary>

Open ⚙ → **About**. The **Export** row shows something like "This PC's AMD GPU (AMF)".
</details>

<details>
<summary>What if the app crashes while recording?</summary>

The next time you start it, you can recover what was recorded so far. Logs are available from ⚙ → **Open log**.
</details>

<details>
<summary>Can I use my own ffmpeg?</summary>

Yes. Set the `TOTTEPETA_FFMPEG` environment variable to the path of your ffmpeg.exe and it will be used instead of the bundled one.
</details>

## ❯ For developers

<details>
<summary>Build, project layout, and releases</summary>

### Build and run

Requires the .NET 10 SDK (pinned to 10.0.4xx in `global.json`).

```powershell
dotnet test tests/Tottepeta.Core.Tests
dotnet run --project src/Tottepeta.App
```

Exporting needs ffmpeg. The app looks at `TOTTEPETA_FFMPEG`, then the bundled `ffmpeg\ffmpeg.exe` next to the exe, then PATH, and uses the first one that can export
(GPU or Windows built-in encoders; libx264 if the ffmpeg you point to has it). During development, the ffmpeg on PATH is used.

### Layout

| Project | Role |
|---|---|
| `src/Tottepeta.Core` | Platform-independent logic (bitrate planning, ffmpeg arguments, recording pipeline, cursor compositing). Intended to be shared with a future macOS version |
| `src/Tottepeta.Windows` | Windows.Graphics.Capture / Media Foundation / Win32 implementations |
| `src/Tottepeta.App` | WPF UI. Wires the Windows implementations into Core's interfaces |
| `tests/Tottepeta.Core.Tests` | Unit tests for Core |
| `spikes/Tottepeta.Spike` | Console for technical experiments (`probe` / `record-*` / `export` / `clipboard` / `mic-test`) |

The spec ([docs/screenrec-spec.md](docs/screenrec-spec.md)) and the implementation plan with findings and decisions ([docs/implementation-plan.md](docs/implementation-plan.md), §5) are in Japanese.

### Releases (GitHub Releases)

Pushing a `v*` tag runs the `release` workflow, which builds a portable zip and an installer with the LGPL build of ffmpeg and puts them in a draft release.
The ffmpeg sources stay in the `ffmpeg-deps-*` release and are linked from the release notes and `ffmpeg\README.txt` (don't delete the `ffmpeg-deps-*` release that a published version refers to).

The bundled ffmpeg is built first by the `ffmpeg-deps` workflow (run manually) with a minimal configuration; its tag and SHA256 go into `build/ffmpeg/deps.json`.
Versions are pinned in `build/ffmpeg/versions.env`. To package locally:

```
pwsh build/package.ps1 -Version 0.1.0 -FfmpegZip <ffmpeg-lgpl-win64.zip> -FfmpegSourceUrl <URL of the ffmpeg-deps release> -Installer
```

### Dependencies

Kept to a minimum:

| Package | Why |
|---|---|
| Vortice.Direct3D11 / Vortice.MediaFoundation (MIT) | D3D11 to read back WGC frames, and the SinkWriter for recording, from C# |
| xUnit (tests only) | Unit tests |

WinRT (Windows.Graphics.Capture) comes from the C#/WinRT projection included in the `net10.0-windows10.0.22621.0` TFM, with no extra packages.
</details>

## ♡ Support

Tottepeta is free and open source. If you like it, you can support it here:

- **GitHub Sponsors**: … coming soon
- **BOOTH** (Japanese shop): a supporter edition, identical to the free download … coming soon

## § License

Tottepeta is released under the [MIT License](LICENSE).
The names "Tottepeta" and "録ってペタッ" and the logo (icon) are not covered by the MIT License. If you distribute a modified or derived version, please use a different name and icon.

Licenses for the bundled software (ffmpeg, LGPL v2.1 or later, and others) are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
