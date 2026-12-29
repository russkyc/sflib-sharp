// MIT License
// 
// Copyright (c) 2026 Russell Camo (russkyc)
// 
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
// 
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
// 
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using System.Buffers;
using System.Buffers.Binary;

namespace Russkyc.Sflib.Sharp;

internal static class PlanWriter
{
    private const ulong ProgressStep = 16UL * 1024 * 1024;

    public static void Write(
        FontData font,
        SplitPlan plan,
        IByteSink sink,
        IProgress<SplitProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var output = new BufferedWriter(sink);
        byte[] readBuf = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            ulong baseWords = 0;
            ulong totalPcm = 0;
            foreach (SampleRange r in plan.Ranges)
            {
                baseWords += (ulong)r.OutWords + 46;
                totalPcm += (ulong)r.OutWords * 2;
            }

            bool padded = (baseWords & 1) != 0;
            ulong sdtaBody = ChunkTotal(plan.SmplBytes) + (plan.IncludeSm24 ? ChunkTotal(plan.Sm24Bytes) : 0UL);
            ulong pdtaBody = ChunkTotal((ulong)plan.Phdr.Length) + ChunkTotal((ulong)plan.Pbag.Length) +
                             ChunkTotal((ulong)plan.Pmod.Length) + ChunkTotal((ulong)plan.Pgen.Length) +
                             ChunkTotal((ulong)plan.Inst.Length) + ChunkTotal((ulong)plan.Ibag.Length) +
                             ChunkTotal((ulong)plan.Imod.Length) + ChunkTotal((ulong)plan.Igen.Length) +
                             ChunkTotal((ulong)plan.Shdr.Length);

            output.WriteId(ChunkIds.Riff);
            output.WriteU32((uint)(plan.TotalSize - 8));
            output.WriteId(ChunkIds.Sfbk);
            output.WriteId(ChunkIds.List);
            output.WriteU32((uint)(4 + (ulong)plan.InfoBody.Length));
            output.WriteId(ChunkIds.Info);
            if (plan.InfoBody.Length > 0)
            {
                output.Put(plan.InfoBody);
            }

            if (((4 + plan.InfoBody.Length) & 1) != 0)
            {
                output.Zeros(1);
            }

            output.WriteId(ChunkIds.List);
            output.WriteU32((uint)(4 + sdtaBody));
            output.WriteId(ChunkIds.Sdta);
            output.WriteId(ChunkIds.Smpl);
            output.WriteU32((uint)plan.SmplBytes);

            ulong pcmDone = 0;
            ulong nextProgress = ProgressStep;
            foreach (SampleRange r in plan.Ranges)
            {
                string sampleName = TextDecode.DecodeName(font.Shdr.AsSpan(r.OldSample * 46, 20));
                if (r.Resample)
                {
                    WriteResampledRange(
                        font, r, false, plan.IncludeSm24, plan.Dither, output, true,
                        totalPcm, ref pcmDone, ref nextProgress, progress, sampleName, cancellationToken);
                }
                else if (r.Convert16)
                {
                    WriteConvertedRange(
                        font, r, plan.Dither, output, totalPcm, ref pcmDone, ref nextProgress,
                        progress, sampleName, cancellationToken);
                }
                else
                {
                    ulong left = (ulong)r.Words * 2;
                    long offset = r.SmplOffset;
                    while (left > 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int n = (int)Math.Min(left, (ulong)readBuf.Length);
                        FontLoader.ReadExact(
                            font.Source, offset, readBuf.AsSpan(0, n),
                            $"cannot read sample '{sampleName}'");
                        PutChecked(output, readBuf.AsSpan(0, n), sampleName, sm24: false);
                        offset += n;
                        left -= (ulong)n;
                        pcmDone += (ulong)n;
                        CheckProgress(ref pcmDone, ref nextProgress, totalPcm, progress, cancellationToken);
                    }
                }

                output.Zeros(92);
            }

            if (padded)
            {
                output.Zeros(2);
            }

            if (plan.IncludeSm24)
            {
                output.WriteId(ChunkIds.Sm24);
                output.WriteU32((uint)plan.Sm24Bytes);
                foreach (SampleRange r in plan.Ranges)
                {
                    string sampleName = TextDecode.DecodeName(font.Shdr.AsSpan(r.OldSample * 46, 20));
                    if (r.Resample)
                    {
                        WriteResampledRange(
                            font, r, true, true, false, output, false,
                            totalPcm, ref pcmDone, ref nextProgress, null, sampleName, cancellationToken);
                    }
                    else if (r.HasSm24)
                    {
                        ulong left = r.Words;
                        long offset = r.Sm24Offset;
                        while (left > 0)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            int n = (int)Math.Min(left, (ulong)readBuf.Length);
                            FontLoader.ReadExact(
                                font.Source, offset, readBuf.AsSpan(0, n),
                                $"cannot read sm24 for sample '{sampleName}'");
                            PutChecked(output, readBuf.AsSpan(0, n), sampleName, sm24: true);
                            offset += n;
                            left -= (ulong)n;
                        }
                    }

                    output.Zeros(46);
                }

                if (padded)
                {
                    output.Zeros(1);
                }
            }

