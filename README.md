# PituZip

An archive manager for macOS, Windows and Linux, free for noncommercial use. Browse, extract, create and edit archives in one window, using the original 7-Zip engine.

**[Download](https://github.com/rasyidf/pituzip/releases/latest)** · [Website](https://pituzip.rasyid.dev/) · [User guide](https://pituzip.rasyid.dev/guide.html)

![A 7z archive open in PituZip, with the file list and the details of the selected file](docs/images/archive-light.webp)

- Opens 7z, zip, rar, tar, gz, xz, zst, iso, dmg, cab and [about 40 more formats](https://pituzip.rasyid.dev/guide.html#formats)
- Opens rar archives in several parts, and archives inside other archives
- Opens archives from [links](https://pituzip.rasyid.dev/guide.html#links), and fetches only what you use if the server allows it
- Creates 7z, zip, tar, tar.gz, tar.xz, tar.bz2, tar.zst, gz, xz, bz2, zst and wim archives, with AES-256 passwords for 7z and zip
- Compresses on several processor cores, at Normal also for one large zip, 7z or xz file
- Adds the date to the name, adds only new and newer files to an archive, and moves the originals to the trash after a test
- Shows the folder after extracting, and moves the archive to the trash if everything came out and you want that
- Encrypts any of these as a whole with [age](https://age-encryption.org), such as `photos.tar.gz.age`, and opens such files
- Splits archives into parts
- Makes 7z archives that unpack themselves on Windows
- Opens self-extracting files without starting them, and shows what is known about the program in them
- Saves the files that are still whole in a damaged archive to a new one
- Converts archives to another format, compression or password
- Extracts, tests or converts several archives at once
- Lists, tests, extracts, searches, creates, changes, converts and rescues archives from the [command line](https://pituzip.rasyid.dev/guide.html#command-line), without a window
- Adds, renames and deletes files inside 7z, zip and tar archives
- Searches names in all folders of an archive and text inside its files, and shows CRC-32, MD5, SHA-1, SHA-256 and SHA-512 checksums
- Creates and checks `.sha256` files
- Keeps symbolic links in 7z, zip and tar archives, and skips those that lead out of the folder
- Keeps the mark of downloaded archives on extracted files, so macOS and Windows can check programs
- Shows text, pictures and archives without another app, and shows and edits archive comments
- Drags and copies files out of archives, and pastes files into them
- Shows what takes the space in a folder or archive, and how well it compresses
- Has dialogs in three sizes: Simple, Advanced and Professional, up to word size, solid blocks and 7-Zip parameters, and saves choices as presets
- Shows the progress of each file and of everything, can be paused, and can work in the background
- Is in English, German, Indonesian, Japanese and Simplified Chinese
- Saves passwords if you want, in the password store of your system, and uses the one that fits the name of an archive
- Only connects to addresses you give it, when you open a link. It sends no statistics and does not look for updates

"Pitu" is Javanese for seven.

## Status

PituZip is an early version of an app around an old and proven core. The 7-Zip library by Igor Pavlov reads all formats, and
packs and encrypts nearly everything. PituZip adds the window around it, and writes ordinary zip files itself, on all processor cores.
New zst files come from ZstdSharp, a version of Zstandard in C#.
The Windows and Linux versions are new. The Windows version has been tried by hand on one computer with Windows 11. The Linux
version is untested by hand; so far only automated tests have run there.
Opening links is new in 0.5, and has only been tried by hand on a Mac.

## Install

| Computer | File in the [latest release](https://github.com/rasyidf/pituzip/releases/latest) |
| --- | --- |
| Mac, macOS 14 or later | `PituZip-macos-arm64.dmg` (Apple silicon) or `PituZip-macos-x64.dmg` (Intel) |
| Windows 10 or 11, 64-bit ([0.3.0](https://github.com/rasyidf/pituzip/releases/tag/v0.3.0)) | `PituZip-windows-x64.zip` |
| Linux, glibc 2.35 or later ([0.3.0](https://github.com/rasyidf/pituzip/releases/tag/v0.3.0)) | `PituZip-linux-x64.tar.gz` (Intel, AMD) or `PituZip-linux-arm64.tar.gz` |

Version 0.6.0 is for Mac only so far. For Windows and Linux, the newest files are those of 0.3.0.

The app is not signed with a paid certificate, so macOS and Windows block or warn about the first start. The
[guide](https://pituzip.rasyid.dev/guide.html#install) has the steps for each system.

## Build

You need the .NET 10 SDK and a C++ compiler: the Xcode command line tools on macOS, gcc and `libarchive-tools` on Linux, or
Visual Studio with C++ and 7-Zip on Windows. The package scripts compile ahead of time, which also needs clang on Linux.

```sh
scripts/build-engine.sh        # once: builds the 7-Zip 26.06 library into native/<rid>/. On Windows: build-engine.ps1
scripts/fetch-sfx.sh           # once, for self-extracting files: gets 7z.sfx from the official 7-Zip installer
dotnet run --project src/PituZip.App -- [archive]
dotnet test
scripts/package-macos.sh       # writes dist/PituZip.app and a disk image
scripts/package-portable.sh    # the same for Linux, and for Windows in Git Bash
```

[CONTRIBUTING.md](CONTRIBUTING.md) explains how the code is organised, [CHANGELOG.md](CHANGELOG.md) lists what changed, and
[ROADMAP.md](ROADMAP.md) what is planned, with measurements.

## Licence

Copyright © 2026 Muhammad Fahmi Rasyid (rasyidf) and BWDX Studio.

PituZip is free for noncommercial use, under the [PolyForm Noncommercial License 1.0.0](LICENSE.md). You may read, change and
share the code, and make forks, but not use or sell PituZip or a fork commercially. For commercial use, ask for a licence through
[rasyid.dev](https://rasyid.dev/). Versions up to 0.2.0 are under the GNU LGPL. [NOTICE.md](NOTICE.md) has the details.

It includes the 7-Zip library, copyright © Igor Pavlov, which stays under the
[GNU LGPL](packaging/licenses/7-Zip-LGPL-2.1.txt). Its RAR code has an extra restriction: it may not be used to develop a
RAR (WinRAR) compatible archiver. Some parts of the library are under BSD licences. The app keeps the library in a separate
file, so you can replace it, and each release includes the library's source code. All licence texts are in the
`licenses` folder (on macOS inside the app, in `Contents/Resources`).

Since 0.4, PituZip does not load plugins of others. Plugins made by others are not part of PituZip. The project does not own,
check or endorse them, has no rights to them, and accepts no liability for them, as far as the law allows. Their authors are
[responsible](src/PituZip.Plugins/README.md#your-responsibility) for what they do and for the rights and licences they need.

PituZip is not affiliated with 7-Zip or WinRAR.
