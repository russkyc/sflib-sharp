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

internal static class TestMalformed
{
    public static void Run()
    {
        byte[] baseBytes = BaseFont().Build(false);

        bool allTruncated = true;
        for (int cut = 0; cut < baseBytes.Length; cut++)
        {
            if (LoadCode(baseBytes.AsSpan(0, cut).ToArray()) == SoundFontStatus.Ok)
            {
                allTruncated = false;
            }
        }

        Check.That(allTruncated, "every truncation rejected");

        {
            byte[] bad = (byte[])baseBytes.Clone();
            CopyId(bad, 0, "RIFX");
            CheckRejected(bad, "RIFF fourcc");
        }

        {
            byte[] bad = (byte[])baseBytes.Clone();
            CopyId(bad, 8, "sbfx");
            CheckRejected(bad, "sfbk fourcc");
        }

        CheckRejected(CorruptId(baseBytes, "phdr", "phdx"), "phdr fourcc");
        CheckRejected(CorruptId(baseBytes, "smpl", "smpX"), "smpl fourcc");
        CheckRejected(CorruptId(baseBytes, "ifil", "ifiX"), "ifil fourcc");

        {
            byte[] bad = (byte[])baseBytes.Clone();
            Put32(bad, 4, 0x7FFFFFF0);
            CheckRejected(bad, "RIFF size");
        }

        {
            byte[] bad = (byte[])baseBytes.Clone();
            Fixtures.ChunkLoc loc = Fixtures.FindChunk(bad, "phdr");
            Check.That(loc.Found, "find phdr for size corruption");
            if (loc.Found)
            {
                Put32(bad, loc.HeaderOffset + 4, 0x7FFFFFF0);
            }

            CheckRejected(bad, "phdr size");
        }

        foreach (string table in new[] { "phdr", "inst", "shdr" })
        {
            byte[] bad = (byte[])baseBytes.Clone();
            Fixtures.ChunkLoc loc = Fixtures.FindChunk(bad, table);
            Check.That(loc.Found, $"find {table} for terminal corruption");
            if (loc.Found && loc.Size >= 2)
            {
                int rec = table == "phdr" ? 38 : table == "inst" ? 22 : 46;
                int last = loc.DataOffset + loc.Size - rec;
                bad[last] = (byte)'X';
                bad[last + 1] = (byte)'X';
                bad[last + 2] = (byte)'X';
            }

            CheckRejected(bad, table);
        }

        CheckRejected(SetGenAmount(baseBytes, "pgen", 41, 0x7FFF), "instrument id");
        CheckRejected(SetGenAmount(baseBytes, "igen", 53, 0x7FFF), "sample id");

        {
            byte[] bad = (byte[])baseBytes.Clone();
            Fixtures.ChunkLoc loc = Fixtures.FindChunk(bad, "pbag");
            Check.That(loc.Found, "find pbag gen index");
            if (loc.Found)
            {
                Put16(bad, loc.DataOffset, 0xFFFF);
            }

            CheckRejected(bad, "pbag gen index");
        }

        {
            byte[] bad = (byte[])baseBytes.Clone();
            Fixtures.ChunkLoc loc = Fixtures.FindChunk(bad, "pbag");
            Check.That(loc.Found, "find pbag terminal");
            if (loc.Found)
            {
                Put16(bad, loc.DataOffset + loc.Size - 4, 0);
            }

            CheckRejected(bad, "pbag terminal");
        }

        {
            Fixtures.ChunkLoc smpl = Fixtures.FindChunk(baseBytes, "smpl");
            Fixtures.ChunkLoc shdr = Fixtures.FindChunk(baseBytes, "shdr");
            Check.That(smpl.Found && shdr.Found, "find smpl/shdr for end corruption");
            if (smpl.Found && shdr.Found)
            {
                uint words = (uint)(smpl.Size / 2);
                byte[] bad = (byte[])baseBytes.Clone();
                Put32(bad, shdr.DataOffset + 20, words);
                Put32(bad, shdr.DataOffset + 24, words);
                CheckRejected(bad, "end beyond smpl");
            }
        }

        {
            byte[] bad = (byte[])baseBytes.Clone();
            Fixtures.ChunkLoc shdr = Fixtures.FindChunk(bad, "shdr");
            Check.That(shdr.Found, "find shdr reversed loop");
            if (shdr.Found)
            {
                Put32(bad, shdr.DataOffset + 28, 2);
                Put32(bad, shdr.DataOffset + 32, 1);
                SoundFont? font = TryLoad(bad);
                if (font is not null)
                {
                    using (font)
                    {
                        Check.That((font.Info.Warnings & SoundFontWarnings.ReversedLoop) != 0, "reversed loop warning (malformed)");
                        SoundFontSample s = font.GetSample(0);
                        Check.That(s.StartLoop == 2 && s.EndLoop == 1, "reversed loop values (malformed)");
                    }
                }
            }
        }

        {
            byte[] bad = CorruptId(baseBytes, "INAM", "INAQ");
            bad = CorruptId(bad, "isng", "isnX");
            SoundFont? font = TryLoad(bad);
            if (font is not null)
            {
                using (font)
                {
                    Check.That(font.Info.Name is null && font.Info.SampleEngine is null, "missing info names null (malformed)");
                    Check.That((font.Info.Warnings & SoundFontWarnings.MissingInfo) != 0, "missing info warning (malformed)");
                }
            }
        }

        {
            Fixtures.Builder b = BaseFont();
            b.RemoveInfo("ifil");
            CheckRejected(b.Build(false), "missing ifil");
        }

        {
            byte[] bad = (byte[])baseBytes.Clone();
            Fixtures.ChunkLoc ifil = Fixtures.FindChunk(bad, "ifil");
            Check.That(ifil.Found && ifil.Size >= 4, "find ifil major");
            if (ifil.Found && ifil.Size >= 4)
            {
                Put16(bad, ifil.DataOffset, 1);
                CheckRejected(bad, "ifil major 1");
            }
        }

        {
            byte[] sf3 = (byte[])baseBytes.Clone();
            Fixtures.ChunkLoc shdr = Fixtures.FindChunk(sf3, "shdr");
            Check.That(shdr.Found, "find shdr sf3");
            if (shdr.Found)
            {
                Put16(sf3, shdr.DataOffset + 44, 0x10);
            }

            SoundFont? font = TryLoad(sf3);
            if (font is not null)
            {
                using (font)
                {
                    Check.That(font.GetSample(0).SampleType == 0x10, "SF3 sample loads with type 0x10");
                    try
                    {
                        font.SplitToMemory(0);
                        Check.RecordFailure("SF3 split should throw Unsupported");
                    }
                    catch (SoundFontException ex)
                    {
                        Check.That(ex.Status == SoundFontStatus.Unsupported, "SF3 split is Unsupported");
                        Check.That(ex.Message.Contains("P0", StringComparison.Ordinal), "SF3 error names preset");
                        Check.That(ex.Message.Contains("S0", StringComparison.Ordinal), "SF3 error names sample");
                    }
                }
            }
        }

        {
            Fixtures.Builder b = BaseFont();
            byte[] mismatch = b.Build(true, 1);
            SoundFont? font = TryLoad(mismatch);
            if (font is not null)
            {
                using (font)
                {
                    Check.That(font.PresetCount == 2, "sm24 mismatch loads");
                    SplitMemoryResult result = font.SplitToMemory(0);
                    Check.That(!Fixtures.FindChunk(result.Data, "sm24").Found, "sm24 mismatch split drops sm24");
                }
            }
        }

        {
            uint state = 0x12345678;
            for (int i = 0; i < 300; i++)
            {
                byte[] bad = (byte[])baseBytes.Clone();
                state = state * 1664525u + 1013904223u;
                int at = (int)(state % (uint)bad.Length);
                bad[at] ^= (byte)((state >> 8) & 0xFF);
                SoundFontStatus rc = LoadCode(bad);
                Check.That(rc == SoundFontStatus.Ok || (int)rc < 0, "random flip returns a status");
            }
        }
    }

