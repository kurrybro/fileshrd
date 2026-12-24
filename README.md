# Wavekeep

A Windows desktop app for saving audio from YouTube videos. Paste one link or a batch, choose a format, and save the files to a folder on your computer.

**Windows 11 x64** · **C# and WPF** · [MIT License](LICENSE) · [@kurrybro](https://github.com/kurrybro)

![Wavekeep’s black and green converter with four format options](docs/converter.png)

[Downloads view](docs/downloads.png) · [About and credits](docs/about.png) · [Third-party tools](CREDITS.txt)

## Get started

1. Open **Wavekeep.exe** from a Windows build or [build it yourself](#build-from-source).
2. Paste one public video URL per line. Standard YouTube, YouTube Music, Shorts and youtu.be links work.
3. Choose **Original** to preserve the best audio stream available to the downloader, or pick another format for your player or editor.
4. Choose a save folder and press **Save audio** or **Ctrl+Enter**. The default folder is **Music\Wavekeep**.
5. On first use, approve the audio tool setup. Wavekeep checks for matching tools from version 1 before downloading anything missing from GitHub. A clean install downloads about 100 MB and needs about 330 MiB once installed, plus room for temporary files.

**Downloads** shows the current session. You can cancel a job, retry an error, open a file or reveal it in Explorer. Clearing the list leaves saved files on disk. Duplicate links in a batch are combined. Repeat saves get numbered filenames.

Use Wavekeep only with material you own or have permission to download. Check the applicable platform terms. A watch link with a playlist or timestamp saves the full selected video. Playlist-only links, live broadcasts, sign-in flows and protected streams are unsupported.

## Audio formats

| Option | Output | When to choose it |
| --- | --- | --- |
| Original | Stream copy, usually Opus or M4A | Keep the source audio without another encode |
| MP3 | 320 kbps stereo | Play on a wide range of devices |
| FLAC | 24-bit lossless compression | Edit decoded audio with smaller files than WAV |
| WAV | 24-bit PCM | Import into editors that expect uncompressed samples |

Wavekeep checks that the result contains readable audio before saving it. It preserves existing files and adds title and artist metadata where supported. Converting a compressed source to FLAC or WAV cannot restore missing detail.

## Build from source

Use Windows 11 x64 with the built-in .NET Framework 4.x compiler, PowerShell, curl and tar. No package restore or external SDK is needed. Open PowerShell in the repository root and run the following commands.

```powershell
.\build.ps1 -Test
.\dist\Wavekeep.exe
```

The build writes the app, MIT license, credits and an executable checksum to **dist**. Local builds are unsigned. The executable contains the interface, application code and notices. The third-party programs are separate.

| Command | Coverage |
| --- | --- |
| `.\build.ps1` | Compile the Windows app without network access |
| `.\build.ps1 -Test` | Run input validation and render the WPF interface locally |
| `.\build.ps1 -Media` | Set up the tools in a test folder, then verify the export formats, stream copies and cancellation with local fixtures |
| `.\build.ps1 -Live` | Also test the UI queue against a short public [downloader test clip](https://www.youtube.com/watch?v=DTi8wZ1a1TA) |

The [Windows workflow](.github/workflows/build.yml) runs the media checks and uploads the contents of **dist** as a workflow artifact. It does not contact YouTube or publish releases. Test files and build outputs are ignored by Git.

## Privacy and maintenance

- Conversion happens on your PC. Downloads contact YouTube and its media servers. The app has no account system, analytics or remote conversion service. It does not import browser cookies.
- The format and folder are saved in `%LOCALAPPDATA%\Wavekeep\preferences.txt`. Installed tools live under `%LOCALAPPDATA%\Wavekeep\tools-2`. The recent download list is kept in memory.
- Initial setup checks SHA-256 hashes for the downloaded files and extracted executables against [pinned values](src/Tools.cs). A failed setup can be retried from **About**.
- If a video fails, check that it plays while signed out. For repeated failures on public links, try **About → Update yt-dlp**. This explicitly invokes the upstream updater and can replace the originally pinned yt-dlp version.
- To uninstall, close Wavekeep and remove its executable and the **tools-2** folder. Earlier Wavekeep versions share the preferences file.

## Credits

Wavekeep is maintained by [@kurrybro](https://github.com/kurrybro). The application code, interface and artwork are released under the [MIT License](LICENSE).

[yt-dlp](https://github.com/yt-dlp/yt-dlp), [Deno](https://github.com/denoland/deno) and [FFmpeg](https://ffmpeg.org/) are independent projects. Their authors, versions, upstream licenses and source links are listed in [CREDITS.txt](CREDITS.txt) and in **About → License & credits**.
