# Damage benchmark

Measures how much of a damaged archive comes out again, and if a program ever calls something damaged whole. It compares extracting
and Rescue in PituZip with 7-Zip. The results are in [specs/damage-benchmark.md](../../specs/damage-benchmark.md).

It makes the same files and archives each time, damages copies of them in fixed ways, and runs both programs on the command line.
Only the files they leave, their messages and their exit codes count. Every file is compared with the original.

## Run it

`7zz` is the command line program of 7-Zip. Use the same version as the library in PituZip. The work folder must be empty or new. It
takes about a minute, and 400 MB of free space.

```sh
dotnet build -c Release src/PituZip.App
dotnet run -c Release --project prototypes/DamageBenchmark -- src/PituZip.App/bin/Release/net10.0/PituZip.App.dll 7zz <work folder> [repeats]
```

Random damage is repeated 20 times, or as often as you say. The work folder then has `results.md` with the tables, and `runs.csv`
with every single run.

## Not done

- WinRAR, and rar archives
- Passwords, and archives inside others
