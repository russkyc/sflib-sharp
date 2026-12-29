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

using System.Buffers.Binary;
using Russkyc.Sflib.Sharp;

namespace Russkyc.Sflib.Sharp.Tests;

internal static class TestResample
{
    private const double Pi = 3.14159265358979323846;

    public static void Run()
    {
        CheckRatesAndLoops(96000);
        CheckRatesAndLoops(88200);
        CheckPassband();
        CheckAliasing();
        Check24To16();
        CheckZeroedMatches();
        CheckResampleKeepsSm24();
        CheckResampleAndConvert();
    }

    private static void CheckRatesAndLoops(uint inRate)
    {
        const int n = 1000;
        short[] data = new short[n];
        for (int i = 0; i < n; i++)
        {
            data[i] = (short)(((i * 37) % 1000) - 500);
        }

        byte[] bytes = MakeFont(inRate, data, 100, 899, false);
        SoundFont? font = MustLoad(bytes);
        if (font is null)
        {
            return;
        }

        using (font)
        {
            var opts = new SplitOptions { Resample = true, TargetSampleRate = 48000 };
            SplitMemoryResult? result = SplitOrNull(font, opts);
            Check.That(result is not null, "resample split succeeds");
            if (result is { } r)
            {
                Check.That(
                    (r.Statistics.Warnings & SoundFontWarnings.Resampled) != 0,
                    "resampled warning set");
                Check.That(font.EstimateSplitSize(0, opts) == (ulong)r.Data.Length, "resample estimate exact");
                SoundFont? output = MustLoad(r.Data);
                if (output is not null)
                {
                    using (output)
                    {
                        SoundFontSample s = output.GetSample(0);
                        uint outWords = CeilWords(n, inRate, 48000);
                        Check.That(s.SampleRate == 48000, "resampled rate 48000");
                        Check.That(s.End - s.Start + 1 == outWords, "resampled word count");
                        Check.That(s.EndLoop > s.StartLoop, "resampled loop ordered");
                        long gotStart = (long)s.StartLoop - s.Start;
                        long gotEnd = (long)s.EndLoop - s.Start;
                        double ratio = 48000.0 / inRate;
                        long wantStart = (long)Math.Round(100.0 * ratio, MidpointRounding.AwayFromZero);
                        long wantEnd = (long)Math.Round(899.0 * ratio, MidpointRounding.AwayFromZero);
                        Check.That(Math.Abs(gotStart - wantStart) <= 1, "resampled loop start scaled");
                        Check.That(Math.Abs(gotEnd - wantEnd) <= 1, "resampled loop end scaled");
                        Check.That(s.OriginalPitch == 60, "resampled pitch kept");
                        Check.That(s.PitchCorrection == 0, "resampled correction kept");
                    }
                }
            }
        }
    }

    private static void CheckPassband()
    {
        const uint inRate = 96000;
        const double tone = 1000.0;
        const int n = 96000;
        short[] data = new short[n];
        for (int i = 0; i < n; i++)
        {
            double v = 16384.0 * Math.Sin(2.0 * Pi * tone * i / inRate);
            data[i] = (short)Math.Round(v, MidpointRounding.AwayFromZero);
        }

        SoundFont? font = MustLoad(MakeFont(inRate, data, 0, n - 1, false));
        if (font is null)
        {
            return;
        }

        using (font)
        {
            var opts = new SplitOptions { Resample = true, TargetSampleRate = 48000 };
            SplitMemoryResult? result = SplitOrNull(font, opts);
            if (result is { } r)
            {
                short[] words = SmplWords(r.Data);
                int len = 48 * 256;
                int start = (((words.Length - len) / 2) / 48) * 48;
                double amp = GoertzelAmp(words, start, len, tone, 48000.0);
                Check.That(amp > 16384.0 * 0.9 && amp < 16384.0 * 1.05, "passband amplitude preserved");
            }
        }
    }

    private static void CheckAliasing()
    {
        const uint inRate = 96000;
        const double tone = 36000.0;
        const int n = 96000;
        short[] data = new short[n];
        for (int i = 0; i < n; i++)
        {
            double v = 16384.0 * Math.Sin(2.0 * Pi * tone * i / inRate);
            data[i] = (short)Math.Round(v, MidpointRounding.AwayFromZero);
        }

        SoundFont? font = MustLoad(MakeFont(inRate, data, 0, n - 1, false));
        if (font is null)
        {
            return;
        }

        using (font)
        {
            var opts = new SplitOptions { Resample = true, TargetSampleRate = 48000 };
            SplitMemoryResult? result = SplitOrNull(font, opts);
            if (result is { } r)
            {
                short[] words = SmplWords(r.Data);
                Check.That(words.Length >= 48000, "aliasing output length");
                const int len = 16384;
                int start = ((words.Length - len) / 2) & ~3;
                double alias = GoertzelAmp(words, start, len, 12000.0, 48000.0);
                Check.That(alias < 16384.0 * 1e-3, "aliasing suppressed below -60 dB");
            }
        }
    }