            output.WriteId(ChunkIds.List);
            output.WriteU32((uint)(4 + pdtaBody));
            output.WriteId(ChunkIds.Pdta);
            PutChunk(output, ChunkIds.Phdr, plan.Phdr);
            PutChunk(output, ChunkIds.Pbag, plan.Pbag);
            PutChunk(output, ChunkIds.Pmod, plan.Pmod);
            PutChunk(output, ChunkIds.Pgen, plan.Pgen);
            PutChunk(output, ChunkIds.Inst, plan.Inst);
            PutChunk(output, ChunkIds.Ibag, plan.Ibag);
            PutChunk(output, ChunkIds.Imod, plan.Imod);
            PutChunk(output, ChunkIds.Igen, plan.Igen);
            PutChunk(output, ChunkIds.Shdr, plan.Shdr);

            output.Flush();
            if (output.Written != plan.TotalSize)
            {
                throw FontLoader.Fail(
                    SoundFontStatus.InternalError,
                    $"streamed size mismatch: wrote {output.Written}, expected {plan.TotalSize}");
            }

            if (progress is not null && totalPcm < nextProgress)
            {
                progress.Report(new SplitProgress(1000, 1000));
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(readBuf);
        }
    }

    private static ulong ChunkTotal(ulong size) => 8 + size + (size & 1);

    private static void PutChunk(BufferedWriter output, uint id, byte[] body)
    {
        output.WriteId(id);
        output.WriteU32((uint)body.Length);
        if (body.Length > 0)
        {
            output.Put(body);
        }

        if ((body.Length & 1) != 0)
        {
            output.Zeros(1);
        }
    }

    private static void PutChecked(BufferedWriter output, ReadOnlySpan<byte> data, string sampleName, bool sm24)
    {
        try
        {
            output.Put(data);
        }
        catch (SoundFontException ex)
        {
            throw FontLoader.Fail(
                ex.Status,
                sm24
                    ? $"cannot write sm24 for sample '{sampleName}'"
                    : $"cannot write sample '{sampleName}'");
        }
    }

    private static void CheckProgress(
        ref ulong pcmDone,
        ref ulong nextProgress,
        ulong totalPcm,
        IProgress<SplitProgress>? progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (progress is null || pcmDone < nextProgress)
        {
            return;
        }

        int done = totalPcm > 0 ? (int)Math.Min(1000UL, (pcmDone * 1000) / totalPcm) : 1000;
        progress.Report(new SplitProgress(done, 1000));
        cancellationToken.ThrowIfCancellationRequested();
        nextProgress += ProgressStep;
    }

    private static void ReadFloatBlock(
        FontData font,
        SampleRange range,
        ulong wordOffset,
        int count,
        byte[] smplBuf,
        byte[] sm24Buf,
        float[] output,
        string sampleName)
    {
        FontLoader.ReadExact(
            font.Source,
            range.SmplOffset + ((long)wordOffset * 2),
            smplBuf.AsSpan(0, count * 2),
            $"cannot read sample '{sampleName}'");
        if (range.SourceSm24)
        {
            FontLoader.ReadExact(
                font.Source,
                range.Sm24Offset + (long)wordOffset,
                sm24Buf.AsSpan(0, count),
                $"cannot read sm24 for sample '{sampleName}'");
        }

        for (int i = 0; i < count; i++)
        {
            short lo = (short)BinaryPrimitives.ReadUInt16LittleEndian(smplBuf.AsSpan(i * 2));
            if (range.SourceSm24)
            {
                int full = (lo * 256) + sm24Buf[i];
                output[i] = (float)((double)full / 8388608.0);
            }
            else
            {
                output[i] = (float)((double)lo / 32768.0);
            }
        }
    }

    private static void WriteResampledRange(
        FontData font,
        SampleRange range,
        bool highByte,
        bool output24,
        bool dither,
        BufferedWriter output,
        bool trackProgress,
        ulong totalPcm,
        ref ulong pcmDone,
        ref ulong nextProgress,
        IProgress<SplitProgress>? progress,
        string sampleName,
        CancellationToken cancellationToken)
    {
        var resampler = new Resampler(range.InRate, range.OutRate, range.Words, range.OutWords);
        byte[] smplBuf = ArrayPool<byte>.Shared.Rent(65536);
        byte[] sm24Buf = ArrayPool<byte>.Shared.Rent(32768);
        float[] inFloats = ArrayPool<float>.Shared.Rent(32768);
        var outFloats = new List<float>(32768);
        uint rng = 0x9E3779B9u ^ ((uint)range.OldSample * 2654435761u);
        try
        {
            void Emit()
            {
                if (outFloats.Count == 0)
                {
                    return;
                }

                int byteCount = highByte ? outFloats.Count : outFloats.Count * 2;
                byte[] bytes = ArrayPool<byte>.Shared.Rent(Math.Max(byteCount, 1));
                try
                {
                    for (int i = 0; i < outFloats.Count; i++)
                    {
                        if (highByte)
                        {
                            int q = Resampler.Quantize24(outFloats[i]);
                            bytes[i] = (byte)(q & 0xFF);
                        }
                        else if (output24)
                        {
                            int q = Resampler.Quantize24(outFloats[i]);
                            ushort w = (ushort)((q >> 8) & 0xFFFF);
                            bytes[i * 2] = (byte)(w & 0xFF);
                            bytes[(i * 2) + 1] = (byte)(w >> 8);
                        }
                        else
                        {
                            ushort w = unchecked((ushort)Resampler.Quantize16(outFloats[i], dither, ref rng));
                            bytes[i * 2] = (byte)(w & 0xFF);
                            bytes[(i * 2) + 1] = (byte)(w >> 8);
                        }
                    }

                    PutChecked(output, bytes.AsSpan(0, byteCount), sampleName, sm24: highByte);
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(bytes);
                }
            }

            ulong wordOffset = 0;
            while (wordOffset < range.Words)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int n = (int)Math.Min((ulong)(range.Words - wordOffset), 32768UL);
                ReadFloatBlock(font, range, wordOffset, n, smplBuf, sm24Buf, inFloats, sampleName);
                outFloats.Clear();
                resampler.Push(inFloats.AsSpan(0, n), outFloats);
                Emit();
                wordOffset += (ulong)n;
                if (trackProgress)
                {
                    pcmDone += (ulong)outFloats.Count * 2;
                    CheckProgress(ref pcmDone, ref nextProgress, totalPcm, progress, cancellationToken);
                }
            }

            outFloats.Clear();
            resampler.Flush(outFloats);
            Emit();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(smplBuf);
            ArrayPool<byte>.Shared.Return(sm24Buf);
            ArrayPool<float>.Shared.Return(inFloats);
        }
    }

    private static void WriteConvertedRange(
        FontData font,
        SampleRange range,
        bool dither,
        BufferedWriter output,
        ulong totalPcm,
        ref ulong pcmDone,
        ref ulong nextProgress,
        IProgress<SplitProgress>? progress,
        string sampleName,
        CancellationToken cancellationToken)
    {
        byte[] smplBuf = ArrayPool<byte>.Shared.Rent(65536);
        byte[] sm24Buf = ArrayPool<byte>.Shared.Rent(32768);
        byte[] bytes = ArrayPool<byte>.Shared.Rent(65536);
        float[] inFloats = ArrayPool<float>.Shared.Rent(32768);
        uint rng = 0x9E3779B9u ^ ((uint)range.OldSample * 2654435761u);
        try
        {
            ulong wordOffset = 0;
            while (wordOffset < range.Words)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int n = (int)Math.Min((ulong)(range.Words - wordOffset), 32768UL);
                ReadFloatBlock(font, range, wordOffset, n, smplBuf, sm24Buf, inFloats, sampleName);
                for (int i = 0; i < n; i++)
                {
                    ushort w = unchecked((ushort)Resampler.Quantize16(inFloats[i], dither, ref rng));
                    bytes[i * 2] = (byte)(w & 0xFF);
                    bytes[(i * 2) + 1] = (byte)(w >> 8);
                }

                PutChecked(output, bytes.AsSpan(0, n * 2), sampleName, sm24: false);
                wordOffset += (ulong)n;
                pcmDone += (ulong)n * 2;
                CheckProgress(ref pcmDone, ref nextProgress, totalPcm, progress, cancellationToken);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(smplBuf);
            ArrayPool<byte>.Shared.Return(sm24Buf);
            ArrayPool<byte>.Shared.Return(bytes);
            ArrayPool<float>.Shared.Return(inFloats);
        }
    }
}
