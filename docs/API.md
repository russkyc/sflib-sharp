# Russkyc.Sflib.Sharp API Reference

If you want to get started with Russkyc.Sflib.Sharp, the basics are below. Every public type lives in the `Russkyc.Sflib.Sharp` namespace, targets `net10.0`, and keeps one type per file. Behavior quirks are in [DESIGN.md](DESIGN.md#choices-you-might-trip-over).

## Table of Contents

1. [Loading and Repairing](#loading-and-repairing)
2. [Reading a Font](#reading-a-font)
3. [Splitting a Font](#splitting-a-font)
4. [Models and Enums](#models-and-enums)
5. [Exceptions](#exceptions)

## Loading and Repairing

All load methods return a `SoundFont` and validate the whole font before returning.

```csharp
// File path: the font owns and disposes the handle
using SoundFont font = SoundFont.Load("input.sf2");

// Caller-owned buffer: zero copy, keep it valid until dispose
using SoundFont fromMemory = SoundFont.Load(bytes);

// Borrowed handle by default; pass ownsHandle: true to hand over ownership
using SoundFont fromHandle = SoundFont.Load(handle, ownsHandle: false);

// Readable and seekable stream from its current Position; disposes unless leaveOpen
using SoundFont fromStream = SoundFont.Load(stream, leaveOpen: true);

// Custom random-access source; the font disposes it
using SoundFont fromSource = SoundFont.Load(source);

// Repair trailing duplicate data (dry run by default)
RepairResult info = SoundFont.RepairFile("input.sf2");
RepairResult repaired = SoundFont.RepairFile("input.sf2", truncate: true);
```

### Async Wrappers

The engine is synchronous; these are thin `Task.Run` wrappers for consumer convenience. One thread-pool thread is used per call, and `SplitBatchAsync` still runs presets sequentially on one thread.

```csharp
Task<SoundFont> LoadAsync(string path, CancellationToken cancellationToken = default);
Task<SoundFont> LoadAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
Task<SoundFont> LoadAsync(SafeFileHandle handle, bool ownsHandle = false, CancellationToken cancellationToken = default);
Task<SoundFont> LoadAsync(Stream stream, bool leaveOpen = false, CancellationToken cancellationToken = default);
Task<SoundFont> LoadAsync(ISoundFontSource source, CancellationToken cancellationToken = default);
Task<RepairResult> RepairFileAsync(string path, bool truncate = false, CancellationToken cancellationToken = default);

Task<SplitStatistics> SplitToFileAsync(int presetIndex, string path, SplitOptions? options = null, CancellationToken cancellationToken = default);
Task<SplitStatistics> SplitToStreamAsync(int presetIndex, Stream destination, SplitOptions? options = null, CancellationToken cancellationToken = default);
Task<SplitMemoryResult> SplitToMemoryAsync(int presetIndex, SplitOptions? options = null, CancellationToken cancellationToken = default);
Task<IReadOnlyList<SplitItemResult>> SplitBatchAsync(SplitOptions options, CancellationToken cancellationToken = default);
```

Pass the same token to both the wrapper and the operation; cancellation before start returns a canceled task, and cancellation inside a split throws `OperationCanceledException` as usual. `EstimateSplitSize` stays synchronous because it does no I/O.

`ISoundFontSource` has two members:

```csharp
public interface ISoundFontSource : IDisposable
{
    long Length { get; }
    int Read(long offset, Span<byte> destination);
}
```

Return bytes read; a short read is only valid at the end of data. Throw on failure and the loader maps it to `SoundFontException` with `IoError`.

## Reading a Font

```csharp
// Basic info and counts (counts exclude terminal records)
SoundFontInfo info = font.Info;
int presets = font.PresetCount;
int instruments = font.InstrumentCount;
int samples = font.SampleCount;
int banks = font.BankCount;
int infoFields = font.InfoFieldCount;

// INFO fields in file order, skipping ifil and iver
SoundFontInfoField field = font.GetInfoField(0);

// Objects by index; bad indexes throw ArgumentOutOfRangeException
SoundFontPreset preset = font.GetPreset(0);
SoundFontInstrument instrument = font.GetInstrument(0);
SoundFontSample sample = font.GetSample(0);
SoundFontBank bank = font.GetBank(0);

// Zones, generators and modulators for a preset or instrument scope
SoundFontZone zone = font.GetZone(SoundFontScope.Preset, 0);
SoundFontGenerator gen = font.GetGenerator(SoundFontScope.Preset, zone.GenFirst);
SoundFontModulator mod = font.GetModulator(SoundFontScope.Preset, zone.ModFirst);

// Finders return null when nothing matches
int? byBank = font.FindPreset(0, 56);
int? byName = font.FindPresetByName("lead");

// Distinct sample rates reached by the preset, ascending
uint[] rates = font.GetPresetSampleRates(0);
```

| Member | What it returns |
|---|---|
| `GetInfoField(int)` | 4-char `Id` and trimmed `Value` from INFO |
| `GetPreset(int)` | Name, bank, program, zone range |
| `GetInstrument(int)` | Name and zone range |
| `GetSample(int)` | Name, word offsets (`End` inclusive), rate, pitch, correction, link, type |
| `GetBank(int)` | Bank number, first preset index, preset count |
| `GetZone(SoundFontScope, int)` | Gen and mod ranges; terminal bag excluded |
| `GetGenerator(SoundFontScope, int)` | Raw `Op`, `Lo`, `Hi`; ops 43/44 split low/high bytes; includes terminal zero record |
| `GetModulator(SoundFontScope, int)` | Raw `Dest`, `Src1`, `Src2`, `Trans`, `Amount`; includes terminal zero record |
| `FindPreset(uint bank, uint program)` | First preset matching bank/program, or null |
| `FindPresetByName(string name)` | First case-insensitive match, or null |
| `GetPresetSampleRates(int)` | Distinct ascending rates reachable through instruments |

## Splitting a Font

```csharp
// Exact output size without writing anything
ulong size = font.EstimateSplitSize(3, options);

// Split to file (partial file is deleted on failure or cancel)
SplitStatistics stats = font.SplitToFile(3, "out.sf2", options, cancellationToken);

// Split to a caller-owned stream; never seeks, flushes or disposes it
font.SplitToStream(3, output, options, cancellationToken);

// Split to memory; capped at 256 MiB before allocation
SplitMemoryResult memory = font.SplitToMemory(3, options, cancellationToken);

// Batch split; returns a complete per-preset result list
IReadOnlyList<SplitItemResult> results = font.SplitBatch(batchOptions, cancellationToken);
```

### SplitOptions

- **`DropSm24`**: omit the 24-bit `sm24` chunk. (default: `false`)
- **`InamMode`**: output INAM value: `PresetName`, `KeepSource`, or `Custom`. (default: `PresetName`)
- **`UseSourceBankProgram`**: copy the source bank/program instead of using `Bank`/`Program`. (default: `false`)
- **`Bank`**, **`Program`**: output bank and program. (default: `0`, `0`)
- **`OutputDirectory`**: batch output directory; must exist. (default: `null`)
- **`NameTemplate`**: batch filename template. (default: `null`, which means `{name}.sf2`)
- **`Metadata`**: `MetadataOverrides` for INFO fields. (default: `null`)
- **`Progress`**: `IProgress<SplitProgress>` callback. (default: `null`)
- **`StripNames`**: blank preset, instrument and sample names. (default: `false`)
- **`Resample`**, **`TargetSampleRate`**: downsample rates above the target; `0` keeps source rates. (default: `false`, `0`)
- **`To16Bit`**, **`Dither`**: convert `sm24` data to 16-bit with optional TPDF dither. (default: `false`, `false`)

## Models and Enums

```csharp
public readonly record struct SoundFontInfoField(string Id, string Value);

public sealed class SoundFontInfo
{
    public string? Name { get; init; }
    public string? SampleEngine { get; init; }
    public string? RomName { get; init; }
    public string? Product { get; init; }
    public string? Copyright { get; init; }
    public string? Engineer { get; init; }
    public string? Software { get; init; }
    public string? Comment { get; init; }
    public string? CreateDate { get; init; }
    public uint SfVersion { get; init; }
    public uint RomVersion { get; init; }
    public SoundFontWarnings Warnings { get; init; }
}

public readonly record struct SoundFontPreset(string Name, uint Bank, uint Program, int ZoneFirst, int ZoneCount);
public readonly record struct SoundFontInstrument(string Name, int ZoneFirst, int ZoneCount);
public readonly record struct SoundFontSample(string Name, uint Start, uint End, uint StartLoop, uint EndLoop,
    uint SampleRate, byte OriginalPitch, sbyte PitchCorrection, uint SampleLink, uint SampleType);
public readonly record struct SoundFontBank(uint Bank, int PresetFirst, int PresetCount);
public readonly record struct SoundFontZone(int GenFirst, int GenCount, int ModFirst, int ModCount);
public readonly record struct SoundFontGenerator(uint Op, uint Lo, uint Hi);
public readonly record struct SoundFontModulator(uint Dest, uint Src1, uint Src2, uint Trans, short Amount);
public readonly record struct RepairResult(RepairState State, ulong DeclaredEnd, ulong StoredSize);
public readonly record struct SplitStatistics(int KeptSamples, int KeptInstruments, ulong SampleBytes, SoundFontWarnings Warnings);
public readonly record struct SplitMemoryResult(byte[] Data, SplitStatistics Statistics);
public readonly record struct SplitProgress(int Done, int Total);
public readonly record struct SplitItemResult(int PresetIndex, SoundFontStatus Status, SoundFontWarnings Warnings,
    int KeptSamples, int KeptInstruments, string? Path, string? Error);

public sealed class MetadataOverrides
{
    public string? Copyright { get; init; }
    public string? Engineer { get; init; }
    public string? Software { get; init; }
    public string? Comment { get; init; }
    public string? Product { get; init; }
    public string? CreateDate { get; init; }
    public string? Name { get; init; }
    public string? SampleEngine { get; init; }
    public string? RomName { get; init; }
}
```

- **`SoundFontWarnings`**: `None=0`, `LinkCleared=1`, `DuplicateGenerator=2`, `MissingInfo=4`, `ReversedLoop=8`, `Resampled=16`, `TruncatedTo16Bit=32`, `TrailingData=64`.
- **`SoundFontScope`**: `Preset=0`, `Instrument=1`.
- **`InamMode`**: `PresetName=0`, `KeepSource=1`, `Custom=2`.
- **`RepairState`**: `Clean=0`, `Duplicate=1`, `Repaired=2`.
- **`SoundFontStatus`**: `Ok=0`, `InvalidArgument=-1`, `IoError=-2`, `OutOfMemory=-3`, `FormatError=-4`, `Truncated=-5`, `BadIndex=-6`, `Unsupported=-7`, `TooLarge=-8`, `RangeError=-9`, `Cancelled=-10`, `InternalError=-11`, `TrailingData=-12`.

`BadIndex`, `RangeError` and `OutOfMemory` are reserved slots and are not thrown by the public API. `InvalidArgument` and `Cancelled` appear on batch items.

## Exceptions

- Null argument: `ArgumentNullException`
- Bad index or scope: `ArgumentOutOfRangeException`
- Bad options, non-seekable stream, missing batch directory, custom INAM without a name: `ArgumentException`
- Use after dispose: `ObjectDisposedException`
- Domain failure (I/O, format, truncated, unsupported, too large, internal, trailing data): `SoundFontException` with `Status`
- Single split cancelled: `OperationCanceledException`
- Destination stream write failure: `SoundFontException` with `IoError`
- Memory split allocation failure: `OutOfMemoryException`

## Examples

```csharp
using Russkyc.Sflib.Sharp;

// Load the font
using SoundFont font = SoundFont.Load("input.sf2");

// Walk the zones of the first preset
SoundFontPreset preset = font.GetPreset(0);
for (int z = preset.ZoneFirst; z < preset.ZoneFirst + preset.ZoneCount; z++)
{
    SoundFontZone zone = font.GetZone(SoundFontScope.Preset, z);
    SoundFontGenerator gen = font.GetGenerator(SoundFontScope.Preset, zone.GenFirst);
    // gen.Op, gen.Lo, gen.Hi
}

// Split with custom metadata and 16-bit conversion
var options = new SplitOptions
{
    InamMode = InamMode.Custom,
    Metadata = new MetadataOverrides { Name = "Voice (16-bit)", Comment = "" },
    To16Bit = true,
    Dither = true,
};
SplitStatistics stats = font.SplitToFile(0, "out16.sf2", options);

// Batch split with cancellation
using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
var batch = new SplitOptions { OutputDirectory = "out", Progress = progress };
IReadOnlyList<SplitItemResult> results = font.SplitBatch(batch, cts.Token);
```
