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
using System.Text;

namespace Russkyc.Sflib.Sharp;

internal static class PlanBuilder
{
    private const uint InamId = 'I' | ('N' << 8) | ('A' << 16) | ('M' << 24);

    private static readonly string[] MetaIds = { "ICOP", "IENG", "ISFT", "ICMT", "IPRD", "ICRD", "ISNG", "IROM" };

    public static SplitOptions NormalizeOptions(SplitOptions? options, bool batch)
    {
        if (batch)
        {
            ArgumentNullException.ThrowIfNull(options);
        }

        SplitOptions opts = options ?? new SplitOptions();
        if (opts.InamMode < InamMode.PresetName || opts.InamMode > InamMode.Custom)
        {
            throw new ArgumentException("invalid INAM mode");
        }

        if (opts.InamMode == InamMode.Custom && opts.Metadata?.Name is null)
        {
            throw new ArgumentException("custom INAM requires meta->name");
        }

        if (batch && opts.OutputDirectory is null)
        {
            throw new ArgumentException("outputDir is required for batch split");
        }

        return opts;
    }

    public static SplitPlan Build(FontData font, int presetIndex, SplitOptions opts)
    {
        bool convert16 = opts.To16Bit && font.HasSm24;
        bool includeSm24 = !opts.DropSm24 && font.HasSm24 && !convert16;
        SoundFontWarnings warnings = font.Info.Warnings;

        int presetOffset = presetIndex * 38;
        uint bank = opts.UseSourceBankProgram ? FontLoader.Rd16(font.Phdr, presetOffset + 22) : opts.Bank;
        uint program = opts.UseSourceBankProgram ? FontLoader.Rd16(font.Phdr, presetOffset + 20) : opts.Program;

        byte[] infoBody = BuildInfoBody(font, presetIndex, opts);

        int instTotal = font.Inst.Length / 22;
        int sampleTotal = font.Shdr.Length / 46;
        ulong[] usedInst = ArrayPool<ulong>.Shared.Rent(1024);
        ulong[] usedSample = ArrayPool<ulong>.Shared.Rent(1024);
        try
        {
            usedInst.AsSpan(0, 1024).Clear();
            usedSample.AsSpan(0, 1024).Clear();
            var sampleQueue = new List<ushort>();

            int pzBegin = FontLoader.Rd16(font.Phdr, presetOffset + 24);
            int pzEnd = FontLoader.Rd16(font.Phdr, presetOffset + 38 + 24);
            for (int z = pzBegin; z < pzEnd; z++)
            {
                int g0 = FontLoader.Rd16(font.Pbag, z * 4);
                int g1 = FontLoader.Rd16(font.Pbag, (z + 1) * 4);
                for (int g = g0; g < g1; g++)
                {
                    if (FontLoader.Rd16(font.Pgen, g * 4) == 41)
                    {
                        uint id = FontLoader.Rd16(font.Pgen, (g * 4) + 2);
                        if (id >= (uint)(instTotal - 1))
                        {
                            throw FontLoader.Fail(SoundFontStatus.InternalError, "instrument id out of range");
                        }

                        BitSet(usedInst, (int)id);
                    }
                }
            }

            int instLimit = Math.Min(65536, instTotal);
            for (int i = 0; i < instLimit; i++)
            {
                if (!BitTest(usedInst, i))
                {
                    continue;
                }

                int zBegin = FontLoader.Rd16(font.Inst, (i * 22) + 20);
                int zEnd = FontLoader.Rd16(font.Inst, ((i + 1) * 22) + 20);
                for (int z = zBegin; z < zEnd; z++)
                {
                    int g0 = FontLoader.Rd16(font.Ibag, z * 4);
                    int g1 = FontLoader.Rd16(font.Ibag, (z + 1) * 4);
                    for (int g = g0; g < g1; g++)
                    {
                        if (FontLoader.Rd16(font.Igen, g * 4) != 53)
                        {
                            continue;
                        }

                        uint id = FontLoader.Rd16(font.Igen, (g * 4) + 2);
                        if (id >= (uint)(sampleTotal - 1))
                        {
                            throw FontLoader.Fail(SoundFontStatus.InternalError, "sample id out of range");
                        }

                        if (!BitTest(usedSample, (int)id))
                        {
                            BitSet(usedSample, (int)id);
                            sampleQueue.Add((ushort)id);
                        }
                    }
                }
            }

            string presetName = TextDecode.DecodeName(font.Phdr.AsSpan(presetOffset, 20));
            for (int qi = 0; qi < sampleQueue.Count; qi++)
            {
                ushort id = sampleQueue[qi];
                int offset = id * 46;
                uint link = FontLoader.Rd16(font.Shdr, offset + 42);
                uint type = FontLoader.Rd16(font.Shdr, offset + 44);
                if ((type & 0x10) != 0)
                {
                    string sampleName = TextDecode.DecodeName(font.Shdr.AsSpan(offset, 20));
                    throw FontLoader.Fail(
                        SoundFontStatus.Unsupported,
                        $"preset '{presetName}' sample '{sampleName}' uses unsupported SF3/Ogg data");
                }

                if (type is 2 or 4 or 8)
                {
                    if (link < (uint)(sampleTotal - 1))
                    {
                        if (!BitTest(usedSample, (int)link))
                        {
                            BitSet(usedSample, (int)link);
                            sampleQueue.Add((ushort)link);
                        }
                    }
                    else
                    {
                        warnings |= SoundFontWarnings.LinkCleared;
                    }
                }
            }

            var usedInstList = new List<ushort>();
            int instCap = Math.Min(65536, instTotal);
            for (int i = 0; i < instCap; i++)
            {
                if (BitTest(usedInst, i))
                {
                    usedInstList.Add((ushort)i);
                }
            }

            var usedSampleList = new List<ushort>();
            int sampleCap = Math.Min(65536, sampleTotal);
            for (int i = 0; i < sampleCap; i++)
            {
                if (BitTest(usedSample, i))
                {
                    usedSampleList.Add((ushort)i);
                }
            }

            ushort[] newInstOf = new ushort[instTotal];
            Array.Fill(newInstOf, (ushort)0xFFFF);
            ushort[] newSampleOf = new ushort[sampleTotal];
            Array.Fill(newSampleOf, (ushort)0xFFFF);
            for (int n = 0; n < usedInstList.Count; n++)
            {
                newInstOf[usedInstList[n]] = (ushort)n;
            }

            for (int n = 0; n < usedSampleList.Count; n++)
            {
                newSampleOf[usedSampleList[n]] = (ushort)n;
            }

            var pbag = new ByteBuilder();
            var pmod = new ByteBuilder();
            var pgen = new ByteBuilder();
            uint pgenCount = 0;
            uint pmodCount = 0;
            for (int z = pzBegin; z < pzEnd; z++)
            {
                pbag.U16(pgenCount);
                pbag.U16(pmodCount);
                int g0 = FontLoader.Rd16(font.Pbag, z * 4);
                int g1 = FontLoader.Rd16(font.Pbag, (z + 1) * 4);
                for (int g = g0; g < g1; g++)
                {
                    uint op = FontLoader.Rd16(font.Pgen, g * 4);
                    uint amount = FontLoader.Rd16(font.Pgen, (g * 4) + 2);
                    if (op == 41)
                    {
                        if (amount >= (uint)newInstOf.Length || newInstOf[amount] == 0xFFFF)
                        {
                            throw FontLoader.Fail(SoundFontStatus.InternalError, "unmapped instrument id");
                        }

                        amount = newInstOf[amount];
                    }

                    pgen.U16(op);
                    pgen.U16(amount);
                    pgenCount++;
                }

                int m0 = FontLoader.Rd16(font.Pbag, (z * 4) + 2);
                int m1 = FontLoader.Rd16(font.Pbag, ((z + 1) * 4) + 2);
                for (int m = m0; m < m1; m++)
                {
                    int mo = m * 10;
                    pmod.U16(FontLoader.Rd16(font.Pmod, mo));
                    pmod.U16(FontLoader.Rd16(font.Pmod, mo + 2));
                    pmod.U16(FontLoader.Rd16(font.Pmod, mo + 4));
                    pmod.U16(FontLoader.Rd16(font.Pmod, mo + 6));
                    pmod.U16(FontLoader.Rd16(font.Pmod, mo + 8));
                    pmodCount++;
                }
            }

            pbag.U16(pgenCount);
            pbag.U16(pmodCount);
            pgen.Zeros(4);
            pmod.Zeros(10);

            var inst = new ByteBuilder();
            var ibag = new ByteBuilder();
            var imod = new ByteBuilder();
            var igen = new ByteBuilder();
            uint ibagZones = 0;
            uint igenCount = 0;
            uint imodCount = 0;
            foreach (ushort oldInst in usedInstList)
            {
                if (opts.StripNames)
                {
                    inst.NameLiteral("");
                }
                else
                {
                    inst.NameFromRaw(font.Inst.AsSpan(oldInst * 22, 20));
                }

                inst.U16(ibagZones);
                int zBegin = FontLoader.Rd16(font.Inst, (oldInst * 22) + 20);
                int zEnd = FontLoader.Rd16(font.Inst, ((oldInst + 1) * 22) + 20);
                for (int z = zBegin; z < zEnd; z++)
                {
                    ibag.U16(igenCount);
                    ibag.U16(imodCount);
                    ibagZones++;
                    int g0 = FontLoader.Rd16(font.Ibag, z * 4);
                    int g1 = FontLoader.Rd16(font.Ibag, (z + 1) * 4);
                    for (int g = g0; g < g1; g++)
                    {
                        uint op = FontLoader.Rd16(font.Igen, g * 4);
                        uint amount = FontLoader.Rd16(font.Igen, (g * 4) + 2);
                        if (op == 53)
                        {
                            if (amount >= (uint)newSampleOf.Length || newSampleOf[amount] == 0xFFFF)
                            {
                                throw FontLoader.Fail(SoundFontStatus.InternalError, "unmapped sample id");
                            }

                            amount = newSampleOf[amount];
                        }

                        igen.U16(op);
                        igen.U16(amount);
                        igenCount++;
                    }

                    int m0 = FontLoader.Rd16(font.Ibag, (z * 4) + 2);
                    int m1 = FontLoader.Rd16(font.Ibag, ((z + 1) * 4) + 2);
                    for (int m = m0; m < m1; m++)
                    {
                        int mo = m * 10;
                        imod.U16(FontLoader.Rd16(font.Imod, mo));
                        imod.U16(FontLoader.Rd16(font.Imod, mo + 2));
                        imod.U16(FontLoader.Rd16(font.Imod, mo + 4));
                        imod.U16(FontLoader.Rd16(font.Imod, mo + 6));
                        imod.U16(FontLoader.Rd16(font.Imod, mo + 8));
                        imodCount++;
                    }
                }
            }

            ibag.U16(igenCount);
            ibag.U16(imodCount);
            igen.Zeros(4);
            imod.Zeros(10);
            inst.NameLiteral("EOI");
            inst.U16(ibagZones);

            var phdr = new ByteBuilder();
            if (opts.StripNames)
            {
                phdr.NameLiteral("");
            }
            else
            {
                phdr.NameFromRaw(font.Phdr.AsSpan(presetOffset, 20));
            }

            phdr.U16(program);
            phdr.U16(bank);
            phdr.U16(0);
            phdr.U32(FontLoader.Rd32(font.Phdr, presetOffset + 26));
            phdr.U32(FontLoader.Rd32(font.Phdr, presetOffset + 30));
            phdr.U32(FontLoader.Rd32(font.Phdr, presetOffset + 34));
            phdr.NameLiteral("EOP");
            phdr.U16(0);
            phdr.U16(0);
            phdr.U16((uint)(pzEnd - pzBegin));
            phdr.U32(0);
            phdr.U32(0);
            phdr.U32(0);

            var shdr = new ByteBuilder();
            var ranges = new List<SampleRange>(usedSampleList.Count);
            ulong totalWords = 0;
            ulong sampleBytes = 0;
            uint resampledSamples = 0;
            uint convertedSamples = 0;
            foreach (ushort oldSample in usedSampleList)
            {
                int offset = oldSample * 46;
                uint start = FontLoader.Rd32(font.Shdr, offset + 20);
                uint endValue = FontLoader.Rd32(font.Shdr, offset + 24);
                uint startLoop = FontLoader.Rd32(font.Shdr, offset + 28);
                uint endLoop = FontLoader.Rd32(font.Shdr, offset + 32);
                uint rate = FontLoader.Rd32(font.Shdr, offset + 36);
                byte pitch = font.Shdr[offset + 40];
                byte correction = font.Shdr[offset + 41];
                uint link = FontLoader.Rd16(font.Shdr, offset + 42);
                uint type = FontLoader.Rd16(font.Shdr, offset + 44);
                ulong words = (ulong)(endValue - start + 1);
                bool doResample = opts.Resample && Resampler.ShouldResample(rate, opts.TargetSampleRate);
                ulong outWords = words;
                uint outRate = rate;
                if (doResample)
                {
                    outWords = Resampler.ResampledWords(words, rate, opts.TargetSampleRate);
                    if (outWords > 0xFFFFFFFFUL)
                    {
                        throw FontLoader.Fail(SoundFontStatus.TooLarge, "resampled sample is too large");
                    }

                    outRate = opts.TargetSampleRate;
                }

                ulong newStart = totalWords;
                ulong newEnd = newStart + outWords - 1;
                long loopStart;
                long loopEnd;
                if (doResample)
                {
                    long srcLoopStart = (long)startLoop - start;
                    long srcLoopEnd = (long)endLoop - start;
                    if (srcLoopStart < 0)
                    {
                        srcLoopStart = 0;
                    }

                    if (srcLoopEnd < 0)
                    {
                        srcLoopEnd = 0;
                    }

                    ulong relStart = ScaleRound((ulong)srcLoopStart, outRate, rate);
                    ulong relEnd = ScaleRound((ulong)srcLoopEnd, outRate, rate);
                    if (relStart >= outWords)
                    {
                        relStart = outWords - 1;
                    }

                    if (relEnd >= outWords)
                    {
                        relEnd = outWords - 1;
                    }

                    if (relEnd <= relStart)
                    {
                        if (outWords >= 2)
                        {
                            if (relStart + 1 < outWords)
                            {
                                relEnd = relStart + 1;
                            }
                            else
                            {
                                relStart = outWords - 2;
                                relEnd = outWords - 1;
                            }
                        }
                        else
                        {
                            relStart = 0;
                            relEnd = 0;
                        }
                    }

                    loopStart = (long)newStart + (long)relStart;
                    loopEnd = (long)newStart + (long)relEnd;
                }
                else
                {
                    long delta = (long)newStart - start;
                    loopStart = (long)startLoop + delta;
                    loopEnd = (long)endLoop + delta;
                    if (loopStart < 0)
                    {
                        loopStart = 0;
                    }

                    if (loopEnd < 0)
                    {
                        loopEnd = 0;
                    }
                }

                if (newEnd > 0xFFFFFFFFUL)
                {
                    throw FontLoader.Fail(SoundFontStatus.TooLarge, "sample data is too large");
                }

                uint outLink = 0;
                if (link < (uint)(sampleTotal - 1) && BitTest(usedSample, (int)link))
                {
                    outLink = newSampleOf[link];
                }

                ranges.Add(new SampleRange
                {
                    SmplOffset = font.SmplOffset + ((long)start * 2),
                    Words = (uint)words,
                    OutWords = (uint)outWords,
                    InRate = rate,
                    OutRate = outRate,
                    HasSm24 = includeSm24,
                    SourceSm24 = font.HasSm24,
                    Resample = doResample,
                    Convert16 = convert16,
                    Sm24Offset = font.Sm24Offset + start,
                    OldSample = oldSample,
                });

                if (opts.StripNames)
                {
                    shdr.NameLiteral("");
                }
                else
                {
                    shdr.NameFromRaw(font.Shdr.AsSpan(offset, 20));
                }

                shdr.U32((uint)newStart);
                shdr.U32((uint)newEnd);
                shdr.U32((uint)loopStart);
                shdr.U32((uint)loopEnd);
                shdr.U32(outRate);
                shdr.Byte(pitch);
                shdr.Byte(correction);
                shdr.U16(outLink);
                shdr.U16(type);

                totalWords += outWords + 46;
                sampleBytes += outWords * 2;
                if (doResample)
                {
                    resampledSamples++;
                }

                if (convert16)
                {
                    convertedSamples++;
                }
            }

            shdr.NameLiteral("EOS");
            shdr.Zeros(26);

            if (resampledSamples > 0)
            {
                warnings |= SoundFontWarnings.Resampled;
            }

            if (convertedSamples > 0)
            {
                warnings |= SoundFontWarnings.TruncatedTo16Bit;
            }

            bool padded = (totalWords & 1) != 0;
            if (padded)
            {
                totalWords++;
            }

            ulong smplBytes = totalWords * 2;
            ulong sm24Bytes = includeSm24 ? totalWords : 0;
            byte[] phdrBytes = phdr.ToArray();
            byte[] pbagBytes = pbag.ToArray();
            byte[] pmodBytes = pmod.ToArray();
            byte[] pgenBytes = pgen.ToArray();
            byte[] instBytes = inst.ToArray();
            byte[] ibagBytes = ibag.ToArray();
            byte[] imodBytes = imod.ToArray();
            byte[] igenBytes = igen.ToArray();
            byte[] shdrBytes = shdr.ToArray();

            var statistics = new SplitStatistics(
                usedSampleList.Count,
                usedInstList.Count,
                sampleBytes,
                warnings);

            ulong sdtaBody = ChunkTotal(smplBytes) + (includeSm24 ? ChunkTotal(sm24Bytes) : 0UL);
            ulong pdtaBody = ChunkTotal((ulong)phdrBytes.Length) + ChunkTotal((ulong)pbagBytes.Length) +
                             ChunkTotal((ulong)pmodBytes.Length) + ChunkTotal((ulong)pgenBytes.Length) +
                             ChunkTotal((ulong)instBytes.Length) + ChunkTotal((ulong)ibagBytes.Length) +
                             ChunkTotal((ulong)imodBytes.Length) + ChunkTotal((ulong)igenBytes.Length) +
                             ChunkTotal((ulong)shdrBytes.Length);
            ulong totalSize = 12 + ListTotal((ulong)infoBody.Length) + ListTotal(sdtaBody) + ListTotal(pdtaBody);
            if (totalSize > (ulong)FontLoader.MaxFileSize)
            {
                throw FontLoader.Fail(SoundFontStatus.TooLarge, "split output is larger than 2 GiB - 1");
            }

            return new SplitPlan
            {
                InfoBody = infoBody,
                Phdr = phdrBytes,
                Pbag = pbagBytes,
                Pmod = pmodBytes,
                Pgen = pgenBytes,
                Inst = instBytes,
                Ibag = ibagBytes,
                Imod = imodBytes,
                Igen = igenBytes,
                Shdr = shdrBytes,
                Ranges = ranges.ToArray(),
                Statistics = statistics,
                IncludeSm24 = includeSm24,
                Dither = opts.Dither,
                Bank = bank,
                Program = program,
                SmplBytes = smplBytes,
                Sm24Bytes = sm24Bytes,
                TotalSize = totalSize,
            };
        }
        finally
        {
            ArrayPool<ulong>.Shared.Return(usedInst);
            ArrayPool<ulong>.Shared.Return(usedSample);
        }
    }

