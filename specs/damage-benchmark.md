# Damage benchmark

How much of a damaged archive comes out again, in PituZip and in 7-Zip. Measured on 2 January 2027, on macOS with an Apple silicon
Mac, with PituZip from `next-0.4` and 7-Zip 26.06, the version that is in PituZip too. The program and how to run it are in
[prototypes/DamageBenchmark](../prototypes/DamageBenchmark/README.md). Two runs gave the same tables.

150 files, 16.3 MB. 1212 runs. Random damage was repeated 20 times at other places, and the tables show the average.

## What it shows

- **zip, 7z and tar: as many whole files as 7-Zip,** in every row with one file. Normal extracting saves as many as Rescue. What
  Rescue adds is a new archive with only the whole files.
- **tar.gz and tar.zst: Rescue saves as many whole files as 7-Zip,** such as 82 to 97% if only the end is missing. Normal extracting
  gives nothing as soon as anything is damaged.
- **But some of those files can be wrong, and no program can name them.** The checksum is for the whole tar. 20 repeats with one
  changed bit left 20 wrong files in tar.gz. PituZip asks before it saves, and warns again after. 7-Zip says that the tar is
  damaged.
- **zip in parts without the first part:** 7-Zip gets 19% of the files from the second part. PituZip does not open it.
- **7z needs its start and its end.** Both programs get nothing if 1 KB is damaged there. Files that are compressed together are
  lost together: with 16 changed bits, 19% are whole in the solid archive and 94% in the other one.
- **Fewer right bytes than 7-Zip,** as PituZip does not keep a file that fails its check. 7-Zip leaves it on the disk, and names it.
  That is on purpose, and may be a choice for Rescue later.
- **Silent damage:** PituZip never gives a wrong file without a warning, except from plain tar, which has no checksums for content. 7-Zip has the same there.
- **Names can be damaged too:** one zip gave a whole file under a wrong name. Nothing in that zip showed it. Both programs do that.

## What it found in PituZip

If the middle or last part of a 7z in parts was missing, PituZip joined the other parts to one file, and said that there was no
problem. All 150 files were missing without a warning, in extracting, test and Rescue. It now says that the archive is not
supported or is damaged. `RescueTests` has tests for a missing part, and for joining parts of other files, which still works.

Rescue also gave nothing from a damaged tar.gz or tar.zst at first. It now reads what is left of the tar.

The tables are from after both changes.

## Limits

- Made-up files of 16 MB. Real archives are larger, and the solid blocks of a large 7z lose less than all of it.
- Not measured: WinRAR, rar, passwords, changed bytes in archives in parts, Windows and Linux.
- "Not named" means that no message has the path of the file, even if the program says that something is damaged.

## Files that are whole, in percent

