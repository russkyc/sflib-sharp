# Performance Notes

These are measured numbers from this machine and one tablet, not an SLA. Native AOT is the deployment we recommend - a cold managed JIT process pays first-call compilation cost, which you can see in the table below.

The design is what makes it fast: load only touches INFO and `pdta` tables, PCM streams in 64 KiB chunks through pooled buffers, tables stay as raw bytes, and a split does almost no allocation after planning.

## Desktop

Windows x64, .NET 10 Native AOT, Release, warm runs:

| Workload | Result |
|---|---|
| 291 MB synthetic font load (PCM not read) | 2.2-2.3 ms |
| 2.3 MB synthetic preset split | 3.0-6.1 ms |
| Real fonts 0.7 MB-1.7 GB load | 0.15-0.47 ms |
| Real split, 0.7 MB output | 421 MB/s |
| Real split, 1.6 MB output | 620 MB/s |
| Real split, 142 MB output | 884 MB/s |
| Real split, 277 MB output | 965 MB/s |
| Real split, 487 MB output | 940 MB/s |

A cold JIT run of the synthetic benchmark showed about 41 ms for load and 52 ms for split on first calls. Native AOT starts compiled; managed JIT warms up after those first calls.

## Android Tablet

Infinix X1103, Android 16 (API 36), arm64-v8a. The Native AOT APK contains native `libRusskyc.Sflib.Sharp.AndroidSmoke.so` and no managed assemblies. Real fonts were stored in app external files storage and output went to app-private storage.

- **Method:** load averaged over 10 runs, split averaged over 3 `SplitToFile` runs per font. Each split checked `estimate == file length` and reparsed with `PresetCount == 1`.
- **Smoke checks:** 40 checks, 0 failures.

| Font | Size | Output PCM | Load | Split | Throughput |
|---|---:|---:|---:|---:|---:|
| Font A | 30.3 MB | 14.6 MB | 0.28 ms | 39.3 ms | 372 MB/s |
| Font B | 211.9 MB | 19.5 MB | 0.33 ms | 33.8 ms | 577 MB/s |
| Font C | 895.7 MB | 237.7 MB | 1.33 ms | 458.0 ms | 519 MB/s |
| Font D | 1607.8 MB | 277.0 MB | 0.41 ms | 681.7 ms | 406 MB/s |

These came from one run; storage speed and thermal state will move them. Load stays around a millisecond because PCM is not read during load, and split rate follows storage while memory stays flat.

## Memory

- **Resident:** raw INFO values and the nine `pdta` tables.
- **Scratch:** two 64 KiB buffers, two 8 KiB bitsets, remap arrays and small output table buffers. Resampling uses bounded pooled buffers.
- **Caps:** `SplitToMemory` refuses outputs over 256 MiB before allocating. Pooled buffers return on success, error and cancellation.

## What We Deliberately Did Not Optimize

- Table builders use a simple growable byte list. Tables are small next to PCM; readable planning code was worth more than shaving microseconds.
- The resampler copies input floats into its history buffer one at a time. Resampling is optional and the 48-tap multiply-add loop dominates anyway.
- No memory-mapped files. Mapping does not help Android content descriptors or custom sources, and positional 64 KiB reads already reach around 1 GB/s from the file cache.
- Batch splitting is sequential: one output file open at a time keeps cancellation and cleanup simple and avoids storage contention on phones.
- Core stays synchronous. The `*Async` methods are thin `Task.Run` wrappers to cut consumer boilerplate; `SplitBatchAsync` still uses one worker thread for the whole sequential batch.

## Reproducing

```bash
dotnet publish benchmarks/Russkyc.Sflib.Sharp.Benchmarks -c Release -r win-x64 -p:PublishAot=true
./benchmarks/Russkyc.Sflib.Sharp.Benchmarks/bin/Release/net10.0/win-x64/publish/Russkyc.Sflib.Sharp.Benchmarks.exe
```

If Native AOT publish cannot find `vswhere.exe` on Windows, add `C:\Program Files (x86)\Microsoft Visual Studio\Installer` to `PATH` for the command. Real-font measurements used a local read-only font library with temporary outputs deleted afterward.
