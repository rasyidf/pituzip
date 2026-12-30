# Rasyidf.Localization

The core of [Rasyidf.Localization](https://github.com/rasyidf/Rasyidf.Localization), moved from WPF to current .NET, with a
part for Avalonia beside it. MIT, like the original.

- Texts have keys: `Tr.Get("status.done.copied", items)` in C#, `{l:Tr common.actions.copy}` in XAML.
- `Tr.Count("common.count.files", n)` takes `files_one` or `files_other`. A language without a singular only has `_other`.
- An app embeds one JSON file for each language, such as `Strings.de-DE.json`, with nested objects for the parts of the keys.
  Toucan can edit these files. A text that is missing in a language shows in English.
- It needs no reflection, so it works in apps that are compiled ahead of time.

Not taken over from the WPF version: XML files, files with several languages, and changing the language of a window that is
already open.