| Archive | Damage | PituZip | PituZip Rescue | 7-Zip |
| --- | --- | --- | --- | --- |
| zip | None | 100.0 | 100.0 | 100.0 |
| zip | Last 1% missing | 98.0 | 98.0 | 98.0 |
| zip | Last 5% missing | 84.7 | 84.7 | 84.7 |
| zip | Last 20% missing | 82.0 | 82.0 | 82.0 |
| zip | 1 changed bit | 99.3 | 99.3 | 99.3 |
| zip | 16 changed bits | 94.1 | 94.1 | 94.1 |
| zip | 256 changed bits | 69.7 | 69.7 | 69.7 |
| zip | First 1 KB overwritten | 99.3 | 99.3 | 99.3 |
| zip | Last 1 KB overwritten | 100.0 | 100.0 | 100.0 |
| 7z solid | None | 100.0 | 100.0 | 100.0 |
| 7z solid | Last 1% missing | 0.0 | 0.0 | 0.0 |
| 7z solid | Last 5% missing | 0.0 | 0.0 | 0.0 |
| 7z solid | Last 20% missing | 0.0 | 0.0 | 0.0 |
| 7z solid | 1 changed bit | 89.7 | 89.7 | 89.7 |
| 7z solid | 16 changed bits | 18.9 | 18.9 | 18.9 |
| 7z solid | 256 changed bits | 2.2 | 2.2 | 2.2 |
| 7z solid | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| 7z solid | Last 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| 7z not solid | None | 100.0 | 100.0 | 100.0 |
| 7z not solid | Last 1% missing | 0.0 | 0.0 | 0.0 |
| 7z not solid | Last 5% missing | 0.0 | 0.0 | 0.0 |
| 7z not solid | Last 20% missing | 0.0 | 0.0 | 0.0 |
| 7z not solid | 1 changed bit | 99.3 | 99.3 | 99.3 |
| 7z not solid | 16 changed bits | 93.8 | 93.8 | 93.8 |
| 7z not solid | 256 changed bits | 71.3 | 71.3 | 71.3 |
| 7z not solid | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| 7z not solid | Last 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| tar | None | 100.0 | 100.0 | 100.0 |
| tar | Last 1% missing | 96.0 | 96.0 | 96.0 |
| tar | Last 5% missing | 88.0 | 88.0 | 88.0 |
| tar | Last 20% missing | 82.0 | 82.0 | 82.0 |
| tar | 1 changed bit | 99.3 | 99.3 | 99.3 |
| tar | 16 changed bits | 86.9 | 86.9 | 86.9 |
| tar | 256 changed bits | 32.2 | 32.2 | 32.2 |
| tar | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| tar | Last 1 KB overwritten | 100.0 | 100.0 | 100.0 |
| tar.gz | None | 100.0 | 100.0 | 100.0 |
| tar.gz | Last 1% missing | 0.0 | 96.7 | 96.7 |
| tar.gz | Last 5% missing | 0.0 | 84.7 | 84.7 |
| tar.gz | Last 20% missing | 0.0 | 82.0 | 82.0 |
| tar.gz | 1 changed bit | 0.0 | 99.3 | 99.3 |
| tar.gz | 16 changed bits | 0.0 | 60.8 | 60.8 |
| tar.gz | 256 changed bits | 0.0 | 6.7 | 6.7 |
| tar.gz | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| tar.gz | Last 1 KB overwritten | 0.0 | 99.3 | 99.3 |
| tar.zst | None | 100.0 | 100.0 | 100.0 |
| tar.zst | Last 1% missing | 0.0 | 96.0 | 96.0 |
| tar.zst | Last 5% missing | 0.0 | 84.7 | 84.7 |
| tar.zst | Last 20% missing | 0.0 | 82.0 | 82.0 |
| tar.zst | 1 changed bit | 0.0 | 95.5 | 95.5 |
| tar.zst | 16 changed bits | 0.0 | 72.6 | 72.6 |
| tar.zst | 256 changed bits | 0.0 | 10.0 | 10.0 |
| tar.zst | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| tar.zst | Last 1 KB overwritten | 0.0 | 98.0 | 98.0 |
| zip in parts | None | 100.0 | 100.0 | 100.0 |
| zip in parts | First part missing | 0.0 | 0.0 | 19.3 |
| zip in parts | Middle part missing | 44.7 | 44.7 | 44.7 |
| zip in parts | Last part missing | 84.7 | 84.7 | 84.7 |
| 7z in parts | None | 100.0 | 100.0 | 100.0 |
| 7z in parts | First part missing | 0.0 | 0.0 | 0.0 |
| 7z in parts | Middle part missing | 0.0 | 0.0 | 0.0 |
| 7z in parts | Last part missing | 0.0 | 0.0 | 0.0 |

## Bytes that are right, in percent

