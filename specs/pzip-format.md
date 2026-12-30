# PZip archive format, version 1.0

> **Shelved on 30 December 2026.** Do not implement this. A prototype showed that 7z does as well or better once it sorts
> files by type and uses a larger dictionary, and other programs can open 7z. The app got the option **Sort files by
> type** instead. The document is kept for its results and its safety rules.

**Status:** shelved. No release writes or reads `.pzip` files.

## Prototype results

A throwaway prototype wrote real `.pzip` files with the LZMA2 encoder and ARM64 filter of 7-Zip 26.06, at level 5. All
archives read back correctly. Sizes are in MB. *Sorted* is `qs=on`, and *Ultra* is level 9, with a dictionary of 256 MB.

| Several versions of the same files | Input | 7z default | PZip 4 MiB | PZip 16 MiB | PZip 64 MiB | 7z sorted | 7z sorted, Ultra |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 8 snapshots of source code | 269 | 55.6 | 11.8 | 11.3 | 11.1 | 11.0 | 10.6 |
| 2 builds of a JDK | 616 | 191.2 | 185.6 | 178.8 | 148.8 | 182.6 | 104.0 |
| 3 versions of Node | 978 | 158.4 | 160.1 | 152.4 | 144.9 | 153.8 | not measured |
| 3 versions of Python | 202 | 27.2 | 39.2 | 37.2 | 29.0 | 30.6 | 24.9 |

- **The first target** (section 1) was met for three of the four folders. For the source code, sorting alone gave the same
  gain in 7z.
- **Single files:** about 0.1 seconds with 16 MiB blocks, and up to 0.5 seconds with 64 MiB. Default 7z took 0.1 to 1
  second. Against 7z with solid blocks of 16 MiB, PZip was 14 to 20 % smaller for three folders and 1 % for Node.
- **One version of a folder**, 16 MiB blocks against default 7z: source code 3 % larger, JDK 7 %, Python 23 %.
- **Data that does not compress** grew by 0.06 %.

If this is ever taken up again: use blocks of 64 MiB, and lower the factor of the work limit (section 7) from 16 to about 2.
Real folders needed at most 0.41, and 16 still allows a small archive to cause 1.5 TB of work. Not measured: the x86 filter,
and folders with many more versions.

The rest is the draft as it was before the prototype.

The words *must*, *should* and *may* mark what is required, recommended and optional.

## 1. Goals

In order of priority:

1. **Never return wrong data.** Everything that is read back is checked, and damage is reported.
2. **Safe to open.** A hostile file must not write outside the target folder or exhaust the computer.
3. **Fast access to single files**, without unpacking the whole archive.
4. **Small**, above all for folders with repeated or near-identical content.

Not goals of version 1: opening in other programs, editing in place, its own encryption, streaming from a pipe,
repairing damage, and keeping everything a file system stores (section 3.3 lists what is lost).

### Targets

These are proposals to measure with a prototype, against 7z and zip at the app's default settings.

| Data | Target |
| --- | --- |
| Folder with several versions of the same files, larger than 7z's dictionary | Smaller than 7z |
| Source code and documents | At most 10 % larger than 7z |
| Extract one small file from a 1 GB archive | Under 1 second |
| Already compressed files (video, JPEG) | At most 1 % larger than the input |

If the prototype misses the first target, the format does not have enough of a reason to exist.

A first estimate for the second target, compared with 7z at level 5. It uses standard tools, 16 MiB blocks, fixed chunks
of 64 KiB and one copy of the index. It is not a prototype, and the first target is not measured yet.

| Data | Zstandard 12 | LZMA2 |
| --- | --- | --- |
| Source code of 7-Zip, 9 MB | 17 % larger | 1 % larger |
| Python and C headers, 33 MB | 18 % larger | 3 % larger |

This is why LZMA2 is the default (section 6).

## 2. Model

- An **entry** is a file or a folder.
- The content of a file is a list of **chunks**. Two files may use the same chunk, which is how repeated data is stored
  once.
- A **block** holds chunks one after another and is compressed as one unit.
- The **index** lists all blocks, chunks and entries. It is at the end of the file, so a writer works in one pass.

## 3. Layout

```
header
block 0
block 1
...
block n-1
index
footer
```

The parts follow each other without gaps: block 0 starts at offset 16, the index starts where the last block ends, and
the footer starts where the index ends.

All integers are unsigned and little-endian unless said otherwise. `varint` is unsigned LEB128, at most 10 bytes. A
writer must use the shortest form. A reader must refuse a longer form, and a value above 2^64 - 1. Strings are a
`varint` byte count followed by UTF-8.

