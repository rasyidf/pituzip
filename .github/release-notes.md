PituZip now opens archives from links, finds text inside archives, and saves what is whole in a damaged one.

- New: open an archive from a link, look inside, and take out only the files you want. PituZip fetches only what is needed if the server can send parts. See the [guide](https://pituzip.rasyid.dev/guide.html#links)
- New: find text in the files of an archive, with In files beside the search box
- New: save the whole files of a damaged archive to a new one, with a list of what is lost. This is not a repair
- New: create tar.zst archives, and zst for one file
- New: show the folder or the new archive when done, and move the archive or the originals to the trash, never, after asking or always. An archive only goes if everything in it was extracted
- New: self-extracting files show what is known about the program in them, and PituZip never starts it
- New: an icon for each common type of archive
- New on the command line: `search`, `rescue` and `inspect`, and links for most commands that read
- Changed: PituZip can connect now, but **only to addresses you give it**. It sends no statistics and does not look for updates
- Fixed: a 7z archive with a missing part now says so, instead of leaving out files without a warning

PituZip is an early version around a proven core, the 7-Zip library. The Windows version has been tried by hand on one computer with Windows 11, and the Linux version is untested by hand. Opening links is new and has only been tried by hand on a Mac, with a server on the same computer. Keep a copy of archives you can't replace before you edit them.

**Coming from 0.4.0?** Replace the old app with the new one. Your settings, presets, recent archives and saved passwords stay. A Mac may ask once whether PituZip can use the passwords in the Keychain.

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
