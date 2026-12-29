# Design

How Russkyc.Sflib.Sharp is put together. If you just want to use it, start with the [README](../README.md) or [API.md](API.md); this is the view from inside.

## Where things live

| File | What it does |
|---|---|
| `SoundFont.cs` | The public facade: load, read, split, repair, dispose |
| `FontLoader.cs`, `FontData.cs`, `TextDecode.cs` | Walks RIFF, loads INFO and `pdta`, validates, builds banks; keeps tables as raw `byte[]` |
| `MemorySource`, `HandleSource`, `StreamSource` | Input adapters behind `ISoundFontSource` |
| `PlanBuilder.cs`, `SplitPlan.cs`, `SampleRange.cs` | Options, closure, INFO/table/sample bytes, exact sizes |
| `PlanWriter.cs`, `BufferedWriter`, `StreamSink`, `MemorySink` | Streams the planned output: headers, tables, PCM/`sm24`, progress, cancellation |
| `Resampler.cs` | 64×48 Kaiser windowed-sinc, quantizers, xorshift TPDF |
| `Splitter.cs`, `FileNaming.cs` | Estimate, file/stream/memory/batch splits, filename cleanup and collisions |

## Loading a font

Loading is cheap on purpose. We read INFO and the nine `pdta` tables, then stop - sample PCM is only touched when a split actually needs it. That is why loading a 1 MB font and a 1.7 GB font both finish in well under a millisecond.

Tables and INFO values stay as the little-endian bytes we got from the file. Integers are read with `BinaryPrimitives` over explicit spans, so there is no struct casting and no per-record objects. Accessors decode a name or a generator when you ask for it, which means a 30,000-sample font costs bytes on disk instead of 30,000 objects on the heap.