    private static ulong ScaleRound(ulong v, uint rateOut, uint rateIn)
    {
        ulong scaled = v * rateOut;
        return (scaled + (rateIn / 2)) / rateIn;
    }

    private static bool BitTest(ulong[] bits, int i) =>
        i >= 0 && i < bits.Length * 64 && (bits[i >> 6] & (1UL << (i & 63))) != 0;

    private static void BitSet(ulong[] bits, int i)
    {
        if (i >= 0 && i < bits.Length * 64)
        {
            bits[i >> 6] |= 1UL << (i & 63);
        }
    }

    private static ulong ChunkTotal(ulong size) => 8 + size + (size & 1);

    private static ulong ListTotal(ulong body) => 12 + body + ((4 + body) & 1);

    private static byte[] BuildInfoBody(FontData font, int presetIndex, SplitOptions opts)
    {
        ReadOnlySpan<byte> presetField = font.Phdr.AsSpan(presetIndex * 38, 20);
        int presetNameLength = presetField.IndexOf((byte)0);
        if (presetNameLength < 0)
        {
            presetNameLength = 20;
        }

        ReadOnlySpan<byte> presetNameBytes = presetField[..presetNameLength];
        byte[]? inamValue = null;
        bool emitInam = false;
        if (opts.InamMode == InamMode.PresetName)
        {
            if (opts.StripNames)
            {
                inamValue = Array.Empty<byte>();
                emitInam = false;
            }
            else
            {
                inamValue = presetNameBytes.ToArray();
                emitInam = inamValue.Length > 0;
            }
        }
        else if (opts.InamMode == InamMode.Custom)
        {
            inamValue = Encoding.UTF8.GetBytes(opts.Metadata!.Name!);
            emitInam = inamValue.Length > 0;
        }

        var body = new ByteBuilder();
        bool seenInam = false;
        bool[] seen = new bool[MetaIds.Length];
        bool hasMeta = opts.Metadata is not null;
        foreach (InfoRawEntry raw in font.InfoRaw)
        {
            if (IdEq(raw.Id, "INAM"))
            {
                seenInam = true;
                if (opts.InamMode == InamMode.KeepSource)
                {
                    AppendField(body, raw.Id, raw.Value, false);
                }
                else if (emitInam)
                {
                    AppendString(body, raw.Id, inamValue!);
                }

                continue;
            }

            int metaIndex = MetaIndexOf(raw.Id);
            if (metaIndex >= 0)
            {
                seen[metaIndex] = true;
                string? replacement = hasMeta ? MetaValue(opts.Metadata!, metaIndex) : null;
                if (hasMeta && replacement is not null)
                {
                    if (replacement.Length > 0)
                    {
                        AppendString(body, raw.Id, Encoding.UTF8.GetBytes(replacement));
                    }

                    continue;
                }
            }

            AppendField(body, raw.Id, raw.Value, raw.IsVersion);
        }

        if (!seenInam && opts.InamMode != InamMode.KeepSource && emitInam)
        {
            AppendString(body, InamId, inamValue!);
        }

        if (hasMeta)
        {
            for (int i = 0; i < MetaIds.Length; i++)
            {
                if (seen[i])
                {
                    continue;
                }

                string? replacement = MetaValue(opts.Metadata!, i);
                if (replacement is not null && replacement.Length > 0)
                {
                    AppendStringText(body, MetaIds[i], Encoding.UTF8.GetBytes(replacement));
                }
            }
        }

        return body.ToArray();
    }

