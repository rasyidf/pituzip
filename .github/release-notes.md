PituZip now shows more before you extract, remembers passwords if you want, and works with the clipboard and other apps.

- New: preview of text, pictures and the list of files in an archive. Double-click a file or press Space
- New: Analyze shows which types of files take the space in a folder or archive, and how well they compress
- New: a progress window with one bar for the current file and one for everything, with speed and time left
- New: Run in background hides PituZip and shows the progress in the menu bar (macOS) or notification area (Windows). On Linux the window is minimized
- New: saved passwords, if you turn them on. PituZip tries those that fit the name of an archive, such as `backup-*.7z`, before it asks. Your system's password store keeps them
- New: drag files out of an archive, copy them, and paste files into archives and folders
- New: shows the comments of archives and files
- New: icons in colors for the types of files
- New: a button for dark mode, and one to hide the status bar
- New: more settings, such as what a double-click does and where to extract to, with pages for the appearance and about PituZip
- Changed: PituZip is now free for noncommercial use only, under the PolyForm Noncommercial License. Commercial use needs a licence from the author. Versions up to 0.2.0 stay under the GNU LGPL
- Changed: a double-click on a file shows the preview. In 0.2.0 it opened the usual app. The settings can change it back
- Changed: the dialogs for new archives and for extracting are sorted into groups. More and Less take the place of the three tabs
- Changed: Start is the first tab of the ribbon. PituZip goes to the Archive tab when you open an archive
- Changed: PituZip says clearly that plugins are made by others, and that their authors are responsible for them
- Fixed: zip comments with accents or other scripts are read correctly
- Fixed: the Windows version can open and create archives. In 0.2.0 the 7-Zip library was missing
- Fixed: on Windows, a temporary copy of an encrypted archive could stay until the next start if PituZip was closed while opening it
- Fixed: after a wrong password, PituZip does not ask about the same existing file again

The Windows and Linux versions have been tested less than the Mac version. Keep a copy of archives you can't replace before you edit them.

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
