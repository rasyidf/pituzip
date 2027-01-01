PituZip now speaks five languages, is about a third of the size to download, and is easier to use from other apps.

- New: German, Indonesian, Japanese and Simplified Chinese. PituZip follows your system, or choose a language in the settings
- New: convert archives to another format, compression or password, also several at once
- New: put the date in the name, add to an existing archive, and move the originals to the trash after a test
- New: self-extracting 7z files for Windows, and comments for zip archives
- New: symbolic links are kept in 7z, zip and tar archives
- New: a command line without a window, to list, test, extract, create, change and convert archives. See the [guide](https://pituzip.rasyid.dev/guide.html#command-line)
- New: Pause and Continue for long work
- New: go to the previous and next file in the preview, and zoom pictures
- New: open a file in its default app, or choose another app from the arrow beside it
- New: Properties in the right-click menu, and commands that compress at once, also with a preset
- New: a table to create, edit and remove presets
- New: settings for the types of archives that open in PituZip, the icon in the menu bar or notification area, and the right-click menu of File Explorer on Windows
- Changed: 7z, xz and tar.xz archives at Normal are created up to three times as fast, and are 1 to 5 % larger. Maximum and Ultra still make the smallest files
- Changed: the app is compiled for each system, so it is much smaller. On a Mac with Apple silicon, the download is 24 MB
- Changed: plugins made by others can no longer be installed or loaded. The settings list what is built in
- Fixed: the buttons on the View tab work, and show whether they are on

PituZip is an early version around a proven core, the 7-Zip library. The Windows and Linux versions are new. The Windows version has been tried by hand on one computer with Windows 11, and the Linux version is untested by hand. Keep a copy of archives you can't replace before you edit them.

**Coming from 0.3.0?** Replace the old app with the new one. Your settings, recent archives and saved passwords stay. A Mac may ask once whether PituZip can use the passwords in the Keychain.

**Which file?**

| Computer | File |
| --- | --- |
| Mac with Apple silicon, macOS 14 or later | `PituZip-macos-arm64.dmg` |
| Mac with Intel, macOS 14 or later | `PituZip-macos-x64.dmg` |
| Windows 10 or 11, 64-bit | `PituZip-windows-x64.zip` |
| Linux, 64-bit Intel or AMD | `PituZip-linux-x64.tar.gz` |
| Linux, 64-bit ARM | `PituZip-linux-arm64.tar.gz` |

**First start:** the app is not signed with a paid certificate, so macOS and Windows warn about it. The [guide](https://pituzip.rasyid.dev/guide.html#install) has the steps for each system.

`7z2606-src.7z` is the unchanged source code of the 7-Zip library in the app. `SHA256SUMS` has the checksums.
