# FlowZip: what it does and how

Notes on [FlowZip](https://github.com/Laksii-fr/FlowZip), as input for the [plan for PituZip 0.5.0](v0.5.0-plan.md).

Read on 2 January 2027: version 0.14.0, commit `7287c3d` of 1 January 2027. This comes from its README, changelog, attribution,
extension and command line documents, the window's markup, the descriptions of all modules, and the source of the parts that
matter for PituZip: extraction while downloading, resume, the download list, queues, settings, browser hand-off, testing and
rescue. The large crates for videos and torrents were only read by their module descriptions. FlowZip was not built or run, and
its speed claims were not checked.

## Licence: ideas yes, code and artwork no

- FlowZip is under **GPL-3.0-or-later**. PituZip is under PolyForm Noncommercial 1.0.0. The GPL allows no extra restrictions, and
  "noncommercial only" is one, so a program with parts of both cannot be distributed.
- Its engine is a changed copy of [Mister Download Manager](https://github.com/anefzaoui/misterdownloadmanager) by Ahmed Nefzaoui.
  So FlowZip's author alone could not give PituZip another licence for that code.
- This covers Rust, JavaScript, CSS, SVG icons, file icons, pictures and texts. A translation of the Rust code to C# counts as a
  copy too.
- What a program does, and common layouts such as a list with a sidebar, can be built again from scratch. Write such code from the
  public standards (ZIP APPNOTE, RFC 9110) and from the plan, **not with FlowZip's source open**.
- Its icons are [Lucide](https://lucide.dev) (ISC) and its font is Inter (OFL). Both could be taken from their makers, but PituZip
  has the Fluent symbols already.
- The name, the logo (a jacket with a zipper) and its amber colour are FlowZip's identity. Do not use them.

This is a careful reading, not legal advice.

## What it is

A download manager that also handles archives. PituZip is an archive manager, so the two meet in the middle.

| | FlowZip 0.14 | PituZip 0.4 |
| --- | --- | --- |
| Main object | A download | An archive |
| Built with | Rust, Tauri 2, HTML and plain JavaScript | C#, .NET 10 compiled ahead of time, Avalonia |
| Archive code | Own ZIP reader, `hatchzip`, `sevenz-rust2`, `rar-reader` | The original 7-Zip library |
| Opens | ZIP, RAR, 7z, tar, gz, xz, bz2, zst | About 50 formats |
| Creates | ZIP, 7z | 7z, zip, tar, tar.gz, tar.xz, tar.bz2, gz, xz, bz2, wim |
| Languages | English | English, German, Indonesian, Japanese, Simplified Chinese |
| Network | The core of the app | None |

## Features

From the README and the changelog. The last column is what the plan does with each.

| Area | What FlowZip does | For PituZip |
| --- | --- | --- |
| **Extract while downloading** | A ZIP is unpacked as it arrives and never saved. Finished files can be used at once | 0.5.0 |
| **Look inside first** | Lists a ZIP on its server and downloads only the chosen files | 0.5.0 |
| **Downloads** | Several connections, pause, resume after a restart, retries, speed limit | Not planned |
| **Download window** | A small window for each download: progress, details, then drag the file out | Not planned |
| **RAR and 7z from links** | Downloaded first, then extracted, then deleted | 0.5.0, without saving them where possible |
| **Remove after extracting** | The user's own archive goes once every file is out, with all parts | 0.5.0, into the trash |
| **File icons** | One colour and label for each archive type | 0.5.0, own drawings |
| Queues | Named, one by one or all at once, with hours and days | Not planned |
| When done | Open, show, quit, sleep, restart or shut down, with a minute to say no | Not planned |
| **Rescue** | Gets the whole files out of a damaged ZIP | 0.5.0 |
| Free up space | Finds old installers, extracted archives and duplicate files | Later |
| Watched folder | Extracts new archives in a folder by itself | Later |
| Browser extension | Chrome, Edge, Firefox, Safari and others hand over downloads, with cookies | Not planned |
| Torrents | Magnet links, priorities, trackers, peers, encryption, blocklist, seeding | Not planned |
| Videos from web pages | Fetches yt-dlp, ffmpeg and Node.js, up to 300 MB | Not planned |
| Player | mpv in a window of its own; plays while downloading | Not planned |
| Install apps | 60 programs through winget, Homebrew and Flatpak | Not planned |
| Feeds, phone page, FTP, copied links, self-update | | Not planned |

Good to know:

- "All at once" in a queue means at most 20.
- Testing works for ZIP, 7z and RAR without a password, and for ZIP and 7z with one.
- On a server that cannot send parts of a file, a ZIP is still unpacked from front to back, but a pause starts it over.
- The history goes from 18 December 2026 to 1 January 2027, so all of this is about two weeks old and has had little time to
  prove itself. The engine from MDM is older.

## How the code is divided

About 166,000 lines of Rust, JavaScript, HTML and CSS with tests, in eight crates and a browser extension.

| Part | Lines | Tests | What it is |
| --- | --- | --- | --- |
| `crates/engine` | 52,000 | 688 | From MDM. HTTP and FTP downloads, resume, DNS, proxy, TLS, names, special sites, ZIPs on a server |
| `crates/tools` | 50,000 | 383 | From MDM. yt-dlp, ffmpeg, Node.js, video streams, signatures |
| `crates/flowzip-app` | 19,000 | 76 | The app: windows in `ui/`, list, queues, settings, player, updates |
| `crates/torrent` | 15,000 | 133 | From MDM, on a changed `librqbit` |
| `crates/labserver` | 12,000 | 63 | A test server that can misbehave on purpose |
| `crates/ipc` | 7,000 | 93 | Shared types and browser detection |
| `crates/extract` | 6,000 | 62 | Safe writing of archive content |
| `crates/flowzip` | 3,000 | 21 | Extraction while downloading, making and testing archives, command line |
| `extension` | 1,000 | | The browser extension |

Lines include tests and are rounded. Tests are the functions marked as tests.

## How the important parts work

### A ZIP on a server

1. Ask for the end of the file with a range request. The list of a ZIP's files is there.
2. Read the list, and the ZIP64 records if there are any. Everything in it is checked: limits for its size and the number of
   entries, entries inside the file, and no two that overlap, which is a trick of ZIP bombs.
3. Names that are absolute, contain `..`, a drive letter or control characters are not offered.
4. Fetch only the bytes of the chosen files, in pieces over several connections. Small neighbours are fetched together.
5. Unpack, count and check each file against its CRC-32. A file gets its name only when it is whole.
6. Only stored and Deflate data can be unpacked this way. Encrypted files and other methods are refused.

Memory is bounded: a slow disk slows the download, instead of filling the memory.

### Going on after a stop

- **ZIP:** nothing is saved beside the files. A file that exists with the right size and CRC-32 is done.
- **Other files:** a part file, and a small JSON file with the finished ranges. The data is flushed before the JSON file is written,
  so it never claims too much.
- Each later request carries the ETag or date of the first answer. If the file changed on the server, the pieces are not mixed.
- Cookies, sign-ins and passwords are never written down.

### The list

- One manager owns all downloads. A timer starts what waits, collects what ended, and saves every 5 seconds or after a change.
- States: queued, active, paused, done, failed. Passing errors are tried again by themselves; 3 times by default.
- Defaults: 3 downloads at once, 8 connections each, no speed limit.
- If the saved list is damaged, it is renamed and kept, and a new one begins.

### Safety worth matching

- Downloaded files get the system's mark for files from the internet.
- Existing files are never replaced; the new one gets a number.
- Links inside archives are not created.
- The browser hand-off uses native messaging and files in a private folder. No port is open.
- The test server sends broken, slow, changed and cut answers, so these cases have tests.

## The design

### The picture "FlowZip new design"

The user found the picture on Pinterest, shared under a Creative Commons licence. Which one, and by whom, is not confirmed, so
only ideas for the layout are used and none of its artwork.

The picture shows a compact look: a sidebar beside a table, each in light and dark. It is not in the repository. It fits the
look that the changelog describes for 0.12. Version 0.14 replaced that with larger rows, round buttons and progress rings, so
the picture is no longer how FlowZip looks.

| Part of the picture | What it shows |
| --- | --- |
| Main window | Sidebar with All, In progress, Finished, Failed and queues. A field for links on top. One line for each download: icon, name, progress with time and speed, size, one button |
| Pointing at a row | The line gets its actions: queue, open folder, pause, remove |
| Right-click menu | Pause, Open folder, Move to queue, When done, Remove |
| Choosing files | A list with ticks and sizes, the total on top, the folder below, then Download later and Download |
| Download window | Large percentage, time left, bar, size and speed. Details are folded. Hide and Pause below |
| Extracting | The same, with the number of files that are ready and a link to the folder |
| Finished | The file as something to drag, Show in folder, Open |
| Connection lost | What is kept, and Try again |
| File icons | A sheet with a folded corner, a colour and a label for each type |

The compact look suits PituZip better than that of 0.14: PituZip's lists have rows of 28 pixels too.

### Ideas worth taking

- **One line says it all.** State, time and speed share one place, and an error takes that place instead of opening a dialog.
- **Errors say what is safe:** "Your 4.6 GB is kept. Trying again continues from here."
- **The main action is the only coloured button.**
- **The same window from start to finish**, so nothing jumps to another place.
- **Drag the result out** of the window where it was made.
- **Actions appear on the row**, and all of them are in the right-click menu too. They must also work with the keyboard.

### What not to take

- Actions that only appear under the pointer. Touch and keyboard users cannot find them.
- Opening a window for each download by default, when PituZip has one progress window.
- Its colours. PituZip follows the theme and accent colour of the system.
