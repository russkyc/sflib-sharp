# Russkyc.Sflib.Sharp

Pure managed C# library for reading, repairing and splitting SoundFont 2 (`.sf2`) files. It is the library behind Onstage's SoundFont import, split and repair workflow. One `net10.0` assembly, BCL only, no P/Invoke, no unsafe code, no reflection, and Native AOT ready.

## Installation

```bash
dotnet add package Russkyc.Sflib.Sharp
```

```csharp
using Russkyc.Sflib.Sharp;
```

## Quick Example

```csharp
// Load from a path. Only INFO and pdta tables are read here.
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

## Features

- Reads INFO fields, banks, presets, instruments, zones, generators, modulators and sample headers
- Splits one preset to a file, stream or memory buffer, or every preset in a batch
- Drops or converts 24-bit `sm24` data, resamples, converts 24-bit to 16-bit with optional TPDF dither, overrides metadata and strips names
- Repairs files with duplicate trailing data (dry run by default, only truncates exact copies)
- Loads only INFO and `pdta` tables; streams PCM in 64 KiB chunks with bounded memory
- Native AOT and Android ready, including borrowed `SafeFileHandle` and `ParcelFileDescriptor` loading
- Core stays synchronous; thin `Task.Run` `*Async` wrappers are available for async call sites

## Splitting Options

```csharp
var options = new SplitOptions
{
    DropSm24 = true,
    InamMode = InamMode.Custom,
    Metadata = new MetadataOverrides
    {
        Name = "Voice (16-bit)",
        Comment = "",
    },
    To16Bit = true,
    Dither = true,
};

SplitStatistics stats = font.SplitToFile(0, "out16.sf2", options);
```

- `null` metadata keeps the source value, `""` removes it, text replaces it. `IFIL` and `IVER` never change.
- `EstimateSplitSize` returns the exact output size using the same plan as the writer.
- Batch splitting returns a complete `SplitItemResult` list; per-preset failures and cancellation never throw.

## Documentation

Full documentation lives in the repository:

- [README](https://github.com/russkyc/sflib-sharp#readme)
- [API Reference](https://github.com/russkyc/sflib-sharp/blob/main/docs/API.md)
- [Android Guide](https://github.com/russkyc/sflib-sharp/blob/main/docs/ANDROID.md)
- [SoundFont 2 Format Notes](https://github.com/russkyc/sflib-sharp/blob/main/docs/FORMAT.md)
- [Design Notes](https://github.com/russkyc/sflib-sharp/blob/main/docs/DESIGN.md)
- [Performance Notes](https://github.com/russkyc/sflib-sharp/blob/main/docs/PERFORMANCE.md)

## License

MIT