    private static void Check24To16()
    {
        const int n = 4000;
        short[] data = new short[n];
        for (int i = 0; i < n; i++)
        {
            data[i] = (short)(((i * 7919) % 60000) - 30000);
        }

        SoundFont? font = MustLoad(MakeFont(44100, data, 0, n - 1, true));
        if (font is null)
        {
            return;
        }

        using (font)
        {
            var ditherOpts = new SplitOptions { To16Bit = true, Dither = true };
            SplitMemoryResult? dithered = SplitOrNull(font, ditherOpts);
            if (dithered is { } d)
            {
                Check.That(
                    (d.Statistics.Warnings & SoundFontWarnings.TruncatedTo16Bit) != 0,
                    "truncated16 warning set");
                Check.That(!Fixtures.FindChunk(d.Data, "sm24").Found, "to16 drops sm24");
                Check.That(font.EstimateSplitSize(0, ditherOpts) == (ulong)d.Data.Length, "to16 estimate exact");
            }

            var plainOpts = new SplitOptions { To16Bit = true, Dither = false };
            SplitMemoryResult? plain = SplitOrNull(font, plainOpts);
            if (plain is { } p)
            {
                Check.That(!Fixtures.FindChunk(p.Data, "sm24").Found, "plain to16 drops sm24");
            }

            if (dithered is { } dd && plain is { } pp)
            {
                short[] a = SmplWords(dd.Data);
                short[] b = SmplWords(pp.Data);
                Check.That(a.Length >= n && b.Length >= n, "to16 output lengths");
                int maxDiff = 0;
                for (int i = 0; i < n; i++)
                {
                    int diff = Math.Abs(a[i] - b[i]);
                    if (diff > maxDiff)
                    {
                        maxDiff = diff;
                    }
                }

                Check.That(maxDiff <= 1, "dither within 1 LSB of plain");
            }
        }

        const int m = 20000;
        short[] zero = new short[m];
        byte[] dcBytes = MakeFont(44100, zero, 0, m - 1, true);
        Fixtures.ChunkLoc loc = Fixtures.FindChunk(dcBytes, "sm24");
        Check.That(loc.Found && loc.Size >= m, "find DC sm24");
        if (loc.Found && loc.Size >= m)
        {
            for (int i = 0; i < m; i++)
            {
                dcBytes[loc.DataOffset + i] = 128;
            }

            SoundFont? dc = MustLoad(dcBytes);
            if (dc is not null)
            {
                using (dc)
                {
                    var opts = new SplitOptions { To16Bit = true, Dither = true };
                    SplitMemoryResult? result = SplitOrNull(dc, opts);
                    if (result is { } r)
                    {
                        short[] words = SmplWords(r.Data);
                        double sum = 0.0;
                        for (int i = 0; i < m; i++)
                        {
                            sum += words[i];
                        }

                        double mean = sum / m;
                        Check.That(Math.Abs(mean - 0.5) < 0.05, "dithered DC mean near 0.5 LSB");
                    }
                }
            }
        }
    }

    private static void CheckZeroedMatches()
    {
        const int n = 2000;
        short[] data = new short[n];
        for (int i = 0; i < n; i++)
        {
            data[i] = (short)(((i * 131) % 2000) - 1000);
        }

        SoundFont? font = MustLoad(MakeFont(44100, data, 300, 1600, false));
        if (font is null)
        {
            return;
        }

        using (font)
        {
            SplitMemoryResult? a = SplitOrNull(font, new SplitOptions());
            SplitMemoryResult? b = SplitOrNull(font, new SplitOptions());
            if (a is { } ra && b is { } rb)
            {
                Check.That(ra.Data.AsSpan().SequenceEqual(rb.Data), "default split byte identical");
            }

            if (a is { } ra2)
            {
                Check.That(
                    font.EstimateSplitSize(0, new SplitOptions()) == (ulong)ra2.Data.Length,
                    "default estimate exact");
            }
        }
    }

    private static void CheckResampleKeepsSm24()
    {
        const uint inRate = 96000;
        const int n = 1500;
        short[] data = new short[n];
        for (int i = 0; i < n; i++)
        {
            data[i] = (short)(((i * 2053) % 30000) - 15000);
        }

        SoundFont? font = MustLoad(MakeFont(inRate, data, 50, 1200, true));
        if (font is null)
        {
            return;
        }

        using (font)
        {
            var opts = new SplitOptions { Resample = true, TargetSampleRate = 48000 };
            SplitMemoryResult? result = SplitOrNull(font, opts);
            if (result is { } r)
            {
                Check.That(
                    (r.Statistics.Warnings & SoundFontWarnings.Resampled) != 0,
                    "resample keeps sm24 resampled warning");
                Check.That(
                    (r.Statistics.Warnings & SoundFontWarnings.TruncatedTo16Bit) == 0,
                    "resample keeps sm24 no truncated16");
                Check.That(Fixtures.FindChunk(r.Data, "sm24").Found, "resample keeps sm24 chunk");
                Check.That(font.EstimateSplitSize(0, opts) == (ulong)r.Data.Length, "resample+sm24 estimate exact");
                Fixtures.ChunkLoc smpl = Fixtures.FindChunk(r.Data, "smpl");
                Fixtures.ChunkLoc sm24 = Fixtures.FindChunk(r.Data, "sm24");
                Check.That(smpl.Found && sm24.Found, "resample sm24 chunks found");
                if (smpl.Found && sm24.Found)
                {
                    Check.That(smpl.Size / 2 == sm24.Size, "smpl words equal sm24 bytes");
                }

                SoundFont? output = MustLoad(r.Data);
                if (output is not null)
                {
                    using (output)
                    {
                        SoundFontSample s = output.GetSample(0);
                        Check.That(s.SampleRate == 48000, "resample+sm24 rate");
                        Check.That(s.End - s.Start + 1 == CeilWords(n, inRate, 48000), "resample+sm24 words");
                    }
                }
            }
        }
    }