    private static Fixtures.Builder BaseFont()
    {
        var b = new Fixtures.Builder();
        b.AddInfo("ICOP", "Copyright");
        var s0 = new Fixtures.SampleSpec { Name = "S0", Data = new short[] { 1, 2, 3 } };
        uint sample0 = b.AddSample(s0);
        var s1 = new Fixtures.SampleSpec { Name = "S1", Data = new short[] { 4, 5 } };
        uint sample1 = b.AddSample(s1);
        var z0 = new Fixtures.Zone();
        z0.Gens.Add(Fixtures.G(53, sample0));
        uint inst0 = b.AddInstrument("I0", new[] { z0 });
        var z1 = new Fixtures.Zone();
        z1.Gens.Add(Fixtures.G(53, sample1));
        uint inst1 = b.AddInstrument("I1", new[] { z1 });
        var p0 = new Fixtures.Zone();
        p0.Gens.Add(Fixtures.G(41, inst0));
        b.AddPreset(0, 0, "P0", new[] { p0 });
        var p1 = new Fixtures.Zone();
        p1.Gens.Add(Fixtures.G(41, inst1));
        b.AddPreset(0, 1, "P1", new[] { p1 });
        return b;
    }

    private static SoundFontStatus LoadCode(byte[] bytes)
    {
        try
        {
            using SoundFont font = SoundFont.Load(bytes);
            return SoundFontStatus.Ok;
        }
        catch (SoundFontException ex)
        {
            return ex.Status;
        }
    }

