# Parallel zip prototype

Tests whether zip files can be written faster by using more processor cores. The app does not use it. The results are in the
[roadmap](../../ROADMAP.md#speed).

- **Create:** cuts large files into pieces of 1 MiB, compresses the pieces at the same time with .NET's zlib, and joins them
  into one normal deflate stream. Any zip program can open the result.
- **Extract:** this part is now in the engine, in `ExtractShares.cs`. `ParallelExtractor` is deprecated and only calls it.

## Benchmark

The work folder must be empty or new. The archives stay in it.

```sh
dotnet run -c Release --project prototypes/ParallelZip -- <file or folder> <work folder> [runs]
```

Put `chunks` after the number of runs to compare piece sizes, or `prototype` to leave out 7-Zip.

## Not done

- Passwords, parts, progress, editing, and methods other than Deflate
- A file that cannot be read stops the run. The app skips and reports it