| Archive | Damage | PituZip | PituZip Rescue | 7-Zip |
| --- | --- | --- | --- | --- |
| zip | None | 100.0 | 100.0 | 100.0 |
| zip | Last 1% missing | 99.2 | 99.2 | 99.2 |
| zip | Last 5% missing | 81.7 | 81.7 | 93.2 |
| zip | Last 20% missing | 79.5 | 79.5 | 80.1 |
| zip | 1 changed bit | 91.4 | 91.4 | 99.9 |
| zip | 16 changed bits | 46.8 | 46.8 | 99.3 |
| zip | 256 changed bits | 19.2 | 19.2 | 90.2 |
| zip | First 1 KB overwritten | 99.6 | 99.6 | 99.6 |
| zip | Last 1 KB overwritten | 100.0 | 100.0 | 100.0 |
| 7z solid | None | 100.0 | 100.0 | 100.0 |
| 7z solid | Last 1% missing | 0.0 | 0.0 | 0.0 |
| 7z solid | Last 5% missing | 0.0 | 0.0 | 0.0 |
| 7z solid | Last 20% missing | 0.0 | 0.0 | 0.0 |
| 7z solid | 1 changed bit | 82.5 | 82.5 | 90.6 |
| 7z solid | 16 changed bits | 9.8 | 9.8 | 21.2 |
| 7z solid | 256 changed bits | 0.5 | 0.5 | 0.6 |
| 7z solid | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| 7z solid | Last 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| 7z not solid | None | 100.0 | 100.0 | 100.0 |
| 7z not solid | Last 1% missing | 0.0 | 0.0 | 0.0 |
| 7z not solid | Last 5% missing | 0.0 | 0.0 | 0.0 |
| 7z not solid | Last 20% missing | 0.0 | 0.0 | 0.0 |
| 7z not solid | 1 changed bit | 92.9 | 92.9 | 99.9 |
| 7z not solid | 16 changed bits | 43.7 | 43.7 | 99.3 |
| 7z not solid | 256 changed bits | 21.1 | 21.1 | 90.0 |
| 7z not solid | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| 7z not solid | Last 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| tar | None | 100.0 | 100.0 | 100.0 |
| tar | Last 1% missing | 97.8 | 97.8 | 99.0 |
| tar | Last 5% missing | 94.7 | 94.7 | 95.0 |
| tar | Last 20% missing | 79.5 | 79.5 | 80.0 |
| tar | 1 changed bit | 99.9 | 99.9 | 99.9 |
| tar | 16 changed bits | 94.3 | 94.3 | 94.3 |
| tar | 256 changed bits | 52.5 | 52.5 | 52.5 |
| tar | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| tar | Last 1 KB overwritten | 100.0 | 100.0 | 100.0 |
| tar.gz | None | 100.0 | 100.0 | 100.0 |
| tar.gz | Last 1% missing | 0.0 | 99.0 | 99.0 |
| tar.gz | Last 5% missing | 0.0 | 81.7 | 93.2 |
| tar.gz | Last 20% missing | 0.0 | 79.5 | 80.1 |
| tar.gz | 1 changed bit | 0.0 | 99.9 | 99.9 |
| tar.gz | 16 changed bits | 0.0 | 65.8 | 65.9 |
| tar.gz | 256 changed bits | 0.0 | 11.6 | 11.7 |
| tar.gz | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| tar.gz | Last 1 KB overwritten | 0.0 | 99.9 | 99.9 |
| tar.zst | None | 100.0 | 100.0 | 100.0 |
| tar.zst | Last 1% missing | 0.0 | 97.8 | 98.6 |
| tar.zst | Last 5% missing | 0.0 | 81.7 | 93.2 |
| tar.zst | Last 20% missing | 0.0 | 79.5 | 80.1 |
| tar.zst | 1 changed bit | 0.0 | 96.1 | 96.1 |
| tar.zst | 16 changed bits | 0.0 | 78.1 | 78.2 |
| tar.zst | 256 changed bits | 0.0 | 16.3 | 16.4 |
| tar.zst | First 1 KB overwritten | 0.0 | 0.0 | 0.0 |
| tar.zst | Last 1 KB overwritten | 0.0 | 99.2 | 99.8 |
| zip in parts | None | 100.0 | 100.0 | 100.0 |
| zip in parts | First part missing | 0.0 | 0.0 | 15.9 |
| zip in parts | Middle part missing | 43.3 | 43.3 | 46.0 |
| zip in parts | Last part missing | 81.7 | 81.7 | 90.9 |
| 7z in parts | None | 100.0 | 100.0 | 100.0 |
| 7z in parts | First part missing | 0.0 | 0.0 | 0.0 |
| 7z in parts | Middle part missing | 0.0 | 0.0 | 0.0 |
| 7z in parts | Last part missing | 0.0 | 0.0 | 0.0 |

## Silent damage and loss

Files in all repeats together. Only rows that are not zero.

