# Contributing

Bug reports and pull requests are welcome. For a larger change, open an issue first. The [roadmap](ROADMAP.md) lists what is
planned, and how PituZip compares with 7-Zip, NanaZip and WinRAR.

By sending a change, you confirm that you made it or may pass it on, and you allow Muhammad Fahmi Rasyid to use, change and
license it under any terms, including paid licences. You keep the copyright to your work. [NOTICE.md](NOTICE.md) explains the
licence of PituZip.

## Code

- `src/PituZip.Engine` wraps the 7-Zip library: list, extract, test, create and edit, with passwords, progress and cancel.
  Everything that differs between the formats it can write is in `FormatProfile.cs`. `ParallelZipWriter.cs` writes plain new zip
  files without the library, because that is faster. `SelfExtractor.cs` puts `native/sfx/7z.sfx` in front of a 7z archive;
  `scripts/fetch-sfx.sh` gets that file, and the tests need it. `ProgramFacts.cs` says what is known about the program in front of
  an archive. It only reads, and a test fails if the engine can start a program. Texts about it never say that a file is safe
- `src/PituZip.Links` reads files from servers with HTTP range requests. `HttpRangeStream` is a normal stream, so the engine reads an
  archive from a link like one from the disk. No other project may connect, and nothing connects before the user opens a link. A
  test checks the first. A link can be private, so never write one to the disk or into a text that is kept
- `src/PituZip.Plugins` has the interfaces for formats, columns, views, panels, checksums and encryption. Its
  [README](src/PituZip.Plugins/README.md) explains how to write a plugin
