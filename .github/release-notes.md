PituZip now runs on Windows and Linux too, and opens more kinds of archives.

- New: versions for Windows and Linux
- New: opens RAR archives in several parts (`.part1.rar`, `.r00`), and files cut into numbered parts (`.001`), from any of the parts
- New: opens archives inside archives. A `.tar.gz` or similar file goes straight to its content
- New: double-click a file in an archive to open it with its usual app
- New: search by name in a folder and everything below it
- New: SHA-256 checksum of a file, to compare with a published one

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
