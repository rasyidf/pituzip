# Views

Every window, page and shared control of the app, for people and coding agents who change them. It describes the code of 0.6.0 and
is written to be read without screenshots. If you change a view, change its section here too.

- Paths are relative to `src/PituZip.App`, except those that start with `src/`, `tests/` or `scripts/`. A view is
  `Views/<Name>.axaml` with `<Name>.axaml.cs`.
- Names in `code` are types, members or the `x:Name` of a control. Texts in "quotes" are the English ones from
  `Locales/Strings.en-US.json`.
- "Command" means a generated `…Command` of `MainWindowViewModel`, unless another type is named.
- `Cmd` is Command on a Mac and Ctrl on other systems.

Contents: [Map](#map) · [Where state lives](#where-state-lives) · [Main window](#main-window) ·
[Parts of the main window](#parts-of-the-main-window) · [Dialogs](#dialogs) · [Progress](#progress) · [Settings](#settings) ·
[Shared controls](#shared-controls) · [Styles](#styles) · [Menu and keys](#menu-and-keys) ·
[Rules for changes](#rules-for-changes) · [Recipes](#recipes)

## Map

```
MainWindow
├─ Ribbon                      tabs Start, Home, View, Archive; on macOS also the title bar
├─ StartPage                   when IsExplorer is false
│  └─ RecentList
├─ explorer                    when IsExplorer is true
│  ├─ address row              up, path (can be typed), search
│  ├─ PlacesPane               left sidebar: places, RecentList
│  ├─ DiskList or ItemsGrid    a folder on disk, or the open archive (with ProgramBar above it for a program)
│  └─ DetailsPane              right sidebar, with the panels of plugins below it
├─ status bar
└─ DropHint                    over everything while files are dragged in

ProgressWindow                 not modal, opened by ProgressPresenter, which also owns the menu bar icon

Modal dialogs, opened by DialogService
├─ CompressDialog              new archive, convert, preset ── RenameDialog, ConfirmDialog, PresetsDialog
├─ ExtractDialog · OverwriteDialog · PasswordDialog
├─ PreviewDialog · PropertiesDialog · AnalysisDialog · ChecksumDialog
├─ LinkDialog · RenameDialog · CommentDialog
├─ ConfirmDialog · MessageDialog
└─ SettingsDialog              pages in the dialog, and PasswordsPage, IntegrationPage, PluginsPage, AboutPage
```

| View | Kind | Data | Tests in `tests/PituZip.App.Tests` |
| --- | --- | --- | --- |
| `MainWindow` | window, 1060 × 640, at least 820 × 440 | `MainWindowViewModel` | `WindowTests`, `ExplorerTests`, `AddressTests` |
| `Ribbon` | control | `MainWindowViewModel` | `ExplorerTests`, `ToggleTests` |
| `StartPage` | control | `MainWindowViewModel` | `StartPageTests`, `ExplorerTests` |
| `RecentList` | control | `MainWindowViewModel` | `PlacesTests` |
| `PlacesPane` | control | `MainWindowViewModel` | `PlacesTests` |
| `DetailsPane` | control | `ItemDetails` | `DetailsAndOptionsTests` |
| `DiskList` | control | `MainWindowViewModel` | `ContextMenuTests`, `StartPageTests` |
| `CompressDialog` | dialog, 460 to 940 wide | code-behind | `CreatorTests`, `PresetTests`, `LevelTests`, `OuterEncryptionTests` |
| `ExtractDialog` | dialog, 460 to 940 wide | code-behind | `WhenDoneTests`, `LevelTests`, `WindowTests` |
| `OverwriteDialog` | dialog, 540 wide | code-behind | `LevelTests` |
| `PasswordDialog` | dialog, 400 wide | code-behind | `WindowTests`, `PasswordBookTests` |
| `PreviewDialog` | dialog, 900 × 660, can be resized | `PreviewSession` | `PreviewTests` |
| `PropertiesDialog` | dialog, 500 wide | `ItemProperties` | `PropertiesTests` |
| `AnalysisDialog` | dialog, 820 wide | `AnalysisView` | `AnalysisTests` |
| `ChecksumDialog` | dialog, 680 wide | `ChecksumTable` | `ChecksumDialogTests` |
| `LinkDialog` | dialog, 520 wide | code-behind | `LinkWindowTests` |
| `RenameDialog` | dialog, 400 wide | code-behind | `WindowTests`, `PresetTests` |
| `CommentDialog` | dialog, 480 wide | code-behind | `CreatorTests` |
| `ConfirmDialog` | dialog, 420 wide | code-behind | `PresetTests` |
| `MessageDialog` | dialog, 520 wide, up to 480 high | code-behind | none of its own |
| `PresetsDialog` | dialog, 700 wide | `PresetTable` | `PresetTests` |
| `ProgressWindow` | window, 500 wide, not modal | `MainWindowViewModel` | `ProgressTests` |
| `SettingsDialog` | dialog, 860 × 600 | `AppSettings` | `ExplorerTests`, `LocalizationTests` |
| `PasswordsPage` | settings page | `AppSettings` | `PasswordBookTests` |
| `IntegrationPage` | settings page | `AppSettings` | `IntegrationTests` |
| `PluginsPage` | settings page | code-behind | `PluginTests` |
| `AboutPage` | settings page | code-behind | `ExplorerTests` |
| `LevelPicker`, `LevelSwitch` | shared controls | `ControlLevel` | `ExplorerTests`, `LevelTests` |
| `PresetTable`, `PlaceTable` | shared controls | `AppSettings`, `PlaceBook` | `PresetTests`, `PlacesTests` |

## Where state lives

There is one view model for the window. Views have no state that matters, except dialogs, which collect choices and return them.

- **`MainWindowViewModel`** has the open archive, the selection, the search, the work in progress and nearly all commands. It is
  split by subject into `ViewModels/MainWindowViewModel.<Subject>.cs`: Address, Analysis, Batch, Convert, Editing, Explorer, Link,
  Nested, Program, Rescue, Search, Start, Status, Transfer and View.
- **`.Start`** is `StartPageViewModel`: the folder on disk (`CurrentPath`, `Items`, `SelectedItems`), `Places` and `Recent`. In
  spite of its name, the explorer uses it more than the start page does.
- **`.Progress`** is `ProgressViewModel`: numbers and states of the work, for the status bar, the progress window and the menu bar
  icon.
- **`.Settings`** is `AppSettings`. Each change is saved at once and raises `PropertyChanged`, which views use to follow along.
- **`.Details`** is `ItemDetails`, made again whenever the selection or folder changes.
- **`.Extensions`** is `ExtensionRegistry`: formats, encryptions, views, columns, checksums and side panels. The built-in ones are
  in `src/PituZip.Modules.Views` and similar projects. Views make their menus and columns from it and name none themselves.

The properties that decide what is visible:

| Property | True when |
| --- | --- |
| `IsExplorer` | the explorer is shown, not the start page |
| `HasArchive` | an archive is open, also while the start page is shown |
| `IsArchiveShown` | `IsExplorer` and `HasArchive`: `ItemsGrid` is shown |
| `IsDiskShown` | `IsExplorer` and not `HasArchive`: `DiskList` is shown |
| `IsIdle`, `IsBusy` | no work runs, or some does. Most commands need `IsIdle` |
| `HasFile` | the shown thing is a file on this computer, not an archive behind a link |
| `CanEdit` | idle, and the open archive can be changed |
| `IsDamaged` | the shown archive has damage that was found |
| `IsProgramShown` | the shown archive is inside a program (self-extracting) |
| `IsEditingAddress` | the path is a text box |
| `IsStatusVisible` | the status bar is shown. It also comes up for long work if the user turned it off and there is no progress window |

## Main window

`Views/MainWindow.axaml`, `MainWindow.axaml.cs` (keys, drag and drop, columns, panels) and `MainWindow.Layout.cs` (sidebars, typed
path).

**Address row**, only in the explorer.

- `UpButton` runs `GoUpCommand`.
- `AddressBar` shows the path as buttons: `AddressList` with `AddressPart` items, each running `GoToCommand`. It scrolls to its
  end.
- A click beside the parts, `EditAddressButton` (pencil) or Cmd+Shift+G runs `EditAddressCommand`. Then `AddressBox` has the path
  as text. Enter runs `GoToAddressCommand`, Escape or a click elsewhere runs `CancelAddressCommand`. `AddressProblem` says why a
  path does not work. A path can name a folder, an archive, or a folder inside an archive. For any other file, its folder is shown
  with the file selected.
- Only with an archive: `SearchBox` filters by name as the user types. With `InFilesButton` ("In files"), Enter runs
  `SearchInFilesCommand` and looks into the files. `CaseButton` ("Aa") is for upper and lower case.

**`Shell`** is the grid with five columns: places, splitter, content, splitter, details. `UpdateSidebars` sets the widths from
`PlacesWidth` (160 to 420, usually 220) and `DetailsWidth` (200 to 480, usually 280), and keeps at least 400 for the list.
Dragging `PlacesSplitter` or `DetailsSplitter` stores the width, also with the arrow keys. A double-click brings back the usual
one.

**Content**, one of these in a card:

- `DiskView` is the [`DiskList`](#disklist).
- `ItemsGrid` is a `DataGrid` of `ArchiveNode`. "Name" is in the XAML. All other columns come from `Extensions.Columns` and are
  added in `AddColumns`: Size, Packed, Modified, Kind, CRC-32, Method, Encrypted, Permissions, Folder. "Folder" also shows for a
  search and for "All Files". A column with `IsNumber` is at the right, with `NumberHeader` and the cell class `number`.
- Both lists mark the whole row: a tint if it is selected, which is gray while the focus is elsewhere, and a line round the row
  that the arrow keys start from. `RowFocus` gives that row the class `current`.
- The context menu of `ItemsGrid` has only what fits the selection: open, preview, open in default app, extract, test, add,
  convert, comment, rename, delete, copy, paste, analyze, show in the file manager, copy path, properties and close.
- `ProgramBar` is above the list if the archive is inside a program. It shows `ProgramNameText`, data between program and archive
  with `InstructionsButton`, `ProgramPublisherText` and `ProgramArchiveText`. Its buttons are `TestProgramButton` and
  `ExtractProgramButton` ("Extract without starting it…").

**Status bar**, from left to right: `StatusText`; `ProgressButton` with a small bar and `Progress.FactsText`, which opens the
progress window; `TryAgainButton` after a lost connection; `PauseButton`; `CancelButton`; `StatusRescueButton` ("Save whole
files") for a damaged archive; `StatusFacts` with facts about the folder or archive while nothing runs.

**Drag and drop.** While files are over the window, `DropHint` covers the content with one backdrop and shows two halves.
`DropOpen` on the left says "Open as archive", or "Extract all" for several. `DropAdd` on the right adds them to the open archive,
or makes a new one. The one below the pointer has the class `target`. What cannot be opened, such as a folder, leaves `DropOpen`
out, and `DropAdd` takes the whole area. Dragging out is in `Views/DragOut.cs`, for both lists.

**Focus.** When the list changes between disk and archive, the focus moves to the new one, unless the user is in `SearchBox`.

## Parts of the main window

### Ribbon

`TabRow` has the menu button (not on macOS), the tabs, the title (macOS only), `ThemeButton` and `SettingsButton`. `CommandRow`
has the commands of the chosen tab, always with the same height, and is hidden on the start page.

- **Start** (`StartTab`), a house without a label, shows the start page. The other tabs show the explorer.
- **Home** (`HomeCommands`): Open…, open from link, New (from files or folders), Extract, Test, Compress on disk or Add in an
  archive, Preview, Analyze, Copy, Paste.
- **Archive** (`ArchiveCommands`): Extract, Test, Add, Rename…, Delete…, Convert…, Save whole files (only if damaged), Analyze,
  Checksum, Copy path, show in the file manager, Close archive. This tab opens by itself when an archive does.
- **View** (`ViewCommands`): the views of `Extensions.Views` as `ViewSwitch`, `ColumnsButton`, and switches for places, details,
  status bar and hidden files.

If the labels do not fit, `FitLabels` gives one button after another the class `iconOnly`, in the order of `ShrinkOrder`: first
those whose icon says the most. Such buttons need `AutomationProperties.Name` and a tooltip. Menus are made once and must not be
replaced, as macOS keeps the first items it was given.

### StartPage

Logo and name; `OpenCard` if an archive is still open ("Show archive", "Close"); three tiles `OpenAction`, `LinkAction` and
`NewAction`; a hint about dropping files; and the `RecentList`.

### RecentList

Used twice: on the start page, and in the sidebar with `CanCollapse="True"`, where the heading opens and closes it (`RecentOpen`).
It shows up to 8 `RecentArchive` items with name and folder. The whole line (`OpenRow`) opens one (`OpenRecentCommand`),
the cross on top of it (`RemoveRow`) removes it and is a stop of its own for the Tab key, and "Clear" empties the list. The context menu has Open, show in the file manager, and Remove from this list. The setting
`RememberRecent` turns the list off.

### PlacesPane

- The heading opens and closes the places (`PlacesOpen`). `MoreButton` has "Add this folder", "Add folder…" and "Manage places…",
  which opens the settings at Explorer.
- `PlaceList` shows `Start.Places`. Choosing one goes there and closes an open archive, so a right click must not select.
- The context menu has show in the file manager, Move up, Move down, Hide (Remove for a folder that the user added) and Manage
  places….
- `Splitter` sets the height of the places (`PlacesHeight`; null is as high as needed). A double-click resets it.
- Which places there are depends on the system: `Services/SystemPlaces.cs` finds them, and `Services/PlaceBook.cs` applies the
  choices of the user (`HiddenPlaces`, `AddedPlaces`, `PlaceOrder`).

### DetailsPane

Shows `Details` of the selection, or of the folder or archive if nothing is selected.

- The top stays in place: icon, `NameText`, kind, and `RatioBar` for how small the data was packed.
- `GroupList` shows `PropertyGroup` items with `DetailRow` lines. A normal line is label and value. A wide one (`IsWide`), such as
  a path, has the value below the label and a copy button. Groups and lines without a value are left out by
  `ItemDetails.CreateGroups`.
- `CommentPanel` shows the comment of the archive, and `PropertiesButton` opens [`PropertiesDialog`](#propertiesdialog).

To add a fact, add it to `Models/ItemDetails.cs`. The view does not change.

### DiskList

`DiskGrid` shows `DiskItem` lines with Name, Size and Modified. Double-click or Enter opens: a folder or archive in the explorer,
a checksum file as a check, any other file as `OpenFilesWith` says. Its context menu follows the selection:

| Selection | Items |
| --- | --- |
| One folder or archive | Open |
| One checksum file | the check of its files, in place of Open |
| One file of any kind | Preview, Checksums… |
| One file that is no archive | Open in default app; Open as archive, except for a checksum file |
| Only archives | Extract…, Extract here, extract to a folder of its own, Test, Convert… |
| Anything | Compress…, compress at once to a suggested name, Compress with preset, Copy |
| Only files | Create SHA-256 file |
| Nothing | Compress this folder…, Paste, Show hidden files |
| Always | Analyze…, show in the file manager, Copy path, Properties… |

## Dialogs

All dialogs are `Window`s with `Classes="dialog"`: fixed width, as high as their content, not in the taskbar, content above and a
`Border.footer` with the buttons below. The main button has the class `accent` and is last. If it loses
something for good, it has the class `danger` (`isDestructive` of `ConfirmAsync`), and Enter is
Cancel. Escape is Cancel or Close.

View models never make a dialog. They call `IDialogService`, which `Services/DialogService.cs` implements; tests use a fake from
`AppTestBase.cs`. `DialogService.Owner` is the topmost open dialog, so a question appears above it. Null means that the user
cancelled.

| Method of `IDialogService` | Shows | Returns |
| --- | --- | --- |
| `AskCompressAsync`, `AskConvertAsync` | `CompressDialog` | `CompressRequest?` |
| `AskExtractAsync` | `ExtractDialog` | `ExtractRequest?` |
| `AskOverwriteAsync` | `OverwriteDialog` | `OverwriteAnswer?` |
| `AskPasswordAsync` | `PasswordDialog` | `PasswordAnswer?` |
| `AskLinkAsync`, `AskNameAsync`, `AskCommentAsync` | `LinkDialog`, `RenameDialog`, `CommentDialog` | `string?` |
| `ConfirmAsync` | `ConfirmDialog` | `bool` |
| `ShowMessageAsync` | `MessageDialog` | nothing |
| `ShowDamageAsync` | `MessageDialog` with the button "Save whole files" | `bool`, true for that button |
| `ShowPreviewAsync` | `PreviewDialog` | `PreviewAnswer?` |
| `ShowPropertiesAsync`, `ShowAnalysisAsync`, `ShowChecksumsAsync` | `PropertiesDialog`, `AnalysisDialog`, `ChecksumDialog` | nothing |
| `ShowSettingsAsync` | `SettingsDialog` at a `SettingsPage` | nothing |
| `PickArchiveAsync`, `PickFilesAsync`, `PickFoldersAsync` | the picker of the system | paths |

### CompressDialog

Asks for everything about a new archive. It has three uses: a new archive (constructor), converting archives (`ForConversion`,
"Convert"), and the choices of a preset (`ForPreset`, which has `PresetNameBox` in place of path and password, and returns a
`CompressPreset`).

`LevelBox` at the top sets how much is shown, with the names of the settings. The level is stored in `Level` and shared with `ExtractDialog`.

| Level | Width | Shows |
| --- | --- | --- |
| Simple | 460 | one page: path, format, compression, password, when done |
| Advanced | 560 | `Tabs`, and also method, dictionary, threads, split, if the archive exists, date in the name, options, comment |
| Professional | 940, four columns | also word size, solid block size, choice of encryption, 7-Zip parameters |

- **General** (`GeneralPage`): `FormatBox`, `StrengthBox`, `MethodBox`, `DictionaryBox`, `WordBox`, `BlockBox`, `ThreadsBox`,
  `VolumeBox`.
- **Protection** (`ProtectionPage`): `PasswordBox`, `RepeatBox`, `EncryptionBox`, `RevealBox`, `EncryptNamesBox`.
- **Options** (`OptionsPage`): `SolidBox`, `SortBox`, `SkipSystemFilesBox`, `TestBox`, `SelfExtractingBox`, `ParametersBox`.
- **Comment** (`CommentPage`): `CommentBox`, for zip only.
- **Always**: `PathBox` with "Browse…" above the tabs; `ShowBox` and `TrashBox` below. Then, outside the part that scrolls,
  `MemoryText`, `NameNote` (the name if it differs from the typed one) and `Problem`.

The format decides too: a field is hidden if `FormatOptions` or the methods of the format do not have it. Only what is visible
counts. A hidden field has its default value in the result. `PresetButton` applies, saves and manages presets.

### ExtractDialog

- **Always**: `DestinationBox` with "Browse…", `OverwriteBox` (keep, replace, keep both by renaming the new or the old one, ask),
  `OpenFolderBox` ("Show the folder when done") and `TrashBox`.
- **Advanced** adds `PathsBox` (all folders, only below the open one, none), `PasswordBox` if a password is needed, and
  `DuplicateRootBox`.
- **Professional** adds `IncludeBox` and `ExcludeBox`, with patterns such as `*.jpg; *.png`.

### OverwriteDialog

"File already exists", asked while extracting with "Ask for each file". `NameText` is the file. A table
compares size and time of the one "On disk" and the one "In archive", and `FolderText` below it has the whole path, which can be
selected. The buttons are Stop, Keep both, Keep existing and Replace. None is the default for Enter. `ForAllBox` above them uses
the answer for all other files.

### PasswordDialog

`PasswordBox` and "Show password"; `WrongPassword` after a wrong one. If the app can save passwords, `RememberPanel` offers to
save it for archives whose name fits `PatternBox`, such as `backup-*.7z`. It is saved only if it works.

### PreviewDialog

Shows one file without another app. One of these is visible: `LineList` (text), `PictureArea` (picture with `ZoomPanel`),
`FileGrid` (an archive inside the archive) or `MessageText`. `LoadingBar` shows while it reads.

`PreviousButton` and `NextButton` go through the files of the session. `CopyButton` copies the selected lines or all. `OpenButton`
opens the file in another app, and its arrow lists the apps. Keys: left and right for other files, `+`, `-`, `0` (fit) and `1`
(actual size) for pictures, Cmd+C for text.

### PropertiesDialog

Icon, name and kind; then a card for each group of `ItemProperties`, and the comment. "Copy all" copies everything as text. It has
more than `DetailsPane` but uses the same `PropertyGroup` and `DetailRow`.

### AnalysisDialog

What takes the space, and how well it compresses. Two cards with a `PieChart` and legend (`RateChart`, `TypeChart`), then
`TypeTable` by type of file and `LargestTable`. For files on disk the rate is an estimate, and `NoteText` and the title of the
chart say so. The data is `SizeAnalysis`, prepared for display by `AnalysisView` in `AnalysisDialog.axaml.cs`.

### ChecksumDialog

A table with one `ChecksumRow` for each algorithm: name, value in a fixed-width font, and a copy button. `CompareBox` takes a
published checksum; the line that is the same gets the class `match` and a tick, and `ResultText` says so in words.
`CopyAllButton` shows if there are several lines. Checking a whole checksum file shows a `MessageDialog` instead.

### LinkDialog

`LinkBox` for a link to an archive. `OkButton` is off until it is a link that starts with `https://` or `http://`. `Unprotected`
warns about `http://`.

### RenameDialog

One name, in `NameBox`. `Problem` shows for a name that is empty, has a slash or is only dots. `CompressDialog` also uses it for
the name of a preset, with another title and button.

### CommentDialog

`CommentBox` with several lines. An empty one removes the comment. Enter makes a new line, so there is no default button.

### ConfirmDialog

A question, Cancel, and one button that names the action, such as "Delete". Never label it "OK" or "Yes".

### MessageDialog

A message with "OK". With details, such as a list of problems, it has `DetailList` and "Copy all". An optional `ActionButton`
offers a next step.

### PresetsDialog

`PresetTable` in a window of its own, opened from `PresetButton` in `CompressDialog`.

## Progress

`ViewModels/ProgressViewModel.cs` has the numbers, `Views/ProgressPresenter.cs` opens and closes what shows them.

- After one second, work is long (`IsLong`), and the window opens if `ShowProgressWindow` is on. Until then, only the status bar
  changes.
- **`ProgressWindow`** is not modal. From the top: `Heading` with `StateBadge` beside it and `CompactButton` ("Less",
  "More"); `Loss` with the reason and "Try again"; `TotalText`, `SizeText` and `TotalBar`; `FileRow` with the current file; `Numbers` with elapsed, remaining and speed; `SpeedRow` with "Full speed" and "Gentle"; `KeepBox`.
- Its footer has Run in background, Pause or Continue, and Cancel.

| State | What changes |
| --- | --- |
| Compact (`CompactProgress`) | `FileRow`, `Numbers` and the options are hidden |
| Unknown total (`IsTotalUnknown`) | the bar moves without a percentage |
| Not counted in bytes (`CountsBytes` is false) | no file bar and no speed |
| Paused (`IsPaused`) | `StateBadge` says so, also in the compact form; "Continue" is the main button; speed and remaining time are "–" |
| Connection lost (`IsLost`) | `StateBadge` says so, and `Loss` has the reason and "Try again", also in the compact form; no "Pause" |
| Done (`IsDone`), only with `KeepProgressWindow` | "Done" and the result in `DoneText`, and "Close" in place of the other buttons |
| In background (`IsInBackground`) | the app hides. On Linux, and on Windows without the icon, it is minimized |

"Gentle" (`IsGentle`) makes the work take short rests. It applies to the current work only.

The icon in the menu bar or notification area follows `MenuBarIcon`. While long work runs, it is a ring that fills
(`Views/ProgressIcon.cs`), with a menu to show or hide the app, pause and cancel. Otherwise its menu has show, open, new and quit.

## Settings

`SettingsDialog` has `PageList` on the left and one page on the right. Changes are saved at once, so there is only "Close". The
order of the pages is that of the enum `SettingsPage` in `Services/IDialogService.cs`; keep both the same.

| Page | `SettingsPage` | Properties of `AppSettings` |
| --- | --- | --- |
| General | `General` | `Startup`, `Level`, `ShowProgressWindow`, `KeepProgressWindow`, `RememberRecent` |
| Appearance | `Appearance` | `Theme`, `Language` (after a restart) |
| Explorer | `Explorer` | `OpenFilesWith`, `ShowPlaces`, `ShowDetails`, `ShowStatusBar`, places (`PlaceTable`), `ShowHidden`, `View`, `Columns` |
| New archives | `Create` | `Format`, `Strength`, `SkipSystemFiles`, `TestAfterCreate`, `ShowAfterCreate`, `TrashOriginals`, `Presets` (`PresetTable`) |
| Extracting | `Extract` | `ExtractTo`, `Overwrite`, `ExtractPaths`, `AvoidDuplicateRoot`, `OpenAfterExtract`, `TrashArchives` |
| Passwords | `Passwords` | `SavePasswords`; the passwords themselves are in the secret store of the system (`Services/Secrets`), never in the settings |
| Integration | `Integration` | `MenuBarIcon`, `PreviousApps` |
| Plugins | `Plugins` | none |
| About | `About` | none |

- **`PasswordsPage`**: `SaveSwitch`; `AddPanel` with a name pattern and a password; `PasswordList`; `EmptyPanel` if there are none, with what
  to do; `NotUsedText` if there are some but saving is off; `ErrorPanel` if the secret
  store cannot be read.
- **`IntegrationPage`**: the menu bar icon; `MenuPanel` for the right-click menu, where the system has one to set; `TypesPanel`
  with the file types that PituZip opens. `ObstacleText` says why it is not possible, such as for an app that is not installed.
- **`PluginsPage`**: what the built-in modules add. Plugins are deprecated: the released app cannot load them, and
  `UnsupportedNotice` says so.
- **`AboutPage`**: version, links to the guide and the source, the settings folder, and `ResetButton`.

Settings that only the window itself changes: `PlacesOpen`, `RecentOpen`, `PlacesWidth`, `DetailsWidth`, `PlacesHeight`,
`CompactProgress`, `UsedExplorer` and `LastExtractFolder`.

## Shared controls

| Control | For |
| --- | --- |
| `FieldGrid` | fields of a dialog in equal columns. Hidden fields take no space, and the next one moves up. Set `Columns` |
| `LevelSwitch` | a `LevelPicker` at the top of a dialog. `Resize` and `Columns` give the width and columns of a level |
| `LevelPicker` | the three levels side by side |
| `SettingRow` | a line of the settings: `Header`, `Description` and a control |
| `ItemIcon` | icon of a file or folder by `Kind`; an archive shows its format by `FileName`. `Size` is 36 at the top of a dialog |
| `PieChart` | a ring of `PieSlice` items, with a tooltip for each part |
| `PresetTable` | presets with New…, Edit…, Duplicate and Remove |
| `PlaceTable` | places with a tick to show them, up, down and remove |
| `ListMenu` | makes a right click select the row below it before the menu opens. Attach it to each list |
| `DragOut` | drags the selection of a list to other apps. Items of an archive are unpacked while the button is held |

## Styles

Shared styles are in `Styles/AppStyles.axaml`, colours in `App.axaml`. Use a class from here before writing a new style:

- **Text**: `title`, `section`, `caption`, `error`, `code` (fixed width).
- **Surfaces**: `card`; in it `tableHead` and `tableRow` (with `match`) for a small table; `footer`; `separator`; `drop`
  (with `target`); `state` (with `lost`) for a badge; `problem` for what went wrong together with the way out.
- **Buttons**: `accent` for the main one, `danger` if it loses something for good, `flat` without a frame, `flat icon` and `flat icon small` for icons, `flat heading` for
  a heading that opens and closes, `crumb`, `slim`, `tile`. An icon with a text goes in a `StackPanel` with the class `label`.
- **States** do not look alike: a tab has a line below it, the chosen part of `segments` is a raised chip in a track, a
  `ToggleButton` that is on has a tint, and the keyboard focus is a ring round any of them.
- **Groups**: `segments` for radio buttons that look like one control, `tabs` in the ribbon and, inside `Border.pages`, for the
  pages of a dialog, `commands` in the ribbon, `field` for a label
  above a control, `page` for a page of the settings.
- **Others**: `ListBox.compact`, `ProgressBar.rate`, `total` and `detail`, `number` for texts at the right, `Border.address`, and `GridSplitter` with `gap columns` or `gap rows`.

## Menu and keys

`Views/MainMenu.cs` defines the menu once. It is the menu bar on macOS and a menu behind `MenuButton` on other systems,
with Settings…, About and Exit at its end. While a
dialog is open, a choice from the menu bar brings that dialog to the front instead.

| Keys | Does |
| --- | --- |
| Cmd+O, Cmd+Shift+O | open an archive, open from a link |
| Cmd+N, Cmd+Shift+N | new archive from files, from folders |
| Cmd+E, Cmd+T, Cmd+L | extract, test, analyze |
| Cmd+Shift+A | add files |
| Cmd+Shift+R | show in the file manager |
| Cmd+W | close the archive |
| Cmd+F | search |
| Cmd+1, Cmd+2 | start page, explorer |
| Cmd+Shift+G | type a path |
| Cmd+I, Cmd+Shift+. | details sidebar, hidden files |
| Cmd+B | "All Files", or folders again |
| Cmd+, | settings |
| Escape | stop typing a path; else cancel the work; else empty the search box, if it has the focus |

These work only while a list has the focus, as text boxes need the same keys:

| Keys | Does |
| --- | --- |
| Enter, Alt+Enter | open, properties |
| Space | preview |
| Cmd+C, Cmd+V | copy, paste files |
| Backspace, Cmd+Up | go up |
| F2, Delete, Cmd+Backspace | rename, delete; only in an archive |

They are in `OnPreviewKeyDown` of `MainWindow.axaml.cs` and of `DiskList.axaml.cs`, not in `MainMenu.cs`.

## Rules for changes

1. **Texts** come from `{l:Tr key}` in XAML and `Tr.Get("key")` in code. Add a new key to every file in `Locales`.
   `LocalizationTests` fails otherwise.
2. **No reflection**, as the app is compiled ahead of time. Bindings are compiled, so set `x:DataType` on every view and
   `DataTemplate`. Warnings are errors.
3. **Sorting** a `DataGrid` by `SortMemberPath` needs the type of the line in a `DynamicDependency` in `Program.cs`. Without it,
   sorting works in tests and fails in the released app.
4. **Context menus** are a `MenuFlyout` in `ContextFlyout`, never a `ContextMenu`, which shows an empty window on macOS.
5. **Dialogs** open through `IDialogService`. Views may open a further dialog above themselves, as `CompressDialog` does.
6. **Icon buttons** need `ToolTip.Tip` and `AutomationProperties.Name`.
7. **Disabled buttons** with a reason say it in the tooltip, with `ToolTip.ShowOnDisabled="True"`.
8. **Colours** are `DynamicResource` brushes, so that light and dark both work.
9. **Systems differ**: check macOS, Windows and Linux for menus, the file manager (`MainMenu.FileManagerLabel`), places and the
   menu bar icon.
10. **Settings** read from a file can be wrong. Check a new one where `AppSettings` loads, as the others are.

## Recipes

**Add a command.** Write it with `[RelayCommand(CanExecute = …)]` in the fitting `MainWindowViewModel.<Subject>.cs`. Put it in
`MainMenu.cs`, and in `Ribbon.axaml` or a context menu if it is used often. Test it in the view model with the fake dialogs.

**Add a setting.** Add the property to `AppSettings` with its stored value, loading and saving, then a `SettingRow` on the page it
belongs to. A control that is no switch is connected in `SettingsDialog.axaml.cs`.

**Add a dialog.** Copy the frame of a small one such as `LinkDialog`, add a method to `IDialogService`, `DialogService` and the
fake in `AppTestBase.cs`, and add it to the tables here.

**Add a column, view or checksum.** Add it in `src/PituZip.Modules.Views/ViewsModule.cs`. The lists, the ribbon, the menu and the
settings show it by themselves.

**Check a change.** Run `dotnet test` and `dotnet format --verify-no-changes`. The app tests open the real windows without a
screen. For anything about sorting, menus of the system or native code, also try the app that `scripts/package-macos.sh` builds,
as it is compiled ahead of time.
