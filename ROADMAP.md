# Comparison and roadmap

How PituZip compares with 7-Zip, NanaZip and WinRAR, what it takes from each, and how far that is.

Last checked on 30 December 2026: 7-Zip 26.06, NanaZip 7.0.1935, WinRAR 7.30. The column of PituZip is for 0.5.0.

## The best of each

| Program | What it does best | What PituZip takes from it |
| --- | --- | --- |
| 7-Zip | Small 7z archives, many formats, exact control | Its library does the packing. Same methods and parameters, `.sha256` files, flat view |
| NanaZip | Safe defaults and a modern look on Windows | Marks all files from downloads, unpacks everything around a program, stays with standard 7z |
| WinRAR | Repair of damaged archives, and time savers | Named presets, a folder for each of several archives. Converts archives, puts the date in names, edits comments, searches inside files |
| PituZip | The same app on macOS, Windows and Linux; three dialog levels; age encryption for every format | |

## Comparison

- **Yes\*** means that NanaZip says it inherits the features of 7-Zip, and nothing was found that says otherwise.
- **?** means that the sources below do not say. It does not mean no.

### Systems and formats

| | PituZip | 7-Zip | NanaZip | WinRAR |
| --- | --- | --- | --- | --- |
| App with a graphical interface | macOS, Windows, Linux | Windows | Windows 10 and 11 | Windows, Android |
| Command line | Windows, Linux, macOS | Windows, Linux, macOS | Windows | Windows, Linux, macOS, FreeBSD |
| Price | Free for noncommercial use, source available | Free, open source | Free, open source | Paid, 40-day trial |
| Creates | 7z, zip, tar, tar.gz, tar.xz, tar.bz2, tar.zst, gz, xz, bz2, zst, wim | 7z, zip, tar, gz, xz, bz2, wim | The same as 7-Zip, and Zstandard, Brotli, LZ4, LZ5, Lizard | rar, zip |
| Opens rar | Yes | Yes | Yes\* | Yes |
| Splits into parts | Yes | Yes | Yes\* | Yes |
| Self-extracting files | 7z, for Windows | Yes | Yes | Yes |
| Opens archives from links | Yes, without downloading all of it if the server can send parts | ? | ? | ? |

### Safety

| | PituZip | 7-Zip | NanaZip | WinRAR |
| --- | --- | --- | --- | --- |
| Password with AES-256 | 7z, zip | 7z, zip | 7z, zip\* | rar, zip |
| Password for other formats | Yes, with age | No | No\* | No |
| Keeps the download mark | Always | Option | All files by default | Option |
| Links in archives | Symbolic links extracted, with checks. Hard links skipped and listed | Extracted, with checks | Extracted, with checks\* | Extracted, with checks |
| Asks before using a lot of memory to extract | Above 4 GB, or half of the memory. Not for Zstandard, or LZMA in zip | For rar above 4 GB | Yes\* | For rar, limit can be set |
| Repairs damaged archives | No, but saves the whole files to a new archive | No, only by hand | No\* | Yes, if the archive has recovery data |
| Deletes leftover temporary files | At every start | Menu item | Menu item\* | Some, at a later start |
| Saved passwords | Option, kept by the system | ? | ? | Yes |

### Everyday use

| | PituZip | 7-Zip | NanaZip | WinRAR |
| --- | --- | --- | --- | --- |
| Few or many controls | Three levels | ? | ? | Wizard for beginners |
| Named presets | Yes | ? | ? | Yes |
| Several archives at once | Yes | Yes | Yes\* | Yes |
| Archives inside archives | Yes | Yes | Yes\* | Yes |
| All files in one list | Yes | Yes | Yes\* | Yes |
| Avoids a folder in a folder of the same name | Option | Option | Smart Extraction | ? |
| Unpacks everything when you open a program inside | Yes, after asking | ? | Optional policy | ? |
| Checksums | 5 kinds | 10 or more kinds | 43 kinds | ? |
| Creates and checks `.sha256` files | Yes | Yes | Yes\* | ? |
| Searches | Names and content | ? | ? | Names and content |
| Right-click menu of the file manager | Windows | Windows | Windows, also the new menu of Windows 11 | Windows |
| Drag files out | Yes | Yes | Yes\* | ? |
| Archive comments | Yes, for zip | ? | ? | Yes |
| Converts archives | Yes | ? | ? | Yes |
| Date in the archive name | Yes | ? | ? | Yes |
| Deletes the originals after packing | Option, after a test, into the trash | Option | Option\* | Option |
| Archive to the trash after extracting | Never, ask or always, only if everything came out | ? | ? | ? |
| Dark mode | Yes | ? | Yes | Yes |
| Languages | 5 | 87 | Several | Many |

