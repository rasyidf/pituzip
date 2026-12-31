# Parallel zip prototype

Tested whether zip files can be written faster by using more processor cores. Both parts are now in the engine, so the code here
is deprecated and only kept for the benchmark. The results are in the [roadmap](../../ROADMAP.md#speed).

- **Create:** cuts large files into pieces of 1 MiB, compresses the pieces at the same time with .NET's zlib, and joins them
  into one normal deflate stream. Any zip program can open the result. The engine does this in `ParallelZipWriter.cs`.
- **Extract:** this part is now in the engine, in `ExtractShares.cs`. `ParallelExtractor` is deprecated and only calls it.

## Benchmark

The work folder must be empty or new. The archives stay in it.

```sh
dotnet run -c Release --project prototypes/ParallelZip -- <file or folder> <work folder> [runs]
```

Put `chunks` after the number of runs to compare piece sizes, or `prototype` to leave out 7-Zip.

## Not done

- Passwords, parts, editing, and methods other than Deflate. The engine leaves these to the 7-Zip library
- Progress, and files that cannot be read. Only the engine has these
