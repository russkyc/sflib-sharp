<h2 align="center">Russkyc.Sflib.Sharp - SoundFont 2 reading, repair and splitting for .NET</h2>

<p align="center">
    <img src="https://img.shields.io/nuget/v/Russkyc.Sflib.Sharp?color=1f72de" alt="NuGet">
    <img src="https://img.shields.io/badge/-.NET%2010.0-blueviolet?color=1f72de&label=NET" alt=".NET 10">
    <img src="https://img.shields.io/github/license/russkyc/sflib-sharp" alt="License">
    <img src="https://img.shields.io/github/issues/russkyc/sflib-sharp" alt="Issues">
</p>

Russkyc.Sflib.Sharp is a pure managed C# library for reading, repairing and splitting SoundFont 2 (`.sf2`) files. It is the library behind Onstage's SoundFont import, split and repair workflow. You get a single `net10.0` assembly with no native dependencies, no reflection or unsafe code, and first-class Native AOT support on desktop and Android.

> [!NOTE]
> Only INFO and `pdta` tables stay in memory. Sample PCM is read only when a split needs it, in 64 KiB chunks, so even a 1.7 GB font loads in under a millisecond and splits with flat memory use.

## Table of Contents

1. [Installation](#installation)
2. [Quick Start](#quick-start)
3. [Loading a Font](#loading-a-font)
4. [Reading Font Data](#reading-font-data)
5. [Splitting a Font](#splitting-a-font)
6. [Metadata and Names](#metadata-and-names)
7. [Batch Splitting](#batch-splitting)
8. [Async Wrappers](#async-wrappers)
9. [Repairing Doubled Files](#repairing-doubled-files)
10. [Progress and Cancellation](#progress-and-cancellation)
11. [Errors and Warnings](#errors-and-warnings)
12. [Android](#android)
13. [Performance](#performance)
14. [Documentation](#documentation)

## Installation

Install from NuGet using the .NET CLI or your package manager:

```bash
dotnet add package Russkyc.Sflib.Sharp
```

Then add the namespace:

```csharp
using Russkyc.Sflib.Sharp;
```

## Quick Start

```csharp
using Russkyc.Sflib.Sharp;

// Load a font from a path. Only INFO and pdta tables are read here.
using SoundFont font = SoundFont.Load("input.sf2");

// Print every preset in the font
for (int i = 0; i < font.PresetCount; i++)
{
    SoundFontPreset preset = font.GetPreset(i);
    Console.WriteLine($"{preset.Bank}:{preset.Program} {preset.Name}");
}

// Split preset 3 into its own standalone file
SplitStatistics stats = font.SplitToFile(3, "preset3.sf2");
Console.WriteLine($"{stats.KeptSamples} samples, {stats.SampleBytes} PCM bytes");
```

## Loading a Font

There are five ways to open a font, and the font handle owns the input according to the overload you pick:

```csharp
// File path. The font opens and disposes the handle.
using SoundFont font = SoundFont.Load("input.sf2");

// Caller-owned buffer. Never copied; keep it alive and unchanged until dispose.
byte[] bytes = File.ReadAllBytes("input.sf2");
using SoundFont fromMemory = SoundFont.Load(bytes);

// Borrowed OS handle (for example an Android ParcelFileDescriptor fd).
using var handle = new SafeFileHandle((nint)fd, ownsHandle: false);
using SoundFont fromHandle = SoundFont.Load(handle, ownsHandle: false);

// Seekable, readable stream from its current Position. Disposed with the font unless leaveOpen is true.
using Stream stream = File.OpenRead("input.sf2");
using SoundFont fromStream = SoundFont.Load(stream, leaveOpen: true);

// Custom random-access source. Owned and disposed by the font.
using SoundFont fromSource = SoundFont.Load(mySource);
```

- **`Load(string path)`** opens a read-only file handle owned by the font.
- **`Load(ReadOnlyMemory<byte> data)`** uses the buffer directly, with no copy.
- **`Load(SafeFileHandle handle, bool ownsHandle = false)`** borrows by default.
- **`Load(Stream stream, bool leaveOpen = false)`** needs `CanRead` and `CanSeek`; non-seekable streams are rejected instead of silently buffered.
- **`Load(ISoundFontSource source)`** adopts your source and disposes it when the font is disposed.

Load failures throw `SoundFontException` with a `Status` property. Input is limited to 2 GiB − 1 bytes (`TooLarge`), the same on every platform. Bytes after the declared RIFF end still load, with the `TrailingData` warning; the first copy is used.

> [!NOTE]
> Owned inputs (owned handle, non-`leaveOpen` stream, custom source) are disposed even when loading fails. Borrowed handles and `leaveOpen` streams stay open.

## Reading Font Data

```csharp
// Standard INFO fields and the format versions
SoundFontInfo info = font.Info;
Console.WriteLine($"{info.Name} (format {info.SfVersion >> 8}.{info.SfVersion & 0xFF})");
Console.WriteLine($"Warnings: {info.Warnings}");

// Raw INFO fields in file order, skipping ifil and iver
for (int i = 0; i < font.InfoFieldCount; i++)
{
    SoundFontInfoField field = font.GetInfoField(i);
    Console.WriteLine($"{field.Id} = {field.Value}");
}

// Banks, presets, instruments and samples
SoundFontBank bank = font.GetBank(0);
SoundFontPreset preset = font.GetPreset(0);
SoundFontInstrument instrument = font.GetInstrument(0);
SoundFontSample sample = font.GetSample(0);

// Zones, generators and modulators for a preset or instrument
SoundFontZone zone = font.GetZone(SoundFontScope.Preset, 0);
SoundFontGenerator gen = font.GetGenerator(SoundFontScope.Preset, zone.GenFirst);
SoundFontModulator mod = font.GetModulator(SoundFontScope.Preset, zone.ModFirst);

// Find by bank/program or by name; returns null when nothing matches
int? index = font.FindPreset(bank: 0, program: 56);
int? named = font.FindPresetByName("lead");

// Distinct sample rates the preset reaches through its instruments, ascending
uint[] rates = font.GetPresetSampleRates(0);
```

A few things worth remembering:

- Counts exclude terminal records (`EOP`, `EOI`, `EOS`).
- Sample `End` is inclusive: a sample has `End - Start + 1` words, and start/loop fields are word offsets into `smpl`.
- Generator 41 in a preset zone points to an instrument; generator 53 in an instrument zone points to a sample. A zone without one is a global zone.
- For range generators (ops 43 and 44), `Lo` and `Hi` are the raw low and high bytes; for everything else `Lo` is the amount and `Hi` is 0.
- `GetZone` excludes the terminal bag, while `GetGenerator` and `GetModulator` include the terminal zero record when present.
- Out-of-range indices throw `ArgumentOutOfRangeException`. Finder methods return `int?` instead.

## Splitting a Font

A split writes one preset as a standalone `.sf2` containing only the instruments and samples that preset reaches, renumbered from zero. Stereo pairs, shared content and global zones are handled for you.

```csharp
// Options are optional; all defaults are used when omitted
var options = new SplitOptions
{
    DropSm24 = true,
};

// Get the exact output size first if you want to check storage
ulong size = font.EstimateSplitSize(3, options);

// Write to a file, stream or memory buffer
SplitStatistics stats = font.SplitToFile(3, "out.sf2", options);

using Stream output = File.Create("streamed.sf2");
font.SplitToStream(3, output, options);           // never seeks or disposes your stream

SplitMemoryResult memory = font.SplitToMemory(3, options); // capped at 256 MiB
ReadOnlySpan<byte> fileBytes = memory.Data;
```

What the output keeps:

- The preset itself, written as bank 0 / program 0 by default.
- Only the reachable instruments and samples, in ascending source order, renumbered from zero.
- Stereo sample links remapped to the new indices; invalid links are cleared with a warning.
- Generators and modulators in source order; only instrument and sample references change.
- Exact PCM with the 46-word zero pad per sample, plus `sm24` unless dropped or converted.
- SF3/Ogg samples load fine but fail a split with `Unsupported`, naming the preset and sample.

### Split Options

- **`DropSm24`**: omit the 24-bit `sm24` chunk. (default: `false`)
- **`InamMode`**: output INAM mode - `PresetName`, `KeepSource`, or `Custom`. (default: `PresetName`)
- **`UseSourceBankProgram`**: keep the source preset's bank and program instead of using `Bank`/`Program`. (default: `false`)
- **`Bank`**, **`Program`**: output preset numbers when `UseSourceBankProgram` is false. (default: `0`, `0`)
- **`StripNames`**: blank preset, instrument and sample names in the output. (default: `false`)
- **`Resample`**, **`TargetSampleRate`**: downsample samples whose rate is above the target. `0` keeps source rates. (default: `false`, `0`)
- **`To16Bit`**, **`Dither`**: convert 24-bit `sm24` data to 16-bit, optionally with TPDF dither. (default: `false`, `false`)
- **`Metadata`**: `MetadataOverrides` for INFO fields; `null` keeps, `""` removes, text replaces. (default: `null`)
- **`Progress`**: `IProgress<SplitProgress>` callback. (default: `null`)
- **`OutputDirectory`**, **`NameTemplate`**: batch splitting only. (default: `null`, `null`)

### Resampling and 16-bit Conversion

Resampling uses a fixed 64-phase, 48-tap Kaiser (beta 9) windowed-sinc filter with cutoff `0.945 * min(in, out) / in`. It runs only when `Resample` is true and the source rate is above `TargetSampleRate`; it never upsamples. Output word count is `ceil(inWords * outRate / inRate)` with a minimum of one, and loop points scale with integer rounding.

`To16Bit` only does something when the source actually has `sm24` data. `Dither` applies deterministic xorshift32 TPDF noise and also affects resampled 16-bit output. Warnings `Resampled` and `TruncatedTo16Bit` are set when at least one sample changed.

### Metadata and Names

`MetadataOverrides` lets you change INFO fields on every split:

```csharp
var options = new SplitOptions
{
    InamMode = InamMode.Custom,
    Metadata = new MetadataOverrides
    {
        Name = "Voice (16-bit)",             // used for INAM in Custom mode
        Copyright = "(c) 2026 Example",      // replace
        Comment = "",                        // remove
        // other fields left null: keep source values
    },
    To16Bit = true,
    Dither = true,
};
```

- **`Copyright`** (ICOP), **`Engineer`** (IENG), **`Software`** (ISFT), **`Comment`** (ICMT), **`Product`** (IPRD), **`CreateDate`** (ICRD), **`SampleEngine`** (ISNG), **`RomName`** (IROM), and **`Name`** (INAM, custom mode only).
- `null` keeps the source value, `""` removes the field, anything else replaces it. Missing fields are appended.
- `IFIL` and `IVER` describe the file format and are never changed.
- `InamMode.PresetName` uses the preset's name, `KeepSource` keeps the source INAM, and `Custom` uses `Metadata.Name`. A custom mode without a name throws `ArgumentException`; an empty name simply omits INAM.
- `StripNames` blanks object names and omits the default INAM, but `KeepSource` and `Custom` still write their explicit INAM.

## Batch Splitting

Split every preset in one call and get a complete result list:

```csharp
var options = new SplitOptions
{
    OutputDirectory = "out",                     // must already exist
    NameTemplate = "{bank}-{prog}-{name}.sf2",   // default is "{name}.sf2"
};

IReadOnlyList<SplitItemResult> results = font.SplitBatch(options);
foreach (SplitItemResult result in results)
{
    if (result.Status == SoundFontStatus.Ok)
        Console.WriteLine($"{result.PresetIndex} -> {result.Path}");
    else
        Console.WriteLine($"{result.PresetIndex} failed: {result.Status} {result.Error}");
}
```

Supported placeholders are `{bank}` and `{prog}` (output values), `{name}` (cleaned preset name), and `{idx}` (source preset index). Placeholders are case-sensitive and unknown braces stay as written.

The `{name}` cleanup keeps filenames safe on every platform: forbidden and control characters become spaces, runs of spaces collapse, leading/trailing spaces and dots are trimmed, words split at case changes (`PadVoiceOne` becomes `Pad Voice One`, `ABCVoice` becomes `ABC Voice`, `eDrum` becomes `E Drum`), first letters are capitalized, UTF-8 is cut at 100 bytes, reserved Windows device names get `_`, and an empty result becomes `preset`.

Duplicate names are resolved automatically: the first preset keeps the name, later ones get `-2`, `-3`, and so on before the extension. A failed preset records its status and error and deletes its partial file; the batch continues. Per-preset failures and cancellation never throw - inspect each `SplitItemResult`.

## Async Wrappers

The core is synchronous, and that does not change. The `*Async` methods are thin `Task.Run` wrappers so consumer code can avoid boilerplate when it already works with `async`/`await`:

```csharp
using SoundFont font = await SoundFont.LoadAsync("input.sf2", cancellationToken);
SplitStatistics stats = await font.SplitToFileAsync(0, "out.sf2", options, cancellationToken);
IReadOnlyList<SplitItemResult> results = await font.SplitBatchAsync(batchOptions, cancellationToken);
```

- Available on load overloads, `RepairFileAsync`, `SplitToFileAsync`, `SplitToStreamAsync`, `SplitToMemoryAsync` and `SplitBatchAsync`.
- Each call uses one thread-pool thread for its duration. `SplitBatchAsync` still runs presets sequentially on one thread, so it does not multiply worker threads per preset.
- Pass your `CancellationToken`; it cancels before work starts and is checked inside splits as usual. `Progress` callbacks from `Progress<T>` created on a UI thread marshal back automatically.
- The async wrapper does not make a `SoundFont` thread-safe. Run one operation per font at a time.
- If you start many splits at once, serialize them behind one background worker or `SemaphoreSlim(1, 1)`.

## Repairing Doubled Files

Some tools append a second copy of the whole file instead of overwriting it. Such files still load with the `TrailingData` warning, using the first copy. To clean them up:

```csharp
// Dry run by default: validates the whole font and inspects trailing data
RepairResult inspect = SoundFont.RepairFile("input.sf2");
if (inspect.State == RepairState.Duplicate)
{
    // Truncate only when the extra bytes are an exact second copy
    RepairResult repaired = SoundFont.RepairFile("input.sf2", truncate: true);
    // repaired.State == RepairState.Repaired; StoredSize is the pre-truncation size
}
```

States are `Clean` (nothing written, even with `truncate: true`), `Duplicate` (dry run), and `Repaired`. If the trailing bytes are not an exact second copy, `RepairFile` throws `SoundFontException` with `TrailingData` and leaves the file untouched. Repair is path-only.

## Progress and Cancellation

```csharp
var options = new SplitOptions
{
    Progress = new Progress<SplitProgress>(p => Console.WriteLine($"{p.Done}/{p.Total}")),
};

using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
SplitStatistics stats = font.SplitToFile(0, "preset0.sf2", options, cts.Token);
```

- Single splits report `Done` 0-1000 of `Total` 1000 about every 16 MiB of PCM, with a final `1000/1000` report if the last threshold was not hit.
- Batches report after each preset with `Done` = presets finished and `Total` = preset count.
- A cancelled single split throws `OperationCanceledException` and deletes its partial file. `SplitToStream` leaves your stream alone.
- A cancelled batch deletes the current partial file, marks the current and remaining items `Cancelled` with a null path, keeps finished files, and returns the list without throwing.

## Errors and Warnings

Domain failures throw `SoundFontException` carrying a `SoundFontStatus`:

- **`IoError`**: open, read, write, seek, truncate or close failure.
- **`FormatError`**: not a valid SoundFont: bad fourcc, table size, terminal record or bounds.
- **`Truncated`**: a chunk or file is shorter than declared.
- **`Unsupported`**: unsupported feature (SF3/Ogg sample in a split, unsupported `ifil` major).
- **`TooLarge`**: input or output over 2 GiB − 1, or memory split over 256 MiB.
- **`InternalError`**: unexpected internal inconsistency; please report it.
- **`TrailingData`**: repair found trailing bytes that are not an exact second copy.
- **`InvalidArgument`**, **`Cancelled`**, **`Ok`**: used on batch result items.

Bad arguments throw the usual .NET exceptions instead: `ArgumentNullException`, `ArgumentOutOfRangeException` (index or scope), `ArgumentException` (non-seekable stream, invalid `InamMode`, missing batch directory, custom INAM without a name), and `ObjectDisposedException` after dispose.

Warnings are flags and never fatal. They appear on `Info.Warnings` and on `SplitStatistics.Warnings`:

- **`MissingInfo`**: INAM or ISNG is absent.
- **`DuplicateGenerator`**: a zone sets the same generator twice; both are kept.
- **`ReversedLoop`**: `StartLoop > EndLoop`; values are kept.
- **`LinkCleared`**: a stereo link pointed outside the sample list; cleared in split output.
- **`Resampled`**: one or more samples were resampled.
- **`TruncatedTo16Bit`**: one or more 24-bit samples were converted to 16-bit.
- **`TrailingData`**: bytes follow the declared RIFF end; the first copy is used.

Split statistics start with the source font's load warnings, so a split can carry a warning triggered elsewhere in the font. More quirks and choices are in [docs/DESIGN.md](docs/DESIGN.md#choices-you-might-trip-over).

## Android

Russkyc.Sflib.Sharp works on Android from the same `net10.0` package. Borrow a `ParcelFileDescriptor` fd as a `SafeFileHandle`, or stage non-seekable content streams to a cache file:

```csharp
// Borrow the descriptor from a document picker. Keep pfd alive until the font is disposed.
using ParcelFileDescriptor pfd = resolver.OpenFileDescriptor(uri, "r")!;
using var handle = new SafeFileHandle((nint)pfd.Fd, ownsHandle: false);
using var font = SoundFont.Load(handle, ownsHandle: false);

// Writable content stream; non-seekable is fine
using Stream output = resolver.OpenOutputStream(outUri)!;
font.SplitToStream(0, output);
```

The Android smoke app is published as Native AOT arm64 and was verified on an Infinix X1103 tablet (Android 16/API 36): 40 checks passed, and four real fonts from 30 MB to 1.6 GB loaded in 0.28-1.33 ms and split at 372-577 MB/s with verify passed. See [docs/ANDROID.md](docs/ANDROID.md) for SAF patterns, stream staging, AOT commands and headless benchmark notes.

## Performance

Measured on .NET 10 Native AOT (Windows x64, Release, warm runs):

| Workload | Result |
|---|---|
| Synthetic 291 MB font load (PCM not read) | 2.2-2.3 ms |
| Synthetic 2.3 MB split | 3.0-6.1 ms |
| Real fonts 0.7 MB-1.7 GB load | 0.15-0.47 ms |
| Real splits 0.7-487 MB | 421-965 MB/s |
| Android tablet real splits | 372-577 MB/s |

Load time stays flat across font sizes because PCM is not read at load. Split memory stays flat because PCM streams through pooled 64 KiB buffers. Native AOT is the recommended deployment; cold JIT adds first-call compile time. Full numbers and methods are in [docs/PERFORMANCE.md](docs/PERFORMANCE.md).

## Documentation

- [API Reference](docs/API.md)
- [Android Guide](docs/ANDROID.md)
- [SoundFont 2 Format Notes](docs/FORMAT.md)
- [Design Notes](docs/DESIGN.md)
- [Performance Notes](docs/PERFORMANCE.md)
- [SoundFont 2.01 Specification (PDF)](docs/SFSPEC21.PDF)

## License

MIT