Reserved fields must be 0, and a reader must refuse any other value. A *check* is the first bytes of a SHA-256, which
needs no second hash function.

### 3.1 Header, 16 bytes

| Offset | Size | Field | Value |
| --- | --- | --- | --- |
| 0 | 8 | magic | `50 5A 49 50 0D 0A 1A 0A` (`PZIP\r\n\x1a\n`) |
| 8 | 1 | major version | 1 |
| 9 | 1 | minor version | 0 |
| 10 | 2 | flags | 0. No bit is defined yet |
| 12 | 4 | check | first 4 bytes of the SHA-256 of bytes 0 to 11 |

The line endings in the magic show at once that a transfer in text mode damaged the file.

### 3.2 Block

A 48-byte block header, then `stored size` bytes of data.

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 2 | magic `42 4B` (`BK`) |
| 2 | 1 | method |
| 3 | 1 | filter |
| 4 | 1 | method property |
| 5 | 3 | reserved, 0 |
| 8 | 4 | stored size |
| 12 | 4 | raw size |
| 16 | 32 | SHA-256 of the raw data, before the filter |

| Method | Meaning | Method property |
| --- | --- | --- |
| 0 | Stored, not compressed. Stored size equals raw size | 0 |
| 1 | Zstandard, one frame | 0 |
| 2 | LZMA2 | the LZMA2 dictionary size byte, as in 7z and xz |

| Filter | Meaning |
| --- | --- |
| 0 | None |
| 1 | BCJ for x86 and x64, as in 7-Zip |
| 2 | BCJ for ARM64, as in 7-Zip |

The writer applies the filter and then the method. The reader reverses them. Filters start at position 0 in every block.

A stored block has filter 0. The method, filter, property and sizes must equal those in the index.

Chunks may have padding between them, of bytes with value 0. A writer uses it to keep code aligned for the ARM64 filter
(section 6). Readers ignore it; the SHA-256 of the block covers it.

A block can be decompressed on its own: no block depends on another. This allows parallel work and single-file access.

### 3.3 Index

The index is compressed with one of the methods above, without a filter. There is one copy (section 9 explains why).
Decompressed, it is:

```
index   = varint block_count, block*
          varint chunk_count, chunk*
          varint entry_count, entry*

block   = varint offset          ; of the block header, from the start of the file
          u8 method, u8 filter, u8 property
          varint stored_size, varint raw_size

chunk   = varint block_number
          varint offset          ; in the raw data of the block
          varint length
          u8[32] sha256

entry   = varint record_size     ; bytes that follow
          u8 type                ; 0 file, 1 folder. 2 is reserved for symbolic links
          string path
          s64 modified           ; nanoseconds since 1970-01-01 UTC
          u16 mode               ; Unix permission bits. 0 if attribute bit 2 is clear
          u8 attributes          ; bit 0 read-only, bit 1 hidden, bit 2 mode is known
          type 0: u8 transform, varint size, varint n, varint chunk_number * n, u8[32] sha256
```

`record_size` lets a reader skip fields that a later minor version appends to an entry (section 5.1).

`transform` is 0 in version 1.0. It is reserved for recompression (section 9).

`sha256` of a file is over its whole content. An empty file has no chunks.

Not kept: links, extended attributes, access control lists, owner and group, creation time, resource forks, alternate
streams, and which blocks of a file are sparse. Hard links become separate files, whose content is stored once.

### 3.4 Footer, the last 72 bytes

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 8 | offset of the index |
| 8 | 4 | stored size of the index |
| 12 | 4 | raw size of the index |
| 16 | 1 | method of the index |
| 17 | 1 | method property |
| 18 | 6 | reserved, 0 |
| 24 | 32 | SHA-256 of the raw index |
| 56 | 8 | check: first 8 bytes of the SHA-256 of bytes 0 to 55 |
| 64 | 8 | magic `50 5A 49 50 45 4E 44 0A` (`PZIPEND\n`) |

## 4. Paths

- Valid UTF-8, with `/` between segments. Writers should store names as the file system gives them, without Unicode
  normalization.
- A name that cannot be written as UTF-8, which Linux and Windows allow, is not stored. The writer skips the item and
  reports it. It must not replace characters.
- Relative: no leading `/`, no empty, `.` or `..` segment, no NUL.
- At most 4096 bytes, and 255 bytes per segment.
- No two entries may have the same path.
- Every folder above an entry must be in the index itself, as a folder and before that entry. So a file `a` and an entry
  `a/b` cannot both exist, and folders come before their content.
- Some file systems treat names that differ only in case or Unicode form as equal. Extraction must treat such a clash
  like an existing file, not overwrite silently.

## 5. Reading