Validation is strict where a bad value could make us read out of bounds - chunk sizes, bag ranges, sample and loop offsets, generator ids - and lenient where real players are lenient. Missing INAM/ISNG, reversed loops, duplicate generators, bad stereo links and trailing bytes still load, keep their values, and set warning bits. The exact rules are in [FORMAT.md](FORMAT.md#load-rules).

## Planning a split

A split is planned once in `PlanBuilder.Build`. `EstimateSplitSize`, `SplitToFile`/`Stream`/`Memory` and every batch item all use that same plan, so the estimate cannot drift from what gets written.

1. **Validate options first.** Enum values, custom INAM needing `Metadata.Name`, and batch needing `OutputDirectory` are checked before anything is planned.
2. **Find what the preset reaches.** Two rented 65,536-bit bitsets handle the closure: preset zones add gen-41 instrument ids, those instruments add gen-53 sample ids to a queue, and stereo samples enqueue their valid link partners (bad links get flagged). A queued SF3 sample fails the split with the preset and sample names in the error.
3. **Renumber in source order.** Used instruments and samples are emitted in ascending source index order, renumbered from zero. Zones, generators and modulators keep their source order and copy through; only gen 41 and 53 values change.
4. **Rebuild INFO.** Fields are copied from the raw records with our NUL and even-padding rules; `IFIL` and `IVER` never change. Metadata overrides are keep (`null`), remove (`""`) or replace.
5. **Describe each sample.** Every kept sample becomes a `SampleRange` with its source offsets, word counts, rates and flags. Resample output sizes, scaled loops, 16-bit conversion and the 46-word pad are decided here, and the odd-word padding keeps `smpl` and `sm24` aligned.

## Writing the output

The writer streams to a sink - file/stream or a pre-sized memory buffer - through a rented 64 KiB buffer. The chunk order is fixed: RIFF header, INFO, `sdta`/`smpl`, optional `sm24`, `pdta`.

PCM is copied or converted in 64 KiB chunks and padding comes from a static zero block. Progress fires every 16 MiB for a single split, or after each preset for a batch; cancellation is checked per chunk. When everything is written, the writer checks that the bytes written match the planned size, so a size bug shows up as an `InternalError` instead of a quietly broken file.

## Resampling and conversion

We keep the filter fixed rather than exposing options: 64 phases, 48 taps, Kaiser beta 9, cutoff `0.945 * min(in, out) / in`, double accumulation, integer loop scaling, half-away-from-zero quantization, and deterministic xorshift32 TPDF dither.

When 24-bit output is kept, the `smpl` pass writes the top 16 bits of each quantized value and the later `sm24` pass writes the low byte from the same resampled value. Buffers come from `ArrayPool` and go back in `finally`, including on cancellation.

## Batch, names and repair

Batch plans and writes each preset on its own. A failure becomes a `SplitItemResult` and the batch keeps going; cancellation removes the current partial file, marks the current and remaining items `Cancelled`, keeps finished files, and returns the list.

Filenames are sanitized on the raw 20-byte name, expanded from `{bank}`, `{prog}`, `{name}`, `{idx}`, then deduplicated with `-2`, `-3` before the extension.

Repair validates the whole font, compares the two copies in 64 KiB chunks, and does nothing unless they match exactly. `Clean` files are never rewritten, and truncation only happens after the comparison, followed by reopening and revalidating the file.

## Choices you might trip over

These are intentional. They are written down so nobody "fixes" them by accident.

- **Bank 0, program 0 by default.** A split file should play as its only preset; set `UseSourceBankProgram` or `Bank`/`Program` to change it. Legacy `library`/`genre`/`morphology` phdr fields copy through untouched.
- **Warn, don't fail.** Missing INAM/ISNG, reversed loops, duplicate generators, bad stereo links and trailing bytes are warnings, not errors. A size-mismatched `sm24` is ignored silently. Split statistics inherit the source font's load warnings, even ones from unrelated presets.
- **Loose loop checks.** Loops only need to be inside `smpl` with `startLoop >= start`; a loop past the sample `End` is allowed, and reversed loops keep their values.
- **`StripNames` never overrides an explicit INAM.** It blanks preset/instrument/sample names and drops the default INAM; `KeepSource` and `Custom` still write theirs. An empty custom name omits INAM, only a null name throws.
- **Names copy as bytes.** Raw 20-byte name fields survive a split; public strings decode UTF-8 best-effort. Filename cleanup applies to filenames only.
- **Conversion flags need a reason.** `To16Bit` only does anything when `sm24` exists; `Dither` also affects resampled 16-bit output. `Resample` only downsamples, never upsamples.
- **Batch reports, never throws** for preset failures or cancellation. Cancelling after the last preset leaves finished items `Ok`. `OutputDirectory` must exist and only one output file is open at a time.
- **Getters throw, finders return null.** `Get*` throws `ArgumentOutOfRangeException`; `FindPreset*` returns `int?`. `GetZone` excludes the terminal bag, while `GetGenerator` and `GetModulator` include the terminal zero record. Some `SoundFontStatus` values are reserved and never thrown.
- **Ownership on failure.** Owned handles, streams and sources are disposed even if loading fails; borrowed handles and `leaveOpen` streams stay open. Input streams must be seekable - we will not silently buffer one for you.
- **Fixed limits.** 2 GiB − 1 for input and output on every platform, 256 MiB for a memory split checked before allocation, and an exact estimate shared with the writer.
- **Synchronous core, thin async wrappers.** The engine does not use async I/O. `LoadAsync`, `RepairFileAsync`, `SplitToFileAsync`, `SplitToStreamAsync`, `SplitToMemoryAsync` and `SplitBatchAsync` are `Task.Run` wrappers to cut consumer boilerplate. One worker thread per call, one operation per font at a time; batch still runs presets sequentially.

## Tests

`Fixtures.cs` builds fonts in code, so there are no binary fixtures. The suites cover parsing and both validation halves, truncated/malformed input plus random byte flips, split round trips (tables, payload, `sm24`, terminals, INFO padding), stereo/SF3/global/empty cases, INAM/metadata/bank modes, resampling quality (Goertzel passband/alias), dither, batch naming/collisions/failures/cancel, stream/handle/source ownership, repair and cancellation.

Before calling a change done:

```bash
dotnet build Russkyc.Sflib.Sharp.slnx -c Release
dotnet run --project tests/Russkyc.Sflib.Sharp.Tests -c Release
```

When output layout changes, keep [FORMAT.md](FORMAT.md) true and the round-trip checks exact. Native AOT and Android checks are in [PERFORMANCE.md](PERFORMANCE.md) and [ANDROID.md](ANDROID.md).
