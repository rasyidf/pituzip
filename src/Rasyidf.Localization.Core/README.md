# Rasyidf.Localization.Core

A copy of the core of [Rasyidf.Localization](https://github.com/rasyidf/Rasyidf.Localization), with the part for Avalonia beside
it. MIT. Change things there first, then copy them here. Its [documentation](https://loca.rasyid.dev/) has more.

- Texts have keys: `Tr.Get("status.done.copied", items)` in C#, `{l:Tr common.actions.copy}` in XAML.
- `Tr.Count("common.count.files", n)` takes `files_one` or `files_other`. A language without a singular only has `_other`.
- An app embeds one JSON file for each language, such as `Strings.de-DE.json`, with nested objects for the parts of the keys.
  Toucan can edit these files. A text that is missing in a language shows in English.
- It needs no reflection, so it works in apps that are compiled ahead of time.