A reader:

1. checks the header: magic, check, major version and flags,
2. reads the footer, and checks its magic and check,
3. reads the index, and checks its size and SHA-256,
4. validates the whole index (section 7) before it creates anything,
5. for each wanted file, reads the blocks its chunks are in, checks each block and chunk, and checks the file's SHA-256.

If the header, footer or index fails a check, the archive cannot be opened, and the message says which part is damaged.

A file that fails a check must not be left under its real name.

Testing an archive also reads the blocks and padding that no wanted file needs, so that it covers every byte.

### 5.1 Other versions

| Found | Reader of version 1.0 |
| --- | --- |
| Higher major version | Refuses the archive |
| Higher minor version | Opens it |
| Unknown flag in the header | Refuses the archive, whatever the minor version |
| Unknown method, filter or transform | Fails the files that need it, names the reason, and reads the others |
| Unknown entry type, including 2 | Skips the entry and reports it |
| Unknown attribute bit | Ignores it |
| Bytes after the known fields of an entry, or after the last entry | Ignores them if the minor version is higher, otherwise refuses the archive |

An unknown method cannot be used for the index: the archive is then refused.

A minor version may only add what this table lets an old reader handle. The fields from `type` to `attributes` keep
their place in every version 1. Block and chunk records cannot grow. A change that an old reader must not ignore needs a
flag.

With an unknown transform, the size of a file need not equal the sum of its chunk lengths. All other checks still apply.

## 6. Writing

Only sections 3 and 4 and the limits in section 7 bind a writer. The choices below can change without a new format
version.

- **Chunking:** content-defined (FastCDC), with a minimum of 16 KiB, an average of 64 KiB and a maximum of 256 KiB.
  A file under the minimum is one chunk.
- **Deduplication:** by SHA-256. An equal hash and length means an equal chunk.
- **Grouping:** sort files by kind, then extension, then name, so similar data is in the same block. Data for a filter
  goes into blocks of its own, because a block has one filter.
- **Order of entries:** all folders first, then files in the order of their first block. Unpacking in this order reads
  each block once in the usual case, and keeps within the work limit in section 7. The app sorts what it shows.
- **Block size:** 16 MiB raw.
- **Method:** stored for data that does not shrink, tested on a sample. Otherwise by level, with LZMA2 as the default:

  | Level | Method |
  | --- | --- |
  | Fast | Zstandard 3 |
  | Normal (default) | LZMA2, level 5 |
  | Small | LZMA2, level 9 |

  The LZMA2 dictionary is as large as the block. A larger one has no use.
- **Index:** LZMA2.
- **Filter:** by the file's header (PE, ELF, Mach-O), not by its name. The parts of a universal Mach-O file can go into
  blocks with different filters.
- **Alignment:** the ARM64 filter only finds instructions at multiples of 4. In a block with that filter, add up to 3
  bytes of padding before a chunk, so that its offset in the block and its offset in the file are equal modulo 4. In a
  test with `7z.so` (2.5 MB), the filter saved 5.5 % when aligned, and made the result 0.7 % larger when shifted by one
  byte.
- **Repeated reads:** deduplication can scatter a file over many blocks. If that would break the work limit in section
  7, store the chunk again. The chunk table may hold equal chunks.
- **Links** are skipped and reported, as the app does for other formats.
- Write to a temporary file beside the target, read it back to check, then move it into place. This is what the app
  already does for other formats.
- A file that changes while it is read is an error, not a silent mix of old and new.
- The same input and settings should give the same bytes, also with several threads.

## 7. Safety

The file is untrusted. These limits are part of the format, and a reader must enforce them **before** it allocates
memory or creates files:

| Limit | Value |
| --- | --- |
| Raw size of a block | 64 MiB |
| Stored size of a block, or of the index | its raw size |
| Length of a chunk | 1 MiB, not 0 |
| Raw size of the index | 256 MiB |
| Blocks | 1,000,000 |
| Chunks | 7,000,000 |
| Entries | 1,000,000 |
| Chunk numbers in one file | 16,000,000 |
| Chunk numbers in all files | 64,000,000 |
| Work to unpack everything | see below |

A writer whose compressed block or index is not smaller than the raw data must store it instead.

The size of the index limits an archive to roughly 350 GB of different data with chunks of 64 KiB. Repeated data takes
only a few bytes. A writer that reaches a limit must stop with an error that says so. It may use larger chunks to avoid
that.

**Work limit.** A small file could name chunks from two large blocks in turn, and make a reader decompress them again
each time. So the work is limited, and can be computed from the index alone:

