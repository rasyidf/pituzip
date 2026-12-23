# Contributing

Bug reports and pull requests are welcome. For a larger change, open an issue first.

## Code

- `src/SevenZip.Engine` wraps the 7-Zip library: list, extract, test, create and edit, with passwords, progress and cancel
- `src/SevenZip.App` is the Avalonia app. `Views/MainMenu.cs` defines the menu once, for the macOS menu bar and for a menu in
  the window on other systems
- `docs` is the website, served by GitHub Pages as it is

Before you open a pull request, run:

```sh
dotnet test
dotnet format --verify-no-changes
shellcheck scripts/*.sh packaging/linux/install.sh
```

The test archives in `tests/SevenZip.Engine.Tests/Fixtures` were made with `7zz`. The password for the encrypted ones is in
`ArchiveTestBase`. `RarBuilder` writes the small RAR files for the tests.

## Use the engine from code

```csharp
SevenZipLibrary library = SevenZipLibrary.Load();
using SevenZipArchive archive = library.Open("photos.7z", password);
OperationSummary result = archive.Extract("out", overwrite: OverwriteMode.Rename);
```

Create and edit work for 7z, zip and tar. Both write to a temporary file, check it, then move it into place:

```csharp
ArchiveFormat format = library.Formats.Single(f => f.Name == "7z");
library.Create("new.7z", SourceScan.Run(["photos"]).Items, new CreateOptions(format) { Password = password });
archive.Update(new ArchiveEdit { Delete = [archive.Entries[0]] }); // closes the archive; open it again
```

`CreateOptions` also sets the strength, method, dictionary size, solid mode and number of threads. Edits use the engine's
defaults for added files, because an archive does not record how it was made. Calls block, so run them off the UI thread.

## Release

1. Set the version in `Directory.Build.props` and update `.github/release-notes.md`.
2. Push a tag such as `v0.2.0`. The workflow builds, tests and packages the app on macOS, Linux and Windows, then publishes
   all files.

`packaging/macos/icon.swift` draws the app icon:

```sh
swift packaging/macos/icon.swift /tmp/AppIcon.iconset
iconutil -c icns -o packaging/macos/AppIcon.icns /tmp/AppIcon.iconset
```

The app has an ad-hoc signature. Removing the warning on first start needs an Apple Developer ID and notarization, and on
Windows a code signing certificate.
