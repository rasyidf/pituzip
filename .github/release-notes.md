PituZip now runs on Windows and Linux too, has a new window, and opens more kinds of archives.

- New: versions for Windows and Linux
- New: one window with two views. Start has large buttons and your recent archives. Explorer lists folders and archives in one place, and an archive opens like a folder
- New: a compact ribbon with the tabs Home, Archive and View
- New: a settings window, for the theme, the explorer, new archives, extracting and plugins
- New: right-click menus that fit what you click, with Extract here, Extract to a folder with the archive's name, Open in default app and Compress this folder
- New: opens RAR archives in several parts (`.part1.rar`, `.r00`), and files cut into numbered parts (`.001`), from any of the parts
- New: opens archives inside archives. A `.tar.gz` or similar file goes straight to its content
- New: double-click a file in an archive to open it with its usual app
- New: search by name in a folder and everything below it
- New: the create and extract dialogs have three levels, Simple, Advanced and Professional. The higher ones add word size, solid block size, splitting into parts, 7-Zip parameters, a memory estimate, name patterns and a choice of folders
- New: creates tar.gz, tar.xz, tar.bz2, gz, xz, bz2 and wim
- New: a password for every format. Choose age at the Advanced or Professional level to encrypt the whole file, such as `photos.tar.gz.age`
- New: asks for each file that already exists, if you want
- New: more columns, and a list of all files without their folders
- New: CRC-32, MD5, SHA-1, SHA-256 and SHA-512 checksums, to compare with published ones
- New: creates `.sha256` files, and checks files against lists such as `SHA256SUMS`
- New: extracts or tests several archives at once, each to its own folder
- New: saves the choices of the create dialog as named presets
- New: plugins can add formats, columns, views, panels, checksums and encryption. They only run after you trust them
- Faster: extracts and tests zip files on up to 8 processor cores
- New: sorts files by type in 7z archives, which can make them smaller
- Changed: closing an archive shows the folder it is in
- Fixed: files from a downloaded archive keep the mark that they came from the internet, so macOS and Windows check programs before they run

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
