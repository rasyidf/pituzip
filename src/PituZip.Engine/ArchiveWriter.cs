using System.Globalization;

using PituZip.Engine.Interop;

namespace PituZip.Engine;

/// <summary>Writes new and edited archives through a temporary file.</summary>
internal static unsafe class ArchiveWriter
{
    public static OperationSummary Create(SevenZipLibrary library, string path, IReadOnlyList<SourceItem> items,
        CreateOptions options, bool overwrite, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!options.Format.CanWrite)
        {
            throw new SevenZipException(Tr.Get("errors.engine.createUnsupported", options.Format.Name));
        }

        if (options.Format.HoldsOneFile && items is not [{ IsDirectory: false, LinkTarget: null }])
        {
            throw new SevenZipException(Tr.Get("errors.engine.oneFileOnly", options.Format.Name));
        }

        path = Path.GetFullPath(path);
        string first = options.VolumeBytes is null ? path : SplitFile.PartPath(path, 1);
        if (!overwrite && Path.Exists(first))
        {
            throw new IOException(Tr.Get("errors.engine.alreadyExists", first));
        }

        CheckExtras(options);
        IReadOnlyList<SourceItem> links = options.Format.Profile is { CanHoldLinks: true } ? [] : [.. items.Where(i => i.LinkTarget is not null)];
        UpdatePlan plan = UpdatePlan.Create([], new ArchiveEdit { Add = links.Count == 0 ? items : [.. items.Except(links)] });
        if (links.Count > 0)
        {
            plan = plan with { Issues = [.. plan.Issues, .. links.Select(l => new EntryIssue(l.DiskPath, EntryStatus.LinkSkipped))] };
        }

        if (ParallelZipWriter.LevelFor(options) is { } level)
        {
            using var output = new TemporaryArchive(path, null);
            OperationSummary summary = WriteAndCheck(library, plan, output, null, stream => ParallelZipWriter.Write(stream,
                [.. plan.Items.Select(i => i.Source!)], level, ParallelZipWriter.ThreadsFor(options), progress, cancellationToken), options, cancellationToken);
            output.MoveIntoPlace(overwrite);
            return summary;
        }

        IOutArchive native = library.CreateHandler<IOutArchive>(options.Format);
        try
        {
            using var output = new TemporaryArchive(path, options.VolumeBytes);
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
        CompressionSettings? settings, bool encryptNames, Action<OperationContext?> setReadContext, IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var options = new CreateOptions(archive.Format, settings ?? new CompressionSettings())
        {
            Password = archive.IsEncrypted ? archive.Password : null,
            EncryptNames = encryptNames,
            VolumeBytes = null,
            SelfExtracting = false,
        };
        CheckExtras(options);

        // Replace the real file, not a link that points to it.
        string target = File.ResolveLinkTarget(archive.FilePath, returnFinalTarget: true)?.FullName ?? archive.FilePath;
        using var output = new TemporaryArchive(target, null);
        OperationSummary summary;
        try
        {
            summary = Write(library, (IOutArchive)native, native, plan, output, options, setReadContext, progress, cancellationToken);
        }
        finally
        {
            setReadContext(null);
        }

        Replace(archive, target, output);
        return summary with { ArchiveReplaced = true };
    }

    /// <summary>Writes a copy of a zip archive with another comment and replaces the file. Closes <paramref name="archive"/> on success.</summary>
    public static void SetComment(SevenZipLibrary library, SevenZipArchive archive, string comment, IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        string target = File.ResolveLinkTarget(archive.FilePath, returnFinalTarget: true)?.FullName ?? archive.FilePath;
        using var output = new TemporaryArchive(target, null);
        using (var source = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var copy = (FileStream)output.Create())
        {
            var buffer = new byte[1 << 20];
            for (int read; (read = source.Read(buffer)) > 0;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                copy.Write(buffer, 0, read);
                progress?.Report(new OperationProgress((ulong)copy.Position, (ulong)source.Length, null));
            }

            ZipComment.Write(copy, comment);
            copy.Flush(flushToDisk: true);
        }

        using (SevenZipArchive written = library.Open(output.Path, archive.Password, cancellationToken))
        {
            if (written.HasErrors || written.Entries.Count != archive.Entries.Count || (written.Comment ?? string.Empty) != comment)
            {
                throw new SevenZipException(Tr.Get("errors.engine.checkFailed"));
            }
        }

        Replace(archive, target, output);
    }