- Go through the chunk numbers of all files, in the order of the index.
- Keep the blocks used most recently, up to 256 MiB of raw data. When a chunk's block is not among them, add its raw
  size to the work, and drop the blocks used longest ago until it fits.
- The work must be at most the raw size of all blocks, plus 16 times the summed length of the chunks gone through. The
  declared file sizes are not used, because they cannot be checked for an unknown transform.

A reader that keeps the same blocks in memory never does more work than this when it unpacks everything in order.

Also:

- Every offset, size and number is checked against the file and the tables, without integer overflow. A count is checked
  against the bytes left in the index before memory is allocated for it.
- The parts of the file follow each other as in section 3. The offsets of the blocks, the index and the footer must
  agree.
- A chunk lies wholly inside its block. A file's size equals the sum of its chunk lengths.
- A decompressor stops at the declared raw size. Producing more or less is an error, and so are stored bytes left over.
  An LZMA2 dictionary or Zstandard window larger than 64 MiB is refused.
- Deduplication lets a small archive describe a huge output. Before extraction, compare the total size with the free
  space and ask if it does not fit.
- Extraction uses the app's `SafePath` rules and never writes through a link that is already on the disk. Version 1.0
  never creates links.
- Permissions follow the rule the app has for other formats, in `PendingFile`: setuid, setgid, sticky and write access
  for group and others are never restored, and the owner can always read. Only files get permissions and times, not
  folders.
- Files that come out of a marked download get the mark (`DownloadMark`).

A checksum finds damage. It does not prove who made the archive.

## 8. Encryption

Version 1 has none of its own. To protect an archive, the app encrypts the whole file with age, giving `.pzip.age`, as
it already does for other formats. That hides the names and detects changes. The cost is that opening one decrypts the
whole archive first.

## 9. Later versions

In likely order. None of these is designed yet.

- **Recompression** of JPEG, PNG and zip-based documents, through `transform`. A transform must rebuild the original
  bytes exactly, and a writer must verify that before it uses one.
- **Symbolic links**, as entry type 2 with a target. The app does not add or extract links in any format today, so this
  is new work with its own risks. At least: create a link only if its target is relative and stays inside the
  destination, create links after all files, and follow other links in that check, so that a chain cannot lead outside.
- **Recovery data** (Reed-Solomon) to repair damaged blocks, the index and the footer.
- **Editing:** adding, renaming and deleting files.

Version 1 can lose data to damage. A damaged block loses every file that uses its chunks, and deduplication can make
that many files. A damaged header, index or footer, or a file that was cut off, loses the whole archive.

A second copy of the index was considered. It costs about 3 % for source code. Beside the first copy it does not help
when the end of the file is missing, and it needs a second footer too. Recovery data can cover the blocks as well.

## 10. In PituZip

| Part | Work |
| --- | --- |
| New library `SevenZip.Pzip` | Reader, writer and their tests. No user interface |
| Creating | An `IOutputFormat` in `SevenZip.Modules.Formats` |
| Opening | The app reads archives through the 7-Zip engine. It needs a way to use another reader. This is the largest change |
| LZMA2 and filters | The macOS build of the engine exports `CreateEncoder` and `CreateDecoder` and contains LZMA2 and both filters. The app only uses `CreateObject` today. To check: calling them for single streams, and the Windows and Linux builds |
| Zstandard | 7-Zip 26.06 only decompresses it, so writing needs another library. Only the Fast level needs it |

`CONTRIBUTING.md` says "Never write your own cryptography or file format", under encryption. Change that line to cover
encryption only, or drop this format.

## 11. Tests

- Round trip: empty files and folders, Unicode names, large files, many small files, duplicates.
- Links and names that are not valid UTF-8 are skipped and reported.
- Fixed sample archives that every later version must still open.
- Each limit and check in sections 3, 4 and 7, with a file built to break it. This includes the work limit, a file `a`
  beside `a/b`, a missing parent folder, nonzero reserved fields and overlong varints.
- Each row of the table in section 5.1.
- The writer keeps within the work limit for files that share many scattered chunks.
- Fuzzing of the footer and index parser.
- Damage: flip each byte of a small archive in turn, and cut it off at each length. Testing the archive reports an
  error, or, if a decompressor ignores the flipped bit, returns exactly the original data. It never returns wrong data.

## 12. Open questions

1. **Extension.** `.pzip` is assumed. Others may use it already; this is not checked.
2. **Work limit.** 256 MiB and 16 times are guesses. The prototype should measure what real folders with many versions
   need.
3. **Block size.** 16 MiB trades size for faster access. The prototype should measure 4, 16 and 64 MiB.
4. **Hash.** SHA-256 needs no new dependency. BLAKE3 may be faster.
