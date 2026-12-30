# Comparison and roadmap

How PituZip compares with 7-Zip, NanaZip and WinRAR, what it takes from each, and how far that is.

Last checked on 30 December 2026: PituZip 0.2.0 (not released yet), 7-Zip 26.06, NanaZip 7.0.1935, WinRAR 7.30.

## The best of each

| Program | What it does best | What PituZip takes from it |
| --- | --- | --- |
| 7-Zip | Small 7z archives, many formats, exact control | Its library does the packing. Same methods and parameters, `.sha256` files, flat view |
| NanaZip | Safe defaults and a modern look on Windows | Marks all files from downloads, unpacks everything around a program, stays with standard 7z |
| WinRAR | Repair of damaged archives, and time savers | Named presets, a folder for each of several archives. Still to come: comments, converting, dates in names |
| PituZip | The same app on macOS, Windows and Linux; three dialog levels; age encryption for every format | |

## Comparison

- **Yes\*** means that NanaZip says it inherits the features of 7-Zip, and nothing was found that says otherwise.
- **?** means that the sources below do not say. It does not mean no.

### Systems and formats

| | PituZip | 7-Zip | NanaZip | WinRAR |
| --- | --- | --- | --- | --- |
| App with a graphical interface | macOS, Windows, Linux | Windows | Windows 10 and 11 | Windows, Android |
| Command line | No | Windows, Linux, macOS | Windows | Windows, Linux, macOS, FreeBSD |
| Price | Free, open source | Free, open source | Free, open source | Paid, 40-day trial |
| Creates | 7z, zip, tar, tar.gz, tar.xz, tar.bz2, gz, xz, bz2, wim | 7z, zip, tar, gz, xz, bz2, wim | The same as 7-Zip, and Zstandard, Brotli, LZ4, LZ5, Lizard | rar, zip |
| Opens rar | Yes | Yes | Yes\* | Yes |
| Splits into parts | Yes | Yes | Yes\* | Yes |
| Self-extracting files | No | Yes | Yes | Yes |

### Safety

| | PituZip | 7-Zip | NanaZip | WinRAR |
| --- | --- | --- | --- | --- |
| Password with AES-256 | 7z, zip | 7z, zip | 7z, zip\* | rar, zip |
| Password for other formats | Yes, with age | No | No\* | No |
| Keeps the download mark | Always | Option | All files by default | Option |
| Links in archives | Skipped and listed | Extracted, with checks | Extracted, with checks\* | Extracted, with checks |
| Asks before using a lot of memory to extract | No | For rar above 4 GB | Yes\* | For rar, limit can be set |
| Repairs damaged archives | No | No, only by hand | No\* | Yes, if the archive has recovery data |
| Deletes leftover temporary files | At every start | Menu item | Menu item\* | Some, at a later start |
| Saved passwords | Never | ? | ? | Yes |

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
| Searches | Names | ? | ? | Names and content |
| Right-click menu of the file manager | No | Windows | Windows, also the new menu of Windows 11 | Windows |
| Drag files out | No | Yes | Yes\* | ? |
| Archive comments | No | ? | ? | Yes |
| Converts archives | No | ? | ? | Yes |
| Date in the archive name | No | ? | ? | Yes |
| Deletes the originals after packing | No | Option | Option\* | Option |
| Dark mode | Yes | ? | Yes | Yes |
| Languages | English | 87 | Several | Many |

## Progress

### Done

Everything here is in 0.2.0 and not released yet.

| Feature | Seen in |
| --- | --- |
| Versions for Windows and Linux | |
| Three dialog levels | |
| More formats: tar.gz, tar.xz, tar.bz2, gz, xz, bz2, wim | 7-Zip |
| Method, dictionary, word size, solid blocks, threads, parts, parameters | 7-Zip |
| Password for every format, with age | |
| Archives in parts, and archives inside archives | 7-Zip, WinRAR |
| Search, columns, one list of all files, checksums | 7-Zip |
| Plugins | |
| Download mark on extracted files | all three |
| Leftover temporary files are deleted at start | 7-Zip |
| `.sha256` files | 7-Zip |
| Several archives at once | 7-Zip, WinRAR |
| Named presets | WinRAR |
| Everything is unpacked when you open a program | NanaZip |

### Before the release

- [ ] Run the tests on Windows. The download mark there has not been tried yet.
- [ ] Try the app by hand on Windows and Linux.

### Later

In the suggested order: the most use for the least work first. None of these is started. Sizes are estimates.

| Feature | Seen in | Size | Notes |
| --- | --- | --- | --- |
| Ask before using a lot of memory to extract | 7-Zip, WinRAR | Small | The create dialog has an estimate already |
| Date in the archive name | WinRAR | Small | Fits into presets |
| Show archive comments | WinRAR | Small | Reading only at first |
| Drag files out of the window | 7-Zip | Medium | Files have to be unpacked before the drop |
| Convert archives | WinRAR | Medium | Unpack and pack again, for several at once |
| Right-click menu in Finder and Explorer | all three | Large | Separate work for each system |
| Create tar.zst | NanaZip (Zstandard) | Medium | The 7-Zip library only unpacks Zstandard, so this needs another library |
| Translations | all three | Large | All texts have to move out of the code first |
| Recovery data | WinRAR | Large | WinRAR's kind only works in rar files. See PZip below |

### To decide

- **PZip**, a format of our own. The [draft](specs/pzip-format.md) stores repeated content once and leaves recovery data for
  a later version. It needs a prototype first, and other programs could not open the files.
- **Delete the originals after packing.** 7-Zip and WinRAR have it. If PituZip gets it, only after a successful test, and
  into the trash.
- **Search in the content of files**, as in WinRAR.

### Not planned

| Feature | Reason |
| --- | --- |
| Creating rar | The licence of the RAR code in 7-Zip does not allow it |
| Extra compression and encryption inside 7z | Other programs could not open the files. NanaZip stopped offering these in 7.0 |
| Saved passwords | PituZip never stores passwords |
| Self-extracting files, benchmark, dozens of checksums | Little use for most people |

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