    private static void CheckResampleAndConvert()
    {
        const uint inRate = 96000;
        const int n = 3000;
        short[] data = new short[n];
        for (int i = 0; i < n; i++)
        {
            data[i] = (short)(((i * 4099) % 40000) - 20000);
        }

        SoundFont? font = MustLoad(MakeFont(inRate, data, 200, 2500, true));
        if (font is null)
        {
            return;
        }

        using (font)
        {
            var opts = new SplitOptions { Resample = true, TargetSampleRate = 48000, To16Bit = true, Dither = true };
            SplitMemoryResult? result = SplitOrNull(font, opts);
            if (result is { } r)
            {
                Check.That(
                    (r.Statistics.Warnings & SoundFontWarnings.Resampled) != 0,
                    "resample+convert resampled warning");
                Check.That(
                    (r.Statistics.Warnings & SoundFontWarnings.TruncatedTo16Bit) != 0,
                    "resample+convert truncated16 warning");
                Check.That(!Fixtures.FindChunk(r.Data, "sm24").Found, "resample+convert drops sm24");
                Check.That(font.EstimateSplitSize(0, opts) == (ulong)r.Data.Length, "resample+convert estimate exact");
                SoundFont? output = MustLoad(r.Data);
                if (output is not null)
                {
                    using (output)
                    {
                        SoundFontSample s = output.GetSample(0);
                        Check.That(s.SampleRate == 48000, "resample+convert rate");
                        Check.That(s.End - s.Start + 1 == CeilWords(n, inRate, 48000), "resample+convert words");
                    }
                }
            }
        }
    }

    private static byte[] MakeFont(uint rate, short[] data, uint startLoop, uint endLoop, bool sm24)
    {
        var b = new Fixtures.Builder();
        var s = new Fixtures.SampleSpec
        {
            Name = "S",
            Data = data,
            Rate = rate,
            StartLoop = startLoop,
            EndLoop = endLoop,
            EndLoopSet = true,
        };
        uint sample = b.AddSample(s);
        var iz = new Fixtures.Zone();
        iz.Gens.Add(Fixtures.G(53, sample));
        uint inst = b.AddInstrument("I", new[] { iz });
        var pz = new Fixtures.Zone();
        pz.Gens.Add(Fixtures.G(41, inst));
        b.AddPreset(0, 0, "P", new[] { pz });
        return b.Build(sm24);
    }

    private static uint CeilWords(int inWords, uint inRate, uint outRate)
    {
        ulong scaled = (ulong)inWords * outRate;
        return (uint)((scaled + inRate - 1) / inRate);
    }

    private static short[] SmplWords(byte[] sf2)
    {
        byte[] chunk = Fixtures.ExtractChunk(sf2, "smpl");
        short[] result = new short[chunk.Length / 2];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = (short)BinaryPrimitives.ReadUInt16LittleEndian(chunk.AsSpan(i * 2));
        }

        return result;
    }

    private static double GoertzelAmp(short[] x, int start, int length, double freq, double rate)
    {
        double w = 2.0 * Pi * freq / rate;
        double coeff = 2.0 * Math.Cos(w);
        double s1 = 0.0;
        double s2 = 0.0;
        for (int i = 0; i < length; i++)
        {
            double s0 = x[start + i] + (coeff * s1) - s2;
            s2 = s1;
            s1 = s0;
        }

        double power = (s1 * s1) + (s2 * s2) - (coeff * s1 * s2);
        if (power < 0.0)
        {
            power = 0.0;
        }

        return 2.0 * Math.Sqrt(power) / length;
    }

    private static SoundFont? MustLoad(byte[] bytes)
    {
        try
        {
            SoundFont font = SoundFont.Load(bytes);
            Check.That(true, "MustLoad succeeds");
            return font;
        }
        catch (Exception ex)
        {
            Check.RecordFailure($"MustLoad failed: {ex.Message}");
            return null;
        }
    }

    private static SplitMemoryResult? SplitOrNull(SoundFont font, SplitOptions options)
    {
        try
        {
            SplitMemoryResult result = font.SplitToMemory(0, options);
            Check.That(true, "split succeeds");
            return result;
        }
        catch (Exception ex)
        {
            Check.RecordFailure($"split failed: {ex.Message}");
            return null;
        }
    }
}