| Archive | Damage | Program | Wrong, and not named | Wrong, without any warning | Missing, without any warning | Whole, but under a damaged name |
| --- | --- | --- | --- | --- | --- | --- |
| zip | 256 changed bits | 7-Zip | 0 | 0 | 0 | 1 |
| zip | 256 changed bits | PituZip | 0 | 0 | 0 | 1 |
| zip | 256 changed bits | PituZip Rescue | 0 | 0 | 0 | 1 |
| tar | 1 changed bit | 7-Zip | 20 | 20 | 0 | 0 |
| tar | 1 changed bit | PituZip | 20 | 20 | 0 | 0 |
| tar | 1 changed bit | PituZip Rescue | 20 | 20 | 0 | 0 |
| tar | 16 changed bits | 7-Zip | 217 | 207 | 0 | 0 |
| tar | 16 changed bits | PituZip | 217 | 207 | 0 | 0 |
| tar | 16 changed bits | PituZip Rescue | 217 | 207 | 0 | 0 |
| tar | 256 changed bits | 7-Zip | 637 | 286 | 0 | 0 |
| tar | 256 changed bits | PituZip | 637 | 286 | 0 | 0 |
| tar | 256 changed bits | PituZip Rescue | 637 | 286 | 0 | 0 |
| tar.gz | 1 changed bit | 7-Zip | 20 | 0 | 0 | 0 |
| tar.gz | 1 changed bit | PituZip Rescue | 20 | 0 | 0 | 0 |
| tar.gz | 16 changed bits | 7-Zip | 127 | 0 | 0 | 0 |
| tar.gz | 16 changed bits | PituZip Rescue | 127 | 0 | 0 | 0 |
| tar.gz | 256 changed bits | 7-Zip | 102 | 0 | 0 | 0 |
| tar.gz | 256 changed bits | PituZip Rescue | 102 | 0 | 0 | 0 |
| tar.zst | 1 changed bit | 7-Zip | 21 | 0 | 0 | 0 |
| tar.zst | 1 changed bit | PituZip Rescue | 21 | 0 | 0 | 0 |
| tar.zst | 16 changed bits | 7-Zip | 164 | 0 | 0 | 0 |
| tar.zst | 16 changed bits | PituZip Rescue | 164 | 0 | 0 | 0 |
| tar.zst | 256 changed bits | 7-Zip | 165 | 0 | 0 | 0 |
| tar.zst | 256 changed bits | PituZip Rescue | 165 | 0 | 0 | 0 |

## Crashes and hangs

None.

## Archives

| File | Bytes | SHA-256 |
| --- | --- | --- |
| 7z in parts.7z.001 | 2000000 | `ebe48f513ec8081a9426e92864600d61a2bb937e5999eb717c461850979c2b7d` |
| 7z in parts.7z.002 | 2000000 | `47ce09e88a54a83054a24d74cf2109814a40f93c577db76cf3de256b05483968` |
| 7z in parts.7z.003 | 2000000 | `44ff4e3d1da0d9024dfebf9f155df68e46989a30ad6c9ae6c4c51e2590094795` |
| 7z in parts.7z.004 | 2000000 | `ce8fee9cca0569b87fb434c30948fbe6e599d61c729563a3c05efb839e6dd3eb` |
| 7z in parts.7z.005 | 2000000 | `8a9485b773158c88481c68326fd218b4b1387e3ef4a55cbf6b5e1b76388a931c` |
| 7z in parts.7z.006 | 2000000 | `f628746231f7b7bd2e3a950fda8ed4b09de570362751ba8286214c4fce2d56f6` |
| 7z in parts.7z.007 | 967999 | `f133ca639ecaa10070b2b7a3ecd628ca35fc3b518b7c47264d3d96d53de0ffdd` |
| 7z not solid.7z | 12976882 | `6ff2db34c0ab205367e87c8d6e743648e0688a6c5976934df7ecd660dda897a2` |
| 7z solid.7z | 12967999 | `58451e7305010540669a10c74d27e1ddc08690ded8cd862ffb61ff215e572e6a` |
| tar.tar | 16392192 | `08ea0d5f2262bf92b6b5680b5b24fc5ab2a73a273170427ae59366f780f88a9e` |
| tar.tar.gz | 13061630 | `4e2ef0d99fac5c22bbb94c9ec4c8b972667b632769ec5c06f5374ef1796b5062` |
| tar.tar.zst | 13116843 | `793007b33c5e255cb3ac53737b6bcced4040cec64a9a0137821f61cc3b2d8047` |
| zip in parts.zip.001 | 2000000 | `e26c0a4288ab6d5660bf50ecc72130fcbc8bb72a16e5691668a8c4449f265fb1` |
| zip in parts.zip.002 | 2000000 | `ec63ce639ca49055a16fafcc442b161ce084483968ac287cdf97216963b51350` |
| zip in parts.zip.003 | 2000000 | `cc3727af5790245304800961a177848562d47b19d736da2a0f1c49410f724c48` |
| zip in parts.zip.004 | 2000000 | `9ab94f69805d911a419cdea224e258a7118b90150c39884fcbe4fe8f59d16e8a` |
| zip in parts.zip.005 | 2000000 | `af499171d29694b864436e7914107261631f96a65b4468bb094503d61ccbc743` |
| zip in parts.zip.006 | 2000000 | `6e2c39aca5cc6fffe2271246fa8049aa295557a4f9c2f60558fbffbfb80200b5` |
| zip in parts.zip.007 | 1020444 | `428c0f3b897d69ac9b4b6f93b753f076b1d0eb8badf011c2159c665dc08e0419` |
| zip.zip | 13046499 | `7f3bda9c2ce7f969f6e7793a1b7cf4c69348e5cf188f064bf1fdd38882e8a49a` |