    private static void AppendField(ByteBuilder output, uint packedId, ReadOnlySpan<byte> value, bool version)
    {
        bool addNul = !version && (value.IsEmpty || value[^1] != 0);
        int length = value.Length + (addNul ? 1 : 0);
        if ((length & 1) != 0)
        {
            length++;
        }

        WritePackedId(output, packedId);
        output.U32((uint)length);
        output.Raw(value);
        output.Zeros(length - value.Length);
    }

    private static void AppendString(ByteBuilder output, uint packedId, ReadOnlySpan<byte> value)
    {
        int length = value.Length + 1;
        if ((length & 1) != 0)
        {
            length++;
        }

        WritePackedId(output, packedId);
        output.U32((uint)length);
        output.Raw(value);
        output.Zeros(length - value.Length);
    }

    private static void AppendStringText(ByteBuilder output, string id, ReadOnlySpan<byte> value)
    {
        int length = value.Length + 1;
        if ((length & 1) != 0)
        {
            length++;
        }

        for (int i = 0; i < 4; i++)
        {
            output.Byte((byte)id[i]);
        }

        output.U32((uint)length);
        output.Raw(value);
        output.Zeros(length - value.Length);
    }

    private static void WritePackedId(ByteBuilder output, uint packedId)
    {
        for (int i = 0; i < 4; i++)
        {
            output.Byte((byte)ChunkIds.ByteAt(packedId, i));
        }
    }

    private static bool IdEq(uint packed, string id)
    {
        for (int i = 0; i < 4; i++)
        {
            char a = ChunkIds.ByteAt(packed, i);
            char b = id[i];
            if (a is >= 'a' and <= 'z')
            {
                a = (char)(a - 'a' + 'A');
            }

            if (b is >= 'a' and <= 'z')
            {
                b = (char)(b - 'a' + 'A');
            }

            if (a != b)
            {
                return false;
            }
        }

        return true;
    }

    private static int MetaIndexOf(uint packed)
    {
        for (int i = 0; i < MetaIds.Length; i++)
        {
            if (IdEq(packed, MetaIds[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static string? MetaValue(MetadataOverrides meta, int index) => index switch
    {
        0 => meta.Copyright,
        1 => meta.Engineer,
        2 => meta.Software,
        3 => meta.Comment,
        4 => meta.Product,
        5 => meta.CreateDate,
        6 => meta.SampleEngine,
        7 => meta.RomName,
        _ => null,
    };
}
