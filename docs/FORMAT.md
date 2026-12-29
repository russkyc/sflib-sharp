# SoundFont 2 Format Notes

The SoundFont 2.01 specification is included in the repo: [SFSPEC21.PDF](SFSPEC21.PDF) (source: https://www.synthfont.com/SFSPEC21.PDF). This page covers what Russkyc.Sflib.Sharp actually reads and writes, including the places where the spec leaves room and we follow FluidSynth.

## File Layout

```text
RIFF <size> sfbk
  LIST INFO   ifil, isng, INAM, IROM, IPRD, ICOP, IENG, ISFT, ICMT, ICRD, ...
  LIST sdta   smpl (16-bit LE words, 46 zero words per sample); optional sm24 (low bytes)
  LIST pdta   phdr, pbag, pmod, pgen, inst, ibag, imod, igen, shdr
```

Everything is little-endian. A chunk with an odd size gets one zero pad byte that is not counted in its size. Sample offsets are 16-bit word offsets, and sample `End` is inclusive - the length is `End - Start + 1`, which is an easy off-by-one trap.

- `ifil` is required and must be major version 2; `iver` is optional.
- INFO strings are NUL-terminated and padded to an even subchunk size.
- 20-byte name fields do not need a NUL if they use all 20 bytes.
- `sm24` is only accepted when its size equals the `smpl` word count; otherwise it is ignored silently.

## Record Layout

| Chunk | Size | Fields (byte offsets) |
|---|---:|---|
| `phdr` | 38 | name@0, program@20, bank@22, bag@24, library@26, genre@30, morphology@34 |
| `pbag` / `ibag` | 4 | gen index@0, mod index@2 |
| `pmod` / `imod` | 10 | src@0, dest@2, amount (s16)@4, amtSrc@6, trans@8 |
| `pgen` / `igen` | 4 | op@0, amount@2 |
| `inst` | 22 | name@0, bag@20 |
| `shdr` | 46 | name@0, start@20, end@24, startLoop@28, endLoop@32, sampleRate@36, originalPitch@40, pitchCorrection (s8)@41, sampleLink@42, sampleType@44 |

Every table ends with a terminal record: `EOP` in `phdr`, `EOI` in `inst`, `EOS` in `shdr`, plus a terminal bag and zero generator/modulator records. Counts returned by the API exclude these terminals.

## Load Rules

These fail the load with a `SoundFontException`:

- Bad RIFF, `sfbk` or `LIST` structure, or a chunk running past the end (`Truncated`).
- Missing INFO, `sdta`, `pdta` or any `pdta` table; table size not a multiple of the record size; fewer than the minimum records.
- Missing `ifil`, or `ifil` major version other than 2 (`Unsupported`).
- Missing `EOP`/`EOI`/`EOS`; bag indices decreasing or out of range; terminal bag not matching table counts. A terminal bag pointing at `count - 1` is accepted too, for files that keep the zero terminal record.
- Generator 41 or 53 ids outside the non-terminal range; a global zone that is not first in its range.
- Sample `start > end`, `end >= smpl words`, a loop point `>= smpl words`, or `startLoop < start`.

These only warn and still load, keeping their values:

- Missing INAM or ISNG → `MissingInfo`
- `startLoop > endLoop` → `ReversedLoop`
- Same generator op twice in one zone → `DuplicateGenerator` (both kept, order kept)
- Stereo sample type 2/4/8 with a bad link → `LinkCleared` (cleared in split output)
- Extra bytes after the declared RIFF end → `TrailingData` (first copy used)

Deliberately not rejected: loops outside the sample `End`, unusual generator order, unknown generator ops, empty INFO values, legacy library/genre/morphology fields. Sample PCM is never read during load.

## Split Output

Sizes use `chunkTotal(n) = 8 + n + (n & 1)` and `listTotal(body) = 12 + body + ((4 + body) & 1)`. Output has no trailing bytes, and `EstimateSplitSize` returns exactly this size.

- **INFO:** source fields stay in order. INAM follows `InamMode`; overridable metadata fields (`ICOP`, `IENG`, `ISFT`, `ICMT`, `IPRD`, `ICRD`, `ISNG`, `IROM`) use `null` keep, `""` remove and text replace. Missing overrides are appended in that order, and `ifil`/`iver` are never touched. Strings are NUL-terminated with even padding. `StripNames` blanks object names and omits the default INAM, but keeps explicit `KeepSource` and `Custom` INAM values.
- **Tables:** one preset plus `EOP`; used instruments and samples in ascending order, renumbered from zero; zones, generators and modulators keep source order, with only generator 41 and 53 values remapped; terminal records and zero records as above.
- **Samples:** `smpl` gets `outputWords * 2` bytes plus 92 zero bytes per sample; `sm24` gets one byte per word plus 46 zero bytes per sample. An odd total word count adds one zero word to `smpl` and one zero byte to `sm24`. Stereo types 2/4/8 pull in a valid link partner; invalid links are cleared. Type `0x10` (SF3/Ogg) fails the split with `Unsupported`, naming the preset and sample.

### Resampling

The resampler is fixed: 64 phases, 48 taps, Kaiser beta 9, cutoff `0.945 * min(in, out) / in`, double accumulation, and zero input outside the sample. Output words are `ceil(inWords * outRate / inRate)` with a minimum of one. Loop offsets scale with `(v * outRate + inRate / 2) / inRate`, clamp to the output length, and stay at least one word apart when there are two or more output words.

Quantization rounds half away from zero and clamps to 16-bit or signed 24-bit range. TPDF dither uses xorshift32 seeded with `0x9E3779B9 ^ (oldSample * 2654435761)`. For 24-bit output, the `smpl` pass writes the top 16 bits of each quantized value and the later `sm24` pass writes the low byte from the same resampled value.

16-bit conversion only runs when the source has `sm24` data, and sets `TruncatedTo16Bit`. Resampling sets `Resampled`.

## Limits

Input and output are limited to 2 GiB − 1 bytes; `SplitToMemory` is limited to 256 MiB.