    /// <summary>Puts the new file in the place of the old one, with the same permissions and download mark.</summary>
    private static void Replace(SevenZipArchive archive, string target, TemporaryArchive output)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(output.Path, File.GetUnixFileMode(target));
        }

        DownloadMark.Copy(target, output.Path);

        // Windows cannot replace an open file.
        archive.Dispose();
        output.MoveIntoPlace(overwrite: true);
    }

    /// <summary>Refuses a comment or a self-extracting file where the format has none, before anything is written.</summary>
    private static void CheckExtras(CreateOptions options)
    {
        if (!string.IsNullOrEmpty(options.Comment))
        {
            string? problem = options.Format.Profile is { CanHaveComment: true } ? ZipComment.Check(options.Comment)
                : Tr.Get("errors.engine.commentUnsupported", options.Format.Name);
            if (problem is not null)
            {
                throw new SevenZipException(problem);
            }
        }

        if (options.SelfExtracting && (options.Format.Profile is not { CanSelfExtract: true } || options.VolumeBytes is not null))
        {
            throw new SevenZipException(Tr.Get("errors.engine.sfxUnsupported"));
        }
    }

    private static OperationSummary Write(SevenZipLibrary library, IOutArchive native, IInArchive? source, UpdatePlan plan,
        TemporaryArchive output, CreateOptions options, Action<OperationContext?>? setReadContext,
        IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        // Only formats with a profile get here: creating checks CanWrite, and only those can be edited.
        FormatProfile profile = options.Format.Profile!;
        if (options.Password is { } password)
        {
            if (profile.CheckPassword(password) is { } problem)
            {
                throw new SevenZipException(problem);
            }

            if (options.Encryption is { } id && !profile.Encryptions.Any(e => e.Id == id))
            {
                throw new SevenZipException(Tr.Get("errors.engine.encryptionUnsupported", options.Format.Name, id));
            }
        }

        if (!profile.Methods.Contains(options.Method))
        {
            throw new SevenZipException(Tr.Get("errors.engine.methodUnsupported", options.Method, options.Format.Name));
        }

        // The engine writes an empty tar but cannot open it again.
        if (plan.Items.Count == 0 && !profile.CanBeEmpty)
        {
            throw new SevenZipException(Tr.Get("errors.engine.emptyTar"));
        }

        cancellationToken.ThrowIfCancellationRequested();
        SetProperties(library, native, profile, options);

        var context = new OperationContext(library, options.Password, cancellationToken);
        setReadContext?.Invoke(context);
        using var callback = new UpdateCallback(context, library, source, plan.Items, options.Password is not null, progress);
        return WriteAndCheck(library, plan, output, options.Password, stream =>
        {
            int hr = native.UpdateItems(new SeekableOutStreamAdapter(context, stream), (uint)plan.Items.Count, callback);
            context.ThrowIfStopped();
            return hr == HResult.Ok ? callback.Issues : throw new SevenZipException(Tr.Get("errors.engine.writeFailed"), hr);
        }, options, cancellationToken);
    }

    /// <summary>Writes the temporary archive, and reads it back before it replaces anything.</summary>
    /// <param name="library">The library that reads it.</param>
    /// <param name="plan">What should be in it.</param>
    /// <param name="output">Where to write.</param>
    /// <param name="password">Password to read it with.</param>
    /// <param name="write">Writes the archive, and returns the files that could not be read.</param>
    /// <param name="options">Say whether there is a program before the archive, and a comment behind it.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    private static OperationSummary WriteAndCheck(SevenZipLibrary library, UpdatePlan plan, TemporaryArchive output, string? password,
        Func<Stream, IReadOnlyCollection<EntryIssue>> write, CreateOptions options, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<EntryIssue> issues;
        using (Stream stream = output.Create())
        {
            issues = options.SelfExtracting ? SelfExtractor.Write(stream, write) : write(stream);
            if (!string.IsNullOrEmpty(options.Comment))
            {
                ZipComment.Write(stream, options.Comment);
            }

            if (stream is FileStream file)
            {
                file.Flush(flushToDisk: true);
            }
            else
            {
                stream.Flush();
            }
        }

        using (SevenZipArchive written = library.Open(output.Path, password, cancellationToken))
        {
            if (written.HasErrors || written.Entries.Count != plan.Items.Count - issues.Count)
            {
                throw new SevenZipException(Tr.Get("errors.engine.checkFailed"));
            }
        }

        return new OperationSummary(plan.ChangeCount - issues.Count, [.. plan.Issues, .. issues]);
    }

    private static void SetProperties(SevenZipLibrary library, IOutArchive native, FormatProfile profile, CreateOptions options)
    {
        var properties = new List<(string Name, object Value)>();
        if (profile.Compresses)
        {
            properties.Add(("x", (uint)options.Strength));
            if (options.Password is not null)
            {
                properties.Add(profile.EncryptionProperty!(options));
            }

            AddCompressionProperties(properties, profile, options);
        }

        if (CreateOptions.CheckParameters(options.Parameters) is { } problem)
        {
            throw new SevenZipException(problem);
        }

        properties.AddRange(CreateOptions.SplitParameters(options.Parameters).Select(ParseParameter));
        if (properties.Count == 0)
        {
            return;
        }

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
                throw new SevenZipException(Tr.Get("errors.engine.settingsRejected"), hr);
            }
        }
        finally
        {
            owned.ForEach(library.FreeString);
        }
    }

    /// <summary>Adds the optional settings, under the names of 7-Zip's own -m switches.</summary>
    private static void AddCompressionProperties(List<(string Name, object Value)> properties, FormatProfile profile,
        CreateOptions options)
    {
        if (options.Threads is { } threads)
        {
            properties.Add(("mt", (uint)threads));
        }

        if (profile.SupportsSolid && !options.Solid)
        {
            properties.Add(("s", false));
        }
        else if (profile.SupportsSolid)
        {
            if (options.SolidBlockMegabytes is { } block)
            {
                properties.Add(("s", $"{block}m"));
            }

            if (options.SortByType)
            {
                properties.Add(("qs", true));
            }
        }

        // Naming a method would turn compression back on.
        if (options.Strength == CompressionStrength.Store)
        {
            return;
        }

        if (options.Method != CompressionMethod.Automatic)
        {
            properties.Add((profile.MethodProperty, options.Method.ToString()));
        }

        if (options.DictionaryMegabytes is { } size && profile.UsesDictionary(options.Method))
        {
            properties.Add(("d", $"{size}m"));
        }

        if (profile.BlockMegabytes(options) is { } blockSize)
        {
            properties.Add(("c", $"{blockSize}m"));
        }

        if (options.WordSize is { } word && profile.WordSizes(options.Method).Count > 0)
        {
            properties.Add((options.Method == CompressionMethod.Ppmd ? "o" : "fb", (uint)word));
        }
    }

    /// <summary>Reads one parameter the way 7-Zip does: name=value, name=number, or name+ and name- for on and off.</summary>
    private static (string Name, object Value) ParseParameter(string parameter)
    {
        if (parameter.Split('=', 2) is [var name, var value])
        {
            return (name, uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) ? number : value);
        }

        return parameter[^1] is '+' or '-' ? (parameter[..^1], parameter[^1] == '+') : (parameter, string.Empty);
    }

    /// <summary>The archive being written, beside its final place. Deleted unless it was moved there.</summary>
    private sealed class TemporaryArchive : IDisposable
    {
        private readonly string _target;
        private readonly string _basePath;
        private readonly long? _volumeBytes;

        public TemporaryArchive(string target, long? volumeBytes)
        {
            _target = target;
            _volumeBytes = volumeBytes;

            // Keeps the extension: an empty tar has no other sign of its format.
            _basePath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(target)!,
                $".{Guid.NewGuid():N}.7zpart{System.IO.Path.GetExtension(target)}");
        }

        /// <summary>The file to open to read the archive back.</summary>
        public string Path => _volumeBytes is null ? _basePath : SplitFile.PartPath(_basePath, 1);

        public Stream Create() => _volumeBytes is { } size
            ? SplitFile.Create(_basePath, size)
            : new FileStream(_basePath, FileMode.CreateNew, FileAccess.ReadWrite);

        public void MoveIntoPlace(bool overwrite)
        {
            if (_volumeBytes is null)
            {
                File.Move(_basePath, _target, overwrite);
                return;
            }

            // A part left over from an older, longer set would look like the end of this one.
            int count = SplitFile.FindParts(_basePath).Count;
            if (!overwrite && Enumerable.Range(1, count + 1).Select(i => SplitFile.PartPath(_target, i)).FirstOrDefault(File.Exists) is { } taken)
            {
                throw new IOException(Tr.Get("errors.engine.alreadyExists", taken));
            }

            for (int i = 1; i <= count; i++)
            {
                File.Move(SplitFile.PartPath(_basePath, i), SplitFile.PartPath(_target, i), overwrite);
            }

            for (int i = count + 1; File.Exists(SplitFile.PartPath(_target, i)); i++)
            {
                File.Delete(SplitFile.PartPath(_target, i));
            }
        }

        public void Dispose()
        {
            File.Delete(_basePath);
            if (_volumeBytes is not null)
            {
                foreach (string part in Directory.EnumerateFiles(System.IO.Path.GetDirectoryName(_basePath)!, System.IO.Path.GetFileName(_basePath) + ".*"))
                {
                    File.Delete(part);
                }
            }
        }
    }
}