    private static SoundFont? TryLoad(byte[] bytes)
    {
        try
        {
            SoundFont font = SoundFont.Load(bytes);
            Check.That(true, "TryLoad succeeds");
            return font;
        }
        catch (Exception ex)
        {
            Check.RecordFailure($"TryLoad failed: {ex.Message}");
            return null;
        }
    }

    private static void CheckRejected(byte[] bytes, string what)
    {
        SoundFontStatus rc = LoadCode(bytes);
        if (rc == SoundFontStatus.Ok)
        {
            Console.WriteLine($"  expected rejection: {what}");
        }

        Check.That(rc != SoundFontStatus.Ok, $"rejected: {what}");
    }

    private static ushort Get16(byte[] v, int off) => BinaryPrimitives.ReadUInt16LittleEndian(v.AsSpan(off));

    private static void Put16(byte[] v, int off, ushort x) => BinaryPrimitives.WriteUInt16LittleEndian(v.AsSpan(off), x);

    private static void Put32(byte[] v, int off, uint x) => BinaryPrimitives.WriteUInt32LittleEndian(v.AsSpan(off), x);

    private static void CopyId(byte[] bytes, int offset, string replacement)
    {
        for (int i = 0; i < 4; i++)
        {
            bytes[offset + i] = (byte)replacement[i];
        }
    }

    private static byte[] CorruptId(byte[] bytes, string id, string replacement)
    {
        byte[] bad = (byte[])bytes.Clone();
        Fixtures.ChunkLoc loc = Fixtures.FindChunk(bad, id);
        Check.That(loc.Found, $"find {id} to corrupt");
        if (loc.Found)
        {
            CopyId(bad, loc.HeaderOffset, replacement);
        }

        return bad;
    }

    private static byte[] SetGenAmount(byte[] bytes, string table, ushort op, ushort amount)
    {
        byte[] bad = (byte[])bytes.Clone();
        Fixtures.ChunkLoc loc = Fixtures.FindChunk(bad, table);
        Check.That(loc.Found, $"find {table} to corrupt gen");
        if (!loc.Found)
        {
            return bad;
        }

        bool found = false;
        for (int off = 0; off + 4 <= loc.Size; off += 4)
        {
            if (Get16(bad, loc.DataOffset + off) == op)
            {
                Put16(bad, loc.DataOffset + off + 2, amount);
                found = true;
                break;
            }
        }

        Check.That(found, $"find gen {op} in {table}");
        return bad;
    }
}
