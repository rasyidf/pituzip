# Changelog

What changed in each version of PituZip, newest first. The files are on the
[releases page](https://github.com/rasyidf/pituzip/releases).

## 0.6.0 (2 January 2027)

A clearer window: sidebars you can resize and arrange, a path you can type, and more control over long work.
This is the first release after 0.3.0. It includes 0.4.0 and 0.5.0, which had no files of their own.
It has files for Mac only so far. For Windows and Linux, the newest files are those of 0.3.0.

### New

- Drag the gaps beside the list to change the width of the sidebars. Double-click a gap for the usual width
- Places and Recent in the sidebar open and close with a click on their heading, and the line between them moves
- Manage the places: hide them, change their order and add your own folders, with the … menu, a right-click or the settings.
  Each system has its own: iCloud Drive and volumes on a Mac, OneDrive and drives with their names on Windows, and the folders
  of the desktop and mounted disks on Linux
- The path above the list can be typed. Click beside it, or press ⇧⌘G (Ctrl+Shift+G). It takes folders, files, archives and
  folders inside archives
- The status bar shows the percentage, the speed and the time left. Click the bar to open the progress window
- In the progress window, Gentle takes short rests so that other apps stay fast, Less hides everything but the total, and the
  window can stay open with the result when the work is done

### Changed

- Checksums are in a table, with a button to copy each one. Paste a published checksum below it to see if it is the same
- The details sidebar has groups, a bar for the compression, and buttons to copy paths
- The question before a file is replaced compares the file on disk and the one in the archive in a table, with the whole path
  below it. Lists of problems can be copied
- The dialogs for compressing and extracting have Simple, Advanced and Professional at the top, as in the settings, in place of
  Less and More
- The progress window shows the total first. Paused or Connection lost is beside the title, and Try again is beside the reason
- Buttons that lose something for good, such as Delete, are red, and Enter chooses Cancel there
- Selected rows are marked over their whole width, also for the keyboard. Sizes are at the right
- The commands in the explorer lose their labels one after another in a narrow window, not all at once
- Long paths in the details sidebar are on one line, with a button for all of it
- While you drag files in, the places to drop say what happens: Open as archive, or Add to the open one
- The analysis says what its percentages are of
- Tabs, choices, switched-on buttons and the keyboard focus look different from each other
- The settings have headings, and the list of saved passwords says why it is empty
- The start page has Open archive…, Open from link… and Create archive…
- A house in front of the tabs leads to the start page, and the row below the tabs no longer changes its height
- On Windows and Linux, Settings…, About and Exit are in the menu itself, no longer inside File and Help
- For plugins: `ListColumn.IsNumber` puts a column at the right

### Fixed

- The buttons to remove recent archives no longer touch the scroll bar
- Properties… in the details sidebar was off until the first work was done
- A typed name such as photos.7z no longer becomes photos.7z.7z if you choose the format after it
- The places find Desktop, Documents and Downloads in every language of PituZip
- Some labels in Properties were always in English, and so were the themes and levels in the menu

## 0.5.0 (2 January 2027)

Opens archives from links, looks for text inside archives, and saves what is whole in a damaged one.

### New

- Archives from links: Open from link… shows what is in an archive on a server, and extracts all or some of its files, without
  downloading it first. If the server can send parts, PituZip fetches only what is needed. It goes on by itself after a short
  loss of the connection, and offers Try again after a long one. The link is not saved. Archives from links are read-only, and
  links to archives in several parts or behind a sign-in do not work
- In files, beside the search box, finds text in the files of an archive. It reads UTF-8 and UTF-16, and writes nothing to the disk
- Save whole files writes what is still whole in a damaged archive to a new one, and lists what is lost. The damaged one stays.
  This is not a repair: data that is gone stays gone. In tar.gz, tar.zst and the like, nothing shows which files are damaged,
  so PituZip asks first and warns that some may be wrong
- New tar.zst archives, and zst for one file, both at the level Advanced. They are made on several processor cores
- Show the folder when done works for every way of extracting, also for the commands in the right-click menu. Show the archive
  when done does the same after compressing
- The archive can go to the trash after extracting: Never, Ask each time or Always. This only happens if everything in it was
  extracted without problems. The same choice is there for the originals after compressing, now at every level. Both start with Never
- Self-extracting files open with a bar that says what is known about the program in front: if it is the one from 7-Zip, who
  signed it, and if it has instructions to start something. PituZip does not start it. Only Windows can check a signature.
  Programs with a zip or rar archive behind them open too, not only those with 7z
- An icon with its own colour and label for each common type of archive
- On the command line, `search` lists the files that contain a text, `rescue` saves the whole files of a damaged archive, and
  `inspect` shows what is known about a self-extracting file. `list`, `test`, `extract`, `inspect` and `search` also take links

### Changed

- **PituZip can connect now, but only to addresses you give it.** Until you open a link, nothing connects. It sends no statistics
  and does not look for updates
- On a Mac with Apple silicon, the app is 4 MB larger and the download 2 MB

### Fixed

- If the middle or last part of a 7z archive in parts was missing, its files were missing without a warning. PituZip now says
  that the archive is damaged or not supported

### For developers

- `src/PituZip.Links` reads files from servers. It is the only project that may connect, and a test checks that
- `SevenZipLibrary.Open` also takes a stream. Such an archive cannot be changed
- New tar.zst and zst files are made with [ZstdSharp](https://github.com/oleg-st/ZstdSharp). Opening them stays with the 7-Zip library
- `prototypes/DamageBenchmark` measures what PituZip and 7-Zip save from damaged archives. The
  [results](specs/damage-benchmark.md) are in `specs`

## 0.4.0 (30 December 2026)

In five languages, about a third of the download size, and easier to use from other apps.

### New

- German, Indonesian, Japanese and Simplified Chinese beside English. PituZip starts in the language of the system; the
  Appearance page of the settings can choose another one, which applies at the next start
- Pause and Continue in the progress window and in the menu of the icon. A paused job keeps what is done and frees the processor
- The preview goes to the previous and next file, with buttons or the arrow keys. Pictures can be zoomed, with a bar below them
- Open in default app has an arrow beside it with the other apps that can open the file
- Properties in the right-click menu, for files, folders and archives, with everything that is known about them
- Compress to "name.zip" and Compress with preset in the right-click menu, without the dialog
- A table of all presets in the settings: create, edit, duplicate and remove them
- An Integration page in the settings: which types of archives open in PituZip, when the icon shows in the menu bar or
  notification area, and on Windows commands in the right-click menu of File Explorer
- Convert writes an archive again in another format, with other compression or another password, also for several archives at
  once. The new archive goes beside the old one and is tested. The old one can go to the trash, but only if nothing is missing
- The dialog for new archives can add the date to the name, add to an existing archive (all files, or only new and newer ones),
  and move the originals to the trash after the new archive has passed a test
- Self-extracting 7z files (.exe) for Windows. They are not signed, so Windows may warn about them
- Comments of zip archives can be written, changed and removed
- Symbolic links are kept. New 7z, zip, tar and compressed tar archives store them as links, and extracting creates them again.
  Links that lead out of the folder are still skipped and listed, and so are hard links
- A command line that works without a window: `pituzip list`, `test`, `extract`, `create`, `add`, `delete` and `convert`. It asks
  for passwords or reads them from `PITUZIP_PASSWORD`, and has exit codes for scripts. On Windows, `PituZip.com` beside the app
  runs the commands
- A pattern with a slash, such as `docs/old`, also fits everything in that folder when you choose what to extract
- The [guide](https://pituzip.rasyid.dev/guide.html) has common tasks, updating, the command line and more solutions to problems
- PituZip asks before it unpacks an archive that needs more than 4 GB of memory, or more than half of what the computer has

### Changed

- The app is compiled for each system and no longer brings the .NET runtime. On a Mac with Apple silicon it takes 49 MB
  instead of about 200 MB, and the download is 24 MB. Settings, recent archives and saved passwords of 0.3.0 stay
- **Plugins of others can no longer be installed**, because a compiled app cannot load code that is added later. The plugins
  page says so, and lists what is built in. Installed plugins stay on the disk, but are not loaded
- New zip files are written on all processor cores, also from one large file. At Normal, a file of 680 MB took 1.1 instead of 30
  seconds, and a folder 1.2 instead of 3.4. The files are 2 to 3 % larger than before. Maximum and Ultra, passwords, parts, a word
  size, 7-Zip parameters and other methods work as before
- New 7z, xz and tar.xz archives at Normal use more processor cores. As 7z, a file of 105 MB took 2.7 instead of 7.7 seconds,
  and a folder of 654 MB 12 instead of 20. They also unpack faster. The files are 1 to 5 % larger than before, and up to 32 MB
  nothing changes. Maximum and Ultra work as before
- From Advanced on, the dialog for new archives has tabs: General, Protection, Options and Comment
- In a narrow window, the ribbon leaves out labels only when they do not fit

### Fixed

- Analyze and Properties of a large folder open the progress window, with the number of files found so far. They looked stuck before
- The scroll bar of the recent archives no longer covers the buttons that remove one
- The buttons on the View tab work, and show whether they are on
- The commands of the ribbon no longer run past the edge of a narrow window
- Not split, in the sizes for parts, works in every language
- The details of a folder or archive on the disk say what it is in the chosen language, not always in English

### For developers

- The projects, assemblies and namespaces are called `PituZip.*` instead of `SevenZip.*`, and the program inside the Mac app is
  `PituZip`. Classes that wrap the 7-Zip library, such as `SevenZipLibrary`, keep their names
- Texts are in `src/PituZip.App/Locales`, one JSON file for each language, and have keys such as `common.actions.copy`.
  `src/Rasyidf.Localization.Core` reads them, a copy of the [library](https://loca.rasyid.dev/) with the same name. A test finds
  keys that are missing or not used
- `scripts/package-macos.sh` and `scripts/package-portable.sh` compile ahead of time (Native AOT). Linux needs clang for it
- The plugin interfaces stay, as the built-in modules use them. Loading plugins from a folder is deprecated, and only works in
  builds with the .NET runtime, such as `dotnet run -p:PublishAot=false`
- `scripts/fetch-sfx.sh` gets the program for self-extracting files from the official 7-Zip installer and checks its SHA-256.
  Without it, the app works but does not offer such files
- The app takes `--extract-here`, `--extract-to-folder` and `--compress`, followed by files

## 0.3.0 (30 December 2026)

Shows more before you extract, and works with the clipboard and other apps.

### New

- A progress window with two bars, one for the current file and one for everything, and with the speed and the time that is
  left. It opens for work that takes longer than a second, and can be turned off in the settings
- Run in background: PituZip hides, and an icon in the menu bar (macOS) or notification area (Windows) fills up while it
  works. The icon has a menu to show PituZip again or to cancel. On Linux the window is minimized instead
- Saved passwords, if you turn them on in the settings. Each has a pattern for names of archives, such as `backup-*.7z`, and
  PituZip tries those that fit before it asks. The Keychain (macOS), Windows data protection or the keyring (Linux) keeps them
- A button on the View tab, a menu item and a setting to hide the status bar
- More settings: what a double-click does with a file, the folder to extract to, what happens to files that already exist, and
  whether PituZip keeps a list of recent archives. Two new pages: Appearance has the theme,
  and About the version, the settings folder and a reset
- Preview of text, pictures, the list of files in an archive, and the bytes of everything else. Double-click a file that is
  not an archive, or press Space. Open in default app is in the preview and in the right-click menu
- Analyze, for a folder, an archive or a selection: which types of files take the space, the largest files, and how well they
  compress, with charts and tables that can be sorted
- Drag files out of an archive, copy them, and paste files into archives and folders
- Comments of archives and files in the details. They cannot be changed yet
- Icons in colors for the types of files
- Open as archive in the right-click menu, for archives with an unusual name
- A button for dark mode beside the settings

### Changed

- PituZip is now under the PolyForm Noncommercial License 1.0.0. It is free for noncommercial use, and commercial use
  needs a licence from the author. Versions up to 0.2.0 stay under the GNU LGPL
- The dialogs for new archives and for extracting are sorted into groups. More and Less take the place of the three tabs, and
  the wider levels use two or four columns
- The ribbon has Start first, then Home, and Archive last. PituZip goes to Archive when you open one, and back to Home when
  you close it
- Home has the commands for folders and archives that you need most, and Archive has everything for the open archive. In a
  narrow window some buttons show only their icon
- The explorer has a status bar with facts about the folder or archive, unless you hide it
- A double-click on a file shows the preview. In 0.2.0 it opened the usual app
- The plugins page, the question before you trust a plugin and the documentation say that plugins are made by others, and that
  their authors are responsible for them

### Fixed

- The Windows version includes the 7-Zip library. In 0.2.0 it was missing, so that version could not open or create archives
- On Windows, a temporary copy of an encrypted archive could stay until the next start if PituZip was closed while opening it
- After a wrong password, PituZip does not ask about the same existing file again
- Zip comments with accents or other scripts are read correctly

### For developers

- `global.json` sets the .NET SDK to version 10. A newer one on the Windows machine left the 7-Zip library out of the package
- `OperationProgress` also tells how far the current item is. Output formats of plugins can fill in `CurrentCompleted` and
  `CurrentTotal`; without them, the first bar only shows that something happens
- The workflow runs one Linux job for a pull request, and builds for all systems only for a release or by hand
- The app for Macs with Apple silicon is built with `scripts/release-macos.sh`, and not by the workflow
- `dotnet run` shows the icon of the app in the Dock

## 0.2.0 (30 December 2026)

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

## 0.1.0

The first release, for macOS.

- Opens 7z, zip, rar, tar, gz, xz, zst, iso, dmg, cab and about 40 more formats
- Creates 7z, zip and tar archives, with AES-256 passwords for 7z and zip
- Adds, renames and deletes files inside 7z, zip and tar archives
