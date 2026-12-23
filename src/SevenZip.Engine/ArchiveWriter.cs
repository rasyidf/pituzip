using SevenZip.Engine.Interop;

namespace SevenZip.Engine;

/// <summary>Writes new and edited archives through a temporary file.</summary>
internal static unsafe class ArchiveWriter
{
    public static OperationSummary Create(SevenZipLibrary library, string path, IReadOnlyList<SourceItem> items,
        CreateOptions options, bool overwrite, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!options.Format.CanEdit)
        {
            throw new SevenZipException($"Creating {options.Format.Name} archives is not supported.");
        }

        path = Path.GetFullPath(path);
        if (!overwrite && Path.Exists(path))
        {
            throw new IOException($"'{path}' already exists.");
        }

        UpdatePlan plan = UpdatePlan.Create([], new ArchiveEdit { Add = items });
        IOutArchive native = library.CreateHandler<IOutArchive>(options.Format);
        try
        {
            using var output = new TemporaryArchive(path);
            OperationSummary summary = Write(library, native, null, plan, output, options, null, progress, cancellationToken);
            output.MoveIntoPlace(overwrite);
            return summary;
        }
        finally
        {
            SevenZipLibrary.Release(native);
        }
    }

    /// <summary>Rewrites an open archive and replaces its file. Closes <paramref name="archive"/> on success.</summary>
    public static OperationSummary Update(SevenZipLibrary library, SevenZipArchive archive, IInArchive native, UpdatePlan plan,
        bool encryptNames, Action<OperationContext?> setReadContext, IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var options = new CreateOptions(archive.Format)
        {
            Password = archive.IsEncrypted ? archive.Password : null,
            EncryptNames = encryptNames,
        };

        // Replace the real file, not a link that points to it.
        string target = File.ResolveLinkTarget(archive.FilePath, returnFinalTarget: true)?.FullName ?? archive.FilePath;
        using var output = new TemporaryArchive(target);
        OperationSummary summary;
        try
        {
            summary = Write(library, (IOutArchive)native, native, plan, output, options, setReadContext, progress, cancellationToken);
        }
        finally
        {
            setReadContext(null);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(output.Path, File.GetUnixFileMode(target));
        }

        // Windows cannot replace an open file.
        archive.Dispose();
        output.MoveIntoPlace(overwrite: true);
        return summary with { ArchiveReplaced = true };
    }

    private static OperationSummary Write(SevenZipLibrary library, IOutArchive native, IInArchive? source, UpdatePlan plan,
        TemporaryArchive output, CreateOptions options, Action<OperationContext?>? setReadContext,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (options.Password is { } password && CreateOptions.CheckPassword(options.Format.Name, password) is { } problem)
        {
            throw new SevenZipException(problem);
        }

        if (!CreateOptions.MethodsFor(options.Format.Name).Contains(options.Method))
        {
            throw new SevenZipException($"{options.Method} does not work with {options.Format.Name} archives.");
        }

        // The engine writes an empty tar but cannot open it again.
        if (plan.Items.Count == 0 && options.Format.Name == "tar")
        {
            throw new SevenZipException("A tar archive cannot be empty. Keep at least one item, or delete the file.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        SetProperties(library, native, options);

        var context = new OperationContext(library, options.Password, cancellationToken);
        setReadContext?.Invoke(context);
        using var callback = new UpdateCallback(context, library, source, plan.Items, options.Password is not null, progress);
        using (FileStream stream = output.Create())
        {
            int hr = native.UpdateItems(new SeekableOutStreamAdapter(context, stream), (uint)plan.Items.Count, callback);
            context.ThrowIfStopped();
            if (hr != HResult.Ok)
            {
                throw new SevenZipException("The archive could not be written", hr);
            }

            stream.Flush(flushToDisk: true);
        }

        // Read the result back before it replaces anything.
        using (SevenZipArchive written = library.Open(output.Path, options.Password, cancellationToken))
        {
            if (written.HasErrors || written.Entries.Count != plan.Items.Count - callback.Issues.Count)
            {
                throw new SevenZipException("The new archive did not pass the check and was discarded.");
            }
        }

        return new OperationSummary(plan.ChangeCount - callback.Issues.Count, [.. plan.Issues, .. callback.Issues]);
    }

    private static void SetProperties(SevenZipLibrary library, IOutArchive native, CreateOptions options)
    {
        if (options.Format.Name == "tar")
        {
            return;
        }

        var properties = new List<(string Name, object Value)> { ("x", (uint)options.Strength) };
        if (options.Password is not null)
        {
            properties.Add(options.Format.Name == "zip" ? ("em", "AES256") : ("he", options.EncryptNames));
        }

        AddCompressionProperties(properties, options);
        nint* names = stackalloc nint[properties.Count];
        int stride = PropVariant.NativeSize;
        byte* values = stackalloc byte[properties.Count * stride];
        new Span<byte>(values, properties.Count * stride).Clear();
        var owned = new List<nint>();
        try
        {
            for (int i = 0; i < properties.Count; i++)
            {
                owned.Add(names[i] = library.AllocateString(properties[i].Name));
                var value = (PropVariant*)(values + i * stride);
                switch (properties[i].Value)
                {
                    case uint number:
                        PropVariant.Set(value, number);
                        break;
                    case bool flag:
                        PropVariant.Set(value, flag);
                        break;
                    case string text:
                        nint bstr = library.AllocateString(text);
                        owned.Add(bstr);
                        PropVariant.SetString(value, bstr);
                        break;
                }
            }

            int hr = ((ISetProperties)native).SetProperties(names, values, (uint)properties.Count);
            if (hr != HResult.Ok)
            {
                throw new SevenZipException("The compression settings were rejected", hr);
            }
        }
        finally
        {
            owned.ForEach(library.FreeString);
        }
    }

    /// <summary>Adds the optional settings, under the names of 7-Zip's own -m switches.</summary>
    private static void AddCompressionProperties(List<(string Name, object Value)> properties, CreateOptions options)
    {
        bool is7z = options.Format.Name == "7z";
        if (options.Threads is { } threads)
        {
            properties.Add(("mt", (uint)threads));
        }

        if (is7z && !options.Solid)
        {
            properties.Add(("s", false));
        }

        // Naming a method would turn compression back on.
        if (options.Strength == CompressionStrength.Store)
        {
            return;
        }

        if (options.Method != CompressionMethod.Automatic)
        {
            properties.Add((is7z ? "0" : "m", options.Method.ToString()));
        }

        if (options.DictionaryMegabytes is { } size && CreateOptions.UsesDictionary(options.Format.Name, options.Method))
        {
            properties.Add(("d", $"{size}m"));
        }
    }

    /// <summary>The archive being written, beside its final place. Deleted unless it was moved there.</summary>
    private sealed class TemporaryArchive : IDisposable
    {
        private readonly string _target;

        public TemporaryArchive(string target)
        {
            _target = target;

            // Keeps the extension: an empty tar has no other sign of its format.
            Path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(target)!,
                $".{Guid.NewGuid():N}.7zpart{System.IO.Path.GetExtension(target)}");
        }

        public string Path { get; }

        public FileStream Create() => new(Path, FileMode.CreateNew, FileAccess.ReadWrite);

        public void MoveIntoPlace(bool overwrite) => File.Move(Path, _target, overwrite);

        public void Dispose() => File.Delete(Path);
    }
}