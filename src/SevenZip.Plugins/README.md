# Write a plugin

> **Deprecated since 0.4.** The released app is compiled ahead of time and cannot load plugins. They only load in a build with
> the .NET runtime: `dotnet run --project src/SevenZip.App -p:PublishAot=false`. The built-in modules still use these
> interfaces, so to add something to PituZip, add it to one of them and send a pull request.

A plugin is a .NET class library that adds formats to create, list columns, list views, sidebar panels, checksums or
encryption of whole archives to PituZip. It can't add formats to open; those come from the 7-Zip library.

[`samples/PituZip.Sample.Plugin`](../../samples/PituZip.Sample.Plugin) adds one of each, except encryption. Copy it to start.

## Your responsibility

Plugins are the work of their authors. The PituZip project does not own, check or endorse plugins made by others, has no rights
to them, and accepts no liability for them, as far as the law allows. As the author you are responsible for what your plugin
does, for the licences of everything in it, and for following the law where you offer it.

- Only include code and formats that you have the right to use and pass on
- **Do not make a plugin that creates rar archives** without permission from the owner of RAR. The licence of the RAR code
  in the 7-Zip library, which comes with PituZip, forbids using that code to develop a RAR (WinRAR) compatible archiver
- Do not use names or logos in a way that suggests your plugin comes from PituZip, 7-Zip or WinRAR

## The class

Reference `SevenZip.Plugins` and `SevenZip.Engine` without copying them to the output, as the sample does. The app supplies
both, and Avalonia. Write one public class that implements `IPituZipPlugin`:

```csharp
public sealed class MyPlugin : IPituZipPlugin
{
    public void Initialize(IPluginContext context) =>
        context.AddColumn(new ListColumn("acme.tools.length", "Name length", item => item.Name.Length.ToString()));
}
```

| Method | Adds | Capability |
| --- | --- | --- |
| `AddFormat` | a format in the New archive dialog. `IOutputFormat.Options` says which controls it uses | `formats` |
| `AddColumn` | a column in View > Columns | `views` |
| `AddView` | an entry in View > Show Items As | `views` |
| `AddPanel` | an Avalonia control in the sidebar | `views` |
| `AddChecksum` | an entry in File > Checksum | `checksums` |
| `AddEncryption` | encryption around a whole archive, such as photos.tar.gz.age | `encryption` |

Formats, checksums and encryption run on a background thread. Columns, views and panels run on the UI thread, so keep them fast.

## Encryption

An `IArchiveEncryption` turns a finished archive into another file, and back. So it works with every format. The app opens
such files, asks for the password, and decides where files go. A plugin that adds one gets the passwords the user enters
for it, and the trust question says so.

- Use an established file format and library. Never write your own cryptography
- Work only with the two streams. Leave both open. Don't create files
- `Decrypt` throws `ArchivePasswordException` for a wrong password and `InvalidDataException` for a damaged or unsupported
  file
- `Recognizes` must be cheap. It gets the first `SignatureLength` bytes of each file that is opened, and returns true only
  if the file needs a password
- All of this is called off the UI thread, and may run for several files at the same time
- `CheckPassword` explains why a password cannot be used

`IOutputFormat.Encryptions` is something else. It lists the encryption a format has itself, such as AES in zip. Don't list
an `IArchiveEncryption` there.

## plugin.json

```json
{
  "id": "acme.tools",
  "name": "Acme tools",
  "version": "1.0.0",
  "apiVersion": "1.0",
  "entryAssembly": "Acme.Tools.dll",
  "capabilities": ["views"],
  "author": "Acme",
  "description": "Adds a column with the length of the name."
}
```

- `id` has lower-case letters, digits, dots and hyphens. Everything the plugin adds needs an id that starts with it and a dot
- `apiVersion` is the version of these interfaces you built for. The major version must be the same as in the app, and the
  minor version must not be newer
- `capabilities` lists what the plugin adds. Anything else is refused

## Install

Put `plugin.json`, your .dll and the libraries it needs in a folder of their own in the plugins folder, which
Settings > Plugins opens. Start PituZip, trust the plugin on the same page and start PituZip again.

Each plugin has its own load context, so two plugins can use different versions of a library. That is not a sandbox: a
plugin has all rights of the user. Trust is tied to a SHA-256 of all files in the folder, so each change needs trust again,
also while you develop. Don't write files into your plugin's folder.

If a plugin fails at startup, nothing of it is used and Settings > Plugins shows the reason.
