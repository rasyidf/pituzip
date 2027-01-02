PituZip now opens archives from links, finds text inside archives, speaks five languages, and has a clearer window.

This is the first release after 0.3.0, so it also has everything from 0.4.0 and 0.5.0. The [changelog](https://github.com/rasyidf/pituzip/blob/v0.6.0/CHANGELOG.md) has the full list.

**The window**

- New: sidebars you can resize, and places you can hide, sort and add
- New: type a path above the list, also into an archive
- New: compare a checksum with a published one
- New: Pause and Gentle for long work, with the speed and the time left in the status bar
- New: German, Indonesian, Japanese and Simplified Chinese. PituZip follows your system, or choose a language in the settings
- New: Properties, presets and more commands in the right-click menu, and settings for the types of archives that open in PituZip
- Changed: buttons that lose something for good are red, and Enter chooses Cancel there

**Archives**

- New: open an archive from a link, look inside, and take out only the files you want. PituZip fetches only what is needed if the server can send parts. See the [guide](https://pituzip.rasyid.dev/guide.html#links)
- New: find text in the files of an archive, with In files beside the search box
- New: save the whole files of a damaged archive to a new one, with a list of what is lost. This is not a repair
- New: convert archives to another format, compression or password, also several at once
- New: create tar.zst and zst, and self-extracting 7z files for Windows
- New: add to an existing archive, put the date in the name, and move the originals or the archive to the trash when done
- New: symbolic links are kept in 7z, zip and tar archives
- New: a command line without a window. See the [guide](https://pituzip.rasyid.dev/guide.html#command-line)
- Changed: 7z, xz, tar.xz and zip archives at Normal are created faster on several processor cores, and are 1 to 5 % larger. Maximum and Ultra still make the smallest files
- Fixed: a 7z archive with a missing part now says so, instead of leaving out files without a warning

**Good to know**

- PituZip can connect now, but **only to addresses you give it**. It sends no statistics and does not look for updates
- Plugins made by others can no longer be installed or loaded. The app is now compiled for each system, which makes it much smaller

PituZip is an early version around a proven core, the 7-Zip library. An earlier build of the Windows version has been tried by hand on one computer with Windows 11, and the Linux version is untested by hand. Opening links and the new window have only been tried by hand on a Mac. Keep a copy of archives you can't replace before you edit them.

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