## Progress

### Done

Everything here is in 0.2.0, except the rows marked 0.3, 0.4 or 0.5, which came with those versions.

| Feature | Seen in |
| --- | --- |
| Versions for Windows and Linux | |
| Three dialog levels | |
| More formats: tar.gz, tar.xz, tar.bz2, gz, xz, bz2, wim | 7-Zip |
| Method, dictionary, word size, solid blocks, sorting by type, threads, parts, parameters | 7-Zip |
| Password for every format, with age | |
| Archives in parts, and archives inside archives | 7-Zip, WinRAR |
| Search, columns, one list of all files, checksums | 7-Zip |
| Plugins. Since 0.4 only the built-in ones | |
| Download mark on extracted files | all three |
| Leftover temporary files are deleted at start | 7-Zip |
| `.sha256` files | 7-Zip |
| Several archives at once | 7-Zip, WinRAR |
| Named presets | WinRAR |
| Zip files are extracted on several cores. See [Speed](#speed) | |
| Everything is unpacked when you open a program | NanaZip |
| 0.3: Drag and copy files out, paste files in | 7-Zip |
| 0.3: Archive comments, reading only | WinRAR |
| 0.3: Preview of text, pictures and archives | WinRAR |
| 0.3: Analysis of folders and archives, with charts | |
| 0.3: Saved passwords, chosen by the name of the archive, kept by the system | WinRAR |
| 0.3: Progress of the current file and of everything, work in the background with an icon | WinRAR |
| 0.4: Five languages | all three |
| 0.4: Pause | 7-Zip, WinRAR |
| 0.4: Table of presets, properties, and commands that compress at once | WinRAR |
| 0.4: Types of archives that open in the app, right-click menu in File Explorer | all three |
| 0.4: Asks before using a lot of memory to extract | 7-Zip, WinRAR |
| 0.4: App compiled ahead of time, about a quarter of the size | |
| 0.4: New zip files are written on all cores, also from one large file. See [Speed](#speed) | |
| 0.4: Converts archives to another format, compression or password, several at once | WinRAR |
| 0.4: Archive comments for zip can be written and changed | WinRAR |
| 0.4: Date in the archive name, also in presets | WinRAR |
| 0.4: Adds to an existing archive, or only newer files | 7-Zip, WinRAR |
| 0.4: Moves the originals to the trash after a test | 7-Zip, WinRAR |
| 0.4: Self-extracting 7z files for Windows | all three |
| 0.4: Symbolic links are stored and extracted, unless they lead out of the folder | all three |
| 0.4: Command line without a window: list, test, extract, create, add, delete, convert | all three |
| 0.4: 7z, xz and tar.xz at Normal use more cores. See [Smaller blocks](#smaller-blocks-for-7z-and-xz) | |
| 0.5: Archives from links, without downloading all of it first | |
| 0.5: Search for text in the files of an archive | WinRAR |
| 0.5: Saves the whole files of a damaged archive to a new one. See the [benchmark](specs/damage-benchmark.md) | |
| 0.5: Creates tar.zst and zst | NanaZip (Zstandard) |
| 0.5: Shows the folder or archive when done, and moves archives to the trash after extracting | |
| 0.5: Says what is known about the program in a self-extracting file, without starting it | |
| 0.5: An icon for each common type of archive | |
| 0.6 (not released yet): Sidebars that can be resized, and places you can arrange | |
| 0.6 (not released yet): A path that can be typed, also into archives | |
| 0.6 (not released yet): Checksums in a table that compares them with a published one | |
| 0.6 (not released yet): Gentle work that leaves room for other apps, and a compact progress window | |

### Before the release

- [x] Run the tests on Windows, and try the download mark there. The mark was tried with the command line, not in the window.
- [x] Try the app by hand on Windows. This was one computer with Windows 11.
- [ ] Try the app by hand on Linux.
- [x] Start a self-extracting file on Windows, with and without a password.
- [ ] Extract symbolic links on Windows, with and without Developer Mode.
- [x] Move originals to the trash on Windows. This was tried when converting an archive, not when creating one.
- [ ] Move originals to the trash on Linux, where it needs `gio`.

New with 0.5, with more in the [plan](specs/v0.5.0-plan.md#before-the-release):

- [x] Open links from servers on the internet with `https`, also a zip over 4 GB. This was the command line on a Mac.
- [ ] Open such links in the window, and on Windows and Linux.
- [x] Lose the server, and fill the disk, while extracting from a link. This was a Mac with a server on the same computer.
- [ ] Pull the network cable, and sleep, while extracting from a link.
- [ ] Open signed, unsigned and changed self-extracting files on Windows.
- [ ] Move archives to the trash after extracting, by hand on all three systems.

### Later

In the suggested order: the most use for the least work first. None of these is started. Sizes are estimates.

| Feature | Seen in | Size | Notes |
| --- | --- | --- | --- |
| Assembler code in the Linux x64 library | 7-Zip | Small | The build leaves it out, because it needs an extra tool. The gain is not measured |
| Right-click menu in Finder, and the first menu of Windows 11 | NanaZip | Large | Both need a separate signed part |
| More languages | all three | Small | One JSON file for each language, and someone who speaks it |
| More for links: converting, archives in several parts, signing in to servers | | Medium | Parts need one connection for each file |
| Recovery data | WinRAR | Large | WinRAR's kind only works in rar files |

### To decide

- **Free up space**, and **a watched folder** that extracts what arrives in it.

### Not planned

| Feature | Reason |
| --- | --- |
| PZip, a format of our own | Shelved after a [prototype](specs/pzip-format.md): 7z that sorts by type and has a larger dictionary is as small or smaller, and other programs can open it |
| Downloading files that are not archives, lists of downloads, torrents | PituZip is an archive manager. Links only open archives |
| Creating rar | The licence of the RAR code in 7-Zip does not allow it |
| Extra compression and encryption inside 7z | Other programs could not open the files. NanaZip stopped offering these in 7.0 |
| Compressing on the graphics card (GPU) or NPU | LZMA2 decodes one bit after another, which does not fit a GPU. Deflate could, but needs separate code for each brand. An NPU only does the maths of neural networks. More processor cores bring more for less work |
| Benchmark, dozens of checksums | Little use for most people |

## Speed

Measured on 30 December 2026 with the [parallel zip prototype](prototypes/ParallelZip/README.md), on an Apple M5 Pro with 15
cores, on battery. Each time is the median of 3 runs with the files already in memory. The size is a share of the original.

- **Folder:** the .NET SDK, 4906 files, 675 MB
- **Large file:** the same folder as one tar file, 690 MB

The app rows for creating zip files, and the memory, were measured on 31 December 2026 on the same computer, plugged in, with
679 MB in the large file. 7-Zip was measured again then and took the same time within 7 %.

### Create

| | Folder: time | Cores used | Size | Large file: time | Cores used | Size |
| --- | --- | --- | --- | --- | --- | --- |
| zip, 7-Zip level 1 | 0.80 s | 9.0 | 36.3 % | 5.54 s | 1.0 | 34.0 % |
| zip, 7-Zip level 5 | 3.17 s | 10.5 | 34.7 % | 31.07 s | 1.0 | 32.4 % |
| zip, app at Fastest and Fast (zlib level 6) | 0.57 s | 10.6 | 36.4 % | 0.44 s | 13.0 | 34.5 % |
| zip, app at Normal (zlib level 9) | 1.23 s | 12.3 | 35.5 % | 1.14 s | 13.4 | 33.6 % |
| zip, prototype level 6 | 0.52 s | 11.5 | 36.3 % | 0.41 s | 14.1 | 34.1 % |
| zip, prototype level 9 | 1.13 s | 13.3 | 35.5 % | 1.10 s | 14.4 | 33.2 % |
| 7z, level 1 | 1.66 s | 9.1 | 27.3 % | 1.12 s | 13.6 | 27.1 % |
| 7z, level 5 (the app before smaller blocks) | 18.87 s | 5.2 | 19.9 % | 15.21 s | 6.9 | 20.3 % |

### Extract

| | Folder: time | Cores used | Large file: time | Cores used |
| --- | --- | --- | --- | --- |
| zip, one thread, as before | 2.38 s | 1.0 | 1.62 s | 1.0 |
| zip, up to 8 threads (what the app does now) | 0.57 s | 7.0 | 1.60 s | 1.0 |
| 7z, 7-Zip | 1.76 s | 2.3 | 0.87 s | 4.0 |

### Smaller blocks for 7z and xz

Measured on 31 December 2026 with the engine of the app, on the same computer, plugged in, one run each. The folder is another
.NET SDK, with 654 MB. "Before" is the choice of 7-Zip at level 5: blocks of 128 MB. Now they have 32 MB.

| | Create: before | Now | Test: before | Now | Size |
| --- | --- | --- | --- | --- | --- |
| File of 105 MB | 7.7 s | 2.7 s | 0.59 s | 0.20 s | 0.9 % larger |
| File of 679 MB | 15.4 s | 10.4 s | 0.82 s | 0.47 s | 3.9 % larger |
| Folder | 20.2 s | 12.4 s | 1.00 s | 0.62 s | 5.3 % larger |
| Folder as tar.xz | 17.6 s | 11.2 s | 0.83 s | 0.42 s | 2.4 % larger |

For xz, the two files were measured with `7zz` and took the same time and size as for 7z. `xz` and the `tar` of macOS read the
tar.xz file.

### What this means

- **The app writes plain new zip files itself.** At Normal, one large file takes 1.1 s instead of 30 s, and a folder 1.2 s
  instead of 3.4 s. The files are 2.3 to 2.6 % larger. The folder needs 250 MB of memory instead of 480 MB, and the
  large file 185 MB instead of 60 MB. Maximum, Ultra, passwords, parts, a word size, parameters and other methods still use
  the 7-Zip library, and so does every edit.
- **7-Zip uses one core for one large file in a zip.** That is where the prototype gains most: 13 times as fast as 7-Zip
  level 1 at the same size, and 28 times as fast as level 5 with a file that is 2.5 % larger (level 9).
- **7-Zip already uses many cores for a folder.** At the same size, the prototype is only 1.5 times as fast as level 1.
- **Not all of it comes from more cores.** On the large file, 7-Zip level 5 needs about 31 seconds of processor time and the
  prototype at level 6 about 6. The faster compressor, zlib, finds less.
- **The 7-Zip library extracts zip files on one core.** PituZip opens the archive up to 8 times, and each copy takes some of
  the files. A folder takes a quarter of the time, 20,000 tiny files less than half, and one large file as long as before.
  It stays with one core for parts, for names that clash, for questions about existing files, and for methods that may need
  a lot of memory, such as LZMA.
- **Cutting into pieces costs little.** Pieces of 1 MiB make the file 0.2 % larger than pieces of 16 MiB.
- **7z at level 5 left many cores unused.** 7-Zip gives each block of 128 MB two threads, so a file of 100 MB used two cores.
  With blocks of 32 MB, the size of the dictionary, more of them have work. The file of 105 MB then needs about 1.2 GB of
  memory instead of 0.4 GB; the large ones need about as much as before. Up to 32 MB nothing changes. Smaller blocks are no option: with
  16 MB, a file of 30 MB became 28 % larger. Maximum, Ultra, a chosen dictionary and parameters keep the blocks of 7-Zip.

The archives passed `unzip`, `7zz`, Python and macOS `ditto` for the folder. The first three also read one with 70,000 files
and one with 4.8 GB of data. The same programs also read what the app writes, also an archive of 4.6 GB. Windows, Linux, slow
disks and computers with fewer cores are not tested.

## Keeping this up to date

When a feature is finished, move it to Done and change its row in the comparison. When a new version of one of the others
comes out, read its changes and update the date at the top. Fill in a **?** only from an official page.

## Sources

- 7-Zip: [features](https://www.7-zip.org/), [changes](https://www.7-zip.org/history.txt),
  [downloads](https://www.7-zip.org/download.html), [questions](https://www.7-zip.org/faq.html)
- NanaZip: [features](https://github.com/M2Team/NanaZip#features), [releases](https://github.com/M2Team/NanaZip/releases),
  [policies](https://github.com/M2Team/NanaZip/blob/main/Documents/Policies.md)
- WinRAR: [features](https://www.win-rar.com/features.html), [changes](https://www.rarlab.com/rarnew.htm),
  [downloads](https://www.rarlab.com/download.htm), [questions](https://www.win-rar.com/faq0.html),
  [recovery data](https://www.win-rar.com/recovery-record.html)

This comes from what the makers write, not from trying the programs. Older entries, before 2016 for 7-Zip, were only
searched for these features. The WinRAR list only goes back to version 6.