- `src/PituZip.Modules.Formats`, `src/PituZip.Modules.Views` and `src/PituZip.Modules.Encryption` are the built-in formats,
  views and encryption. They use the same interfaces as plugins, so add new ones there and not in the app.
  The 7-Zip library cannot write Zstandard, so `ZstdFormat` uses [ZstdSharp](https://github.com/oleg-st/ZstdSharp) for that
- `src/PituZip.CommandLine` has the commands that work without a window, in English only. The app runs them before it starts Avalonia.
  Windows gives an app with windows no terminal, so `src/PituZip.Console` runs them there; its package has it as `PituZip.com`
- `src/Rasyidf.Localization.Core` finds the texts in the language of the user, and `src/Rasyidf.Localization.Avalonia` is its XAML
  part. The texts are in `src/PituZip.App/Locales`. Put a new one in every file, and use its key: `Tr.Get("status.found", …)`
  or `{l:Tr common.actions.copy}`. The tests list keys that are missing
- `samples/PituZip.Sample.Plugin` is a small plugin. The app tests load it, but the released app cannot. See
  [its README](src/PituZip.Plugins/README.md)
- `prototypes` has experiments with their benchmarks. The app does not use them. `DamageBenchmark` measures what comes out of damaged
  archives. Run it after a change to extracting or Rescue
- `src/PituZip.App` is the Avalonia app. `Plugins` finds, checks and loads plugins (deprecated). `Views/MainMenu.cs` defines the menu once, for the macOS menu bar and for a menu
  button in the window on other systems. `Views/Ribbon.axaml` has the tabs and commands, `Views/SettingsDialog.axaml` the settings.
  [specs/views.md](specs/views.md) describes every window, page and shared control. Read it before you change one, and keep it up to date
- `tests` has the tests of the engine, the links and the app. The app tests run the real windows without a screen. The tests for
  links use a server on the same computer that can be slow, cut off or send the wrong thing, and never the internet
- `scripts` builds the 7-Zip library and the packages, and `packaging` has what goes into them
- `specs` has plans and studies. `pzip-format.md` is the design of an own format that was shelved. Do not implement it
- `docs` is the website, served by GitHub Pages as it is. If you change what the app does, change `docs/guide.html` and
  [CHANGELOG.md](CHANGELOG.md) too

Before you open a pull request, run:

```sh
dotnet test
dotnet format --verify-no-changes
shellcheck scripts/*.sh packaging/linux/install.sh
```

The test archives in `tests/PituZip.Engine.Tests/Fixtures` were made with `7zz`. The password for the encrypted ones is in
`ArchiveTestBase`. `RarBuilder` writes the small RAR files for the tests. Set `PITUZIP_TEST_SECRETS=1` to also
try the real Keychain or keyring; that test deletes what it saves.

The released app is compiled ahead of time (Native AOT), so code cannot use reflection. The build warns about it, and warnings
are errors. For JSON, add the type to `StoredJson`. For a list that sorts by the name of a property, add its type in `Program.cs`.

## Use the engine from code

```csharp
SevenZipLibrary library = SevenZipLibrary.Load();
using SevenZipArchive archive = library.Open("photos.7z", password);
OperationSummary result = archive.Extract("out", overwrite: OverwriteMode.Rename);
```

Create works for formats with `CanWrite`, edit for 7z, zip and tar. Both write to a temporary file, check it, then move it into place:

```csharp
ArchiveFormat format = library.Formats.Single(f => f.Name == "7z");
library.Create("new.7z", SourceScan.Run(["photos"]).Items, new CreateOptions(format) { Password = password });
archive.Update(new ArchiveEdit { Delete = [archive.Entries[0]] }); // closes the archive; open it again
```

`library.Open` also takes a stream that can seek, with a name. Such an archive can be listed, tested and extracted, but not changed.

`CreateOptions` also sets the strength, method, dictionary and word size, solid blocks, sorting by type, number of threads,
size of the parts, comment, self-extracting files and free-text parameters. With `ArchiveEdit.OnlyNewer`, files that are not newer than
those in the archive stay as they are. `SevenZipArchive.SetComment` changes the comment of a zip archive.

`ExtractOptions` sets which folders to create, what to do with existing files, and how many files of a zip archive to extract
at the same time. Edits use the engine's defaults for added files, because an archive does not record how it was made. Calls
block, so run them off the UI thread.

If the archive is marked as downloaded, `Extract` marks the files too: `com.apple.quarantine` on macOS, `Zone.Identifier` on
Windows. Code that copies the content of an archive in another way has to call `DownloadMark.Copy`.

The app unpacks and decrypts to a `TemporaryFolder`. It holds an open lock file, so the next start can delete what a crash left
behind without touching the folder of another running app.

## Speed and memory

`ParallelZipWriter` writes plain zip files up to Normal on all cores. For 7z and xz, `FormatProfile.BlockMegabytes` picks smaller
blocks at Normal, so that more cores have work. `MemoryEstimate` has to know about such a change, because the dialog shows its
result. Measure before and after with real files, and put the numbers into the [roadmap](ROADMAP.md#speed).

## Encryption

There are two kinds. A format can have its own, listed in its `FormatProfile`; the 7-Zip library does the work. An
`IArchiveEncryption` goes around a finished archive of any format, and adds its extension to the name. The app writes the
plain archive to a hidden folder beside the target, encrypts it, reads it back to compare, and deletes the folder. To open
one, it decrypts to a temporary folder that only the user can read.

The built-in one is [age](https://age-encryption.org) with a password. It uses
[AgeSharp](https://github.com/pscheid92/AgeSharp), a release candidate that has had no security audit. Only
`AgeLibrary.cs` uses it, so it can be replaced. Never write your own cryptography or file format.

## Checks on GitHub

The workflow uses as little time as it can. A pull request gets one Linux job, with the format check and all tests; changes to
only the documentation get none. So run `dotnet format --verify-no-changes` and `dotnet test` on your computer first. For
changes that depend on the system, start the workflow by hand on your branch: `gh workflow run build.yml --ref <branch>`
tests and packages on Windows, Linux and Macs with Intel.

## Release

1. Set the version in `Directory.Build.props`. Put the date in [CHANGELOG.md](CHANGELOG.md), and write its main points into
   `.github/release-notes.md`, which becomes the text of the release. Set `softwareVersion` in `docs/index.html` too.
2. Push a tag such as `v0.2.0`. The workflow builds, tests and packages the app on Macs with Intel, Linux and Windows, then
   makes a draft release with all files.
3. On a Mac with Apple silicon, check out the tag and run `scripts/release-macos.sh`. It tests and packages the app there, and
   adds the disk image and its checksum to the draft. GitHub often has no such Mac free, so the workflow leaves it out.
4. Look at the draft, then publish it with `gh release edit v0.2.0 --draft=false --latest`.

`packaging/macos/icon.swift` draws the app icon:

```sh
swift packaging/macos/icon.swift /tmp/AppIcon.iconset
iconutil -c icns -o packaging/macos/AppIcon.icns /tmp/AppIcon.iconset
```

The app has an ad-hoc signature. Removing the warning on first start needs an Apple Developer ID and notarization, and on
Windows a code signing certificate.
