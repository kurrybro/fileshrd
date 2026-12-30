# fileshrd

A Windows desktop app for saving audio from YouTube videos and downloadable SoundCloud tracks. Paste one link or a batch, choose a format, and save the files to a folder on your computer.

**Windows 11 x64** · **C# and WPF** · [MIT License](LICENSE) · [@kurrybro](https://github.com/kurrybro)

![fileshrd’s black and green converter with four format options](docs/converter.png)

[Downloads view](docs/downloads.png) · [SoundCloud example](docs/soundcloud.png) · [Update preview](docs/update.png) · [About and credits](docs/about.png) · [Third-party tools](CREDITS.txt)

## Get started

1. Get **[fileshrd.exe](https://github.com/kurrybro/fileshrd/releases/latest/download/fileshrd.exe)** from the [latest release](https://github.com/kurrybro/fileshrd/releases/latest) and put it in a folder you can write to, or [build it yourself](#build-from-source).
2. Paste one YouTube video or SoundCloud track link per line. You can mix both in one batch. YouTube Music, Shorts and youtu.be links also work.
3. Choose **Original** to keep the SoundCloud original or the best available YouTube audio, or pick another format for your player or editor.
4. Choose a save folder and press **Save audio** or **Ctrl+Enter**. The default folder is **Music\fileshrd**.
5. On first use, approve the audio tool setup. fileshrd checks for matching tools from earlier versions before downloading anything missing from GitHub. A clean install downloads about 100 MB and needs about 330 MiB once installed, plus room for temporary files.

**Downloads** shows the current session. You can cancel a job, retry an error, open a file or reveal it in Explorer. Clearing the list leaves saved files on disk. Duplicate links in a batch are combined. Repeat saves get numbered filenames.

Use fileshrd only with material you own or have permission to download. Check the applicable platform terms. A watch link with a playlist or timestamp saves the full selected video. Playlist-only links, live broadcasts, private links and protected streams are unsupported.

## SoundCloud

Paste a public track link such as `soundcloud.com/artist/track`. Mobile links and `on.soundcloud.com` links that redirect to a track also work. If a share link fails, copy the full track address from your browser.

fileshrd requests only the original that the creator has [enabled for download](https://help.soundcloud.com/hc/en-us/articles/115003448787-Downloading-tracks). SoundCloud often requires sign-in. If the row says **awaiting file**, the rest of your queue will keep running.

1. Click **Open track** and sign in on SoundCloud in your browser.
2. Select **Download file** on the track page. If the option is missing, the original is unavailable. You can remove inactive rows with **Clear inactive**.
3. In fileshrd, click **Choose file** and select the audio you just saved. fileshrd exports it to the format and folder you chose and keeps your downloaded file intact.

fileshrd does not collect login details or substitute a playback stream for a download.

## Audio formats

| Option | Output | When to choose it |
| --- | --- | --- |
| Original | SoundCloud original or YouTube stream copy, usually Opus or M4A | Keep the source audio without another encode |
| MP3 | 320 kbps stereo | Play on a wide range of devices |
| FLAC | 24-bit lossless compression | Edit decoded audio with smaller files than WAV |
| WAV | 24-bit PCM | Import into editors that expect uncompressed samples |

fileshrd checks that the result contains readable audio before saving it. It preserves existing files. Common SoundCloud originals such as WAV, MP3 and FLAC keep their original bytes and tags. Converted files use available title and artist information. Converting a compressed source to FLAC or WAV cannot restore missing detail.

## App updates

Starting with **2.1.0**, fileshrd checks the public [GitHub releases](https://github.com/kurrybro/fileshrd/releases) on startup and hourly while open. Select **Update & restart** when a new stable build is available. **Later** dismisses the reminder for that session. **About → Check for updates** checks immediately.

For hands-off updates, turn on **Automatically install and restart when idle** under **About**. This is off by default. At an automatic check, the app will restart only when the session list and link box are empty and the app is not busy. When a session has finished items, clear the list first or update manually. The separate **Update yt-dlp** button only updates the downloader.

The updater checks the repository owner, published tag, file size, GitHub’s SHA-256 asset digest and the executable’s version. It uses a replacement helper and keeps a backup until the new window opens. If the replacement exits before startup, the helper tries to restore and restart the previous build. A slow startup can leave the backup beside the executable. These checks rely on the GitHub account and release metadata. The builds are unsigned.

Older builds require a one-time manual upgrade. The first run can import a previously selected format and custom folder and reuse verified local tools. It leaves existing audio in place.

## Build from source

Use Windows 11 x64 with the built-in .NET Framework 4.x compiler, PowerShell, curl and tar. No package restore or external SDK is needed. Open PowerShell in the repository root and run the following commands.

```powershell
.\build.ps1 -Test
.\dist\fileshrd.exe
```

Run `.\dist\fileshrd.exe --second-monitor` to open on a secondary display when one is available. This only affects that launch.

The build writes the app, MIT license, credits and an executable checksum to **dist**. Local builds are unsigned. The executable contains the interface, application code and notices. The third-party programs are separate.

| Command | Coverage |
| --- | --- |
| `.\build.ps1` | Compile the Windows app without network access |
| `.\build.ps1 -Test` | Test mixed links, the SoundCloud sign-in handoff, release validation, replacement, rollback and the WPF interface locally |
| `.\build.ps1 -Media` | Set up the tools in a test folder, then verify SoundCloud format selection, all exports, stream copies and cancellation with local silent fixtures |
| `.\build.ps1 -Live` | Also test the UI queue against a short public [downloader test clip](https://www.youtube.com/watch?v=DTi8wZ1a1TA) |

The [Windows workflow](.github/workflows/build.yml) runs the media checks and uploads the contents of **dist** as a workflow artifact. It uses local media fixtures without contacting YouTube or SoundCloud. Test files and build outputs are ignored by Git.

For a release build, use `.\build.ps1 -Test -Version 2.2.0` with the number matching the release tag. Without an override the compiler uses [VERSION](VERSION). The separate [Prepare release workflow](.github/workflows/release.yml) creates a draft with the tested executable and checksum. See [Publishing a release](docs/publishing.md).

## Privacy and maintenance

- Update checks contact the GitHub API with the app version. They send no pasted links or audio. Approved updates download from GitHub release storage.
- Conversion happens on your PC. Downloads contact the linked service (YouTube or SoundCloud) and its media servers. The app has no account system, analytics or remote conversion service. It does not import browser cookies.
- The format and folder are saved in `%LOCALAPPDATA%\fileshrd\preferences.txt`. Installed tools live under `%LOCALAPPDATA%\fileshrd\tools-2`. The recent download list is kept in memory.
- Initial setup checks SHA-256 hashes for the downloaded files and extracted executables against [pinned values](src/Tools.cs). A failed setup can be retried from **About**.
- If a video fails, check that it plays while signed out. For repeated failures on public links, try **About → Update yt-dlp**. This explicitly invokes the upstream updater and can replace the originally pinned yt-dlp version.
- To uninstall, close fileshrd and remove its executable. Deleting `%LOCALAPPDATA%\fileshrd` also removes cached updates, tools and settings. Keep any audio you saved there.

## Credits

fileshrd is maintained by [@kurrybro](https://github.com/kurrybro). The application code, interface and artwork are released under the [MIT License](LICENSE).

[yt-dlp](https://github.com/yt-dlp/yt-dlp), [Deno](https://github.com/denoland/deno) and [FFmpeg](https://ffmpeg.org/) are independent projects. Their authors, versions, upstream licenses and source links are listed in [CREDITS.txt](CREDITS.txt) and in **About → License & credits**.
