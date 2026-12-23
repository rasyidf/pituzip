# PituZip

A free archive manager for macOS. Browse, extract, create and edit archives in one window, using the original 7-Zip engine.

**[Download](https://github.com/rasyidf/pituzip/releases/latest)** · [Website](https://pituzip.rasyid.dev/) · [User guide](https://pituzip.rasyid.dev/guide.html)

![A 7z archive open in PituZip, with the file list and the details of the selected file](docs/images/archive-light.webp)

- Opens 7z, zip, rar, tar, gz, xz, zst, iso, dmg, cab and [about 40 more formats](https://pituzip.rasyid.dev/guide.html#formats)
- Creates 7z, zip and tar archives, with AES-256 passwords for 7z and zip
- Adds, renames and deletes files inside 7z, zip and tar archives
- Lets you set the method, dictionary size, solid mode and number of threads
- Makes no network connections

"Pitu" is Javanese for seven.

## Install

PituZip needs macOS 14 or later. Download the disk image for your Mac from the
[latest release](https://github.com/rasyidf/pituzip/releases/latest) and drag PituZip to Applications:
`arm64` is for Apple silicon, `x64` for Intel.

The app is not notarized by Apple, so macOS blocks it the first time. Open it once, then go to System Settings > Privacy &
Security and choose **Open Anyway**.

## Build

You need the .NET 10 SDK and the Xcode command line tools.

```sh
scripts/build-engine.sh   # once: downloads the 7-Zip 26.06 source and builds native/<rid>/7z.so
dotnet run --project src/SevenZip.App -- [archive]
dotnet test
scripts/package-macos.sh  # writes dist/PituZip.app and a disk image
```

[CONTRIBUTING.md](CONTRIBUTING.md) explains how the code is organised. The interface is written with Avalonia, so it can run
on Windows and Linux too, but there is no engine build or testing for them yet.

## Licence

PituZip uses the same licence as 7-Zip: the [GNU LGPL](LICENSE), version 2.1 or later.

It includes the 7-Zip library, copyright © Igor Pavlov. Its RAR code has an extra restriction: it may not be used to develop a
RAR (WinRAR) compatible archiver. Some parts of the library are under BSD licences. The app keeps the library in a separate
file, so you can replace it, and each release includes the library's source code. All licence texts are in the app, in
`Contents/Resources/licenses`.

PituZip is not affiliated with 7-Zip.
