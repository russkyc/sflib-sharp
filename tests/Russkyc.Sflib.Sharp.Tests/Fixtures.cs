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
using System.Text;

namespace Russkyc.Sflib.Sharp.Tests;

internal static class Fixtures
{
    public readonly record struct Gen(uint Op, uint Amount);

    public static Gen G(uint op, uint amount) => new(op, amount & 0xFFFF);

    public static Gen Range(uint op, uint lo, uint hi) => new(op, (lo & 0xFF) | ((hi & 0xFF) << 8));

    public sealed class Mod
    {
        public uint Dest { get; set; }

        public uint Src1 { get; set; }

        public uint Src2 { get; set; }

        public uint Trans { get; set; }

        public short Amount { get; set; }
    }

    public sealed class Zone
    {
        public List<Gen> Gens { get; } = new();

        public List<Mod> Mods { get; } = new();
    }

    public sealed class SampleSpec
    {
        public string Name { get; set; } = "";

        public short[] Data { get; set; } = Array.Empty<short>();

        public uint Rate { get; set; } = 44100;

        public byte Pitch { get; set; } = 60;

        public sbyte Correction { get; set; }

        public uint Type { get; set; } = 1;

        public uint Link { get; set; }

        public uint StartLoop { get; set; }

        public uint EndLoop { get; set; }

        public bool EndLoopSet { get; set; }
    }

    public sealed class InstrumentSpec
    {
        public required string Name { get; init; }

        public required IReadOnlyList<Zone> Zones { get; init; }
    }

    public sealed class PresetSpec
    {
        public required string Name { get; init; }

        public uint Bank { get; init; }

        public uint Program { get; init; }

        public required IReadOnlyList<Zone> Zones { get; init; }
    }

    public readonly record struct ChunkLoc(bool Found, int HeaderOffset, int DataOffset, int Size)
    {
        public static ChunkLoc NotFound => new(false, 0, 0, 0);
    }

    public sealed class Builder
    {
        private readonly List<(string Id, byte[] Value)> _info = new();
        private readonly List<SampleSpec> _samples = new();
        private readonly List<InstrumentSpec> _instruments = new();
        private readonly List<PresetSpec> _presets = new();

        public Builder()
        {
            _info.Add(("ifil", new byte[] { 2, 0, 1, 0 }));
            AddInfo("isng", "EMU8000");
            AddInfo("INAM", "TestFont");
        }

        public void AddInfo(string id, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            for (int i = 0; i < _info.Count; i++)
            {
                if (_info[i].Id == id)
                {
                    _info[i] = (id, bytes);
                    return;
                }
            }

            _info.Add((id, bytes));
        }

        public void RemoveInfo(string id)
        {
            for (int i = 0; i < _info.Count; i++)
            {
                if (_info[i].Id == id)
                {
                    _info.RemoveAt(i);
                    return;
                }
            }
        }

        public uint AddSample(SampleSpec sample)
        {
            _samples.Add(sample);
            return (uint)(_samples.Count - 1);
        }

        public uint AddInstrument(string name, IReadOnlyList<Zone> zones)
        {
            _instruments.Add(new InstrumentSpec { Name = name, Zones = zones });
            return (uint)(_instruments.Count - 1);
        }

        public uint AddPreset(uint bank, uint program, string name, IReadOnlyList<Zone> zones)
        {
            _presets.Add(new PresetSpec { Name = name, Bank = bank, Program = program, Zones = zones });
            return (uint)(_presets.Count - 1);
        }

        public SampleSpec Sample(int index) => _samples[index];

        public byte[] Build(bool sm24 = false, uint sm24Extra = 0)
        {
            var infoBody = new List<byte>();
            foreach ((string id, byte[] rawValue) in _info)
            {
                var value = new List<byte>(rawValue);
                if (id != "ifil" && id != "iver" && (value.Count == 0 || value[^1] != 0))
                {
                    value.Add(0);
                }

                PutInfoChunk(infoBody, id, value);
            }

            var sampleStarts = new uint[_samples.Count];
            ulong totalWords64 = 0;
            for (int i = 0; i < _samples.Count; i++)
            {
                sampleStarts[i] = (uint)totalWords64;
                ulong length = _samples[i].Data.Length == 0 ? 1UL : (ulong)_samples[i].Data.Length;
                totalWords64 += length + 46;
            }

            bool padded = (totalWords64 & 1) != 0;
            if (padded)
            {
                totalWords64++;
            }

            uint totalWords = (uint)totalWords64;
            int smplBytes = (int)(totalWords64 * 2);
            int sm24Bytes = sm24 ? (int)(totalWords64 + sm24Extra) : 0;

            var pbag = new List<byte>();
            var pmod = new List<byte>();
            var pgen = new List<byte>();
            var presetBag = new uint[_presets.Count];
            uint genCount = 0;
            uint modCount = 0;
            for (int i = 0; i < _presets.Count; i++)
            {
                presetBag[i] = (uint)(pbag.Count / 4);
                foreach (Zone zone in _presets[i].Zones)
                {
                    Put16(pbag, (ushort)genCount);
                    Put16(pbag, (ushort)modCount);
                    foreach (Gen g in zone.Gens)
                    {
                        Put16(pgen, (ushort)g.Op);
                        Put16(pgen, (ushort)g.Amount);
                        genCount++;
                    }

                    foreach (Mod m in zone.Mods)
                    {
                        Put16(pmod, (ushort)m.Src1);
                        Put16(pmod, (ushort)m.Dest);
                        Put16(pmod, unchecked((ushort)m.Amount));
                        Put16(pmod, (ushort)m.Src2);
                        Put16(pmod, (ushort)m.Trans);
                        modCount++;
                    }
                }
            }

            uint pbagZones = (uint)(pbag.Count / 4);
            Put16(pbag, (ushort)genCount);
            Put16(pbag, (ushort)modCount);

            var ibag = new List<byte>();
            var imod = new List<byte>();
            var igen = new List<byte>();
            var instBag = new uint[_instruments.Count];
            genCount = 0;
            modCount = 0;
            for (int i = 0; i < _instruments.Count; i++)
            {
                instBag[i] = (uint)(ibag.Count / 4);
                foreach (Zone zone in _instruments[i].Zones)
                {
                    Put16(ibag, (ushort)genCount);
                    Put16(ibag, (ushort)modCount);
                    foreach (Gen g in zone.Gens)
                    {
                        Put16(igen, (ushort)g.Op);
                        Put16(igen, (ushort)g.Amount);
                        genCount++;
                    }

                    foreach (Mod m in zone.Mods)
                    {
                        Put16(imod, (ushort)m.Src1);
                        Put16(imod, (ushort)m.Dest);
                        Put16(imod, unchecked((ushort)m.Amount));
                        Put16(imod, (ushort)m.Src2);
                        Put16(imod, (ushort)m.Trans);
                        modCount++;
                    }
                }
            }

            uint ibagZones = (uint)(ibag.Count / 4);
            Put16(ibag, (ushort)genCount);
            Put16(ibag, (ushort)modCount);

            var phdr = new List<byte>();
            for (int i = 0; i < _presets.Count; i++)
            {
                PutName(phdr, _presets[i].Name);
                Put16(phdr, (ushort)_presets[i].Program);
                Put16(phdr, (ushort)_presets[i].Bank);
                Put16(phdr, (ushort)presetBag[i]);
                Put32(phdr, 0);
                Put32(phdr, 0);
                Put32(phdr, 0);
            }

            PutName(phdr, "EOP");
            Put16(phdr, 0);
            Put16(phdr, 0);
            Put16(phdr, (ushort)pbagZones);
            Put32(phdr, 0);
            Put32(phdr, 0);
            Put32(phdr, 0);

            var inst = new List<byte>();
            for (int i = 0; i < _instruments.Count; i++)
            {
                PutName(inst, _instruments[i].Name);
                Put16(inst, (ushort)instBag[i]);
            }

            PutName(inst, "EOI");
            Put16(inst, (ushort)ibagZones);

            var shdr = new List<byte>();
            for (int i = 0; i < _samples.Count; i++)
            {
                SampleSpec s = _samples[i];
                uint start = sampleStarts[i];
                uint length = s.Data.Length == 0 ? 1 : (uint)s.Data.Length;
                uint end = start + length - 1;
                uint loopEnd = s.EndLoopSet ? s.EndLoop : length - 1;
                PutName(shdr, s.Name);
                Put32(shdr, start);
                Put32(shdr, end);
                Put32(shdr, start + s.StartLoop);
                Put32(shdr, start + loopEnd);
                Put32(shdr, s.Rate);
                shdr.Add(s.Pitch);
                shdr.Add(unchecked((byte)s.Correction));
                Put16(shdr, (ushort)s.Link);
                Put16(shdr, (ushort)s.Type);
            }

            PutName(shdr, "EOS");
            shdr.AddRange(new byte[26]);

            int sdtaBody = ChunkTotal(smplBytes) + (sm24 ? ChunkTotal(sm24Bytes) : 0);
            int pdtaBody = ChunkTotal(phdr.Count) + ChunkTotal(pbag.Count) +
                           ChunkTotal(pmod.Count) + ChunkTotal(pgen.Count) +
                           ChunkTotal(inst.Count) + ChunkTotal(ibag.Count) +
                           ChunkTotal(imod.Count) + ChunkTotal(igen.Count) +
                           ChunkTotal(shdr.Count);
            int total = 12 + ListTotal(infoBody.Count) + ListTotal(sdtaBody) + ListTotal(pdtaBody);

            var output = new List<byte>(total);
            PutId(output, "RIFF");
            Put32(output, (uint)(total - 8));
            PutId(output, "sfbk");

            PutId(output, "LIST");
            Put32(output, (uint)(4 + infoBody.Count));
            PutId(output, "INFO");
            output.AddRange(infoBody);
            if (((4 + infoBody.Count) & 1) != 0)
            {
                output.Add(0);
            }

            PutId(output, "LIST");
            Put32(output, (uint)(4 + sdtaBody));
            PutId(output, "sdta");
            PutId(output, "smpl");
            Put32(output, (uint)smplBytes);
            foreach (SampleSpec s in _samples)
            {
                if (s.Data.Length == 0)
                {
                    output.Add(0);
                    output.Add(0);
                }
                else
                {
                    foreach (short v in s.Data)
                    {
                        Put16(output, unchecked((ushort)v));
                    }
                }

                output.AddRange(new byte[92]);
            }

            if (padded)
            {
                output.Add(0);
                output.Add(0);
            }

            if ((smplBytes & 1) != 0)
            {
                output.Add(0);
            }

            if (sm24)
            {
                PutId(output, "sm24");
                Put32(output, (uint)sm24Bytes);
                foreach (SampleSpec s in _samples)
                {
                    if (s.Data.Length == 0)
                    {
                        output.Add(0);
                    }
                    else
                    {
                        foreach (short v in s.Data)
                        {
                            output.Add((byte)(v & 0xFF));
                        }
                    }

                    output.AddRange(new byte[46]);
                }

                for (uint i = 0; i < sm24Extra; i++)
                {
                    output.Add(0);
                }

                if (padded)
                {
                    output.Add(0);
                }

                if ((sm24Bytes & 1) != 0)
                {
                    output.Add(0);
                }
            }

            if (((4 + sdtaBody) & 1) != 0)
            {
                output.Add(0);
            }

            PutId(output, "LIST");
            Put32(output, (uint)(4 + pdtaBody));
            PutId(output, "pdta");
            WriteChunk(output, "phdr", phdr);
            WriteChunk(output, "pbag", pbag);
            WriteChunk(output, "pmod", pmod);
            WriteChunk(output, "pgen", pgen);
            WriteChunk(output, "inst", inst);
            WriteChunk(output, "ibag", ibag);
            WriteChunk(output, "imod", imod);
            WriteChunk(output, "igen", igen);
            WriteChunk(output, "shdr", shdr);
            if (((4 + pdtaBody) & 1) != 0)
            {
                output.Add(0);
            }

            return output.ToArray();
        }

        private static void Put16(List<byte> v, ushort x)
        {
            v.Add((byte)(x & 0xFF));
            v.Add((byte)(x >> 8));
        }

        private static void Put32(List<byte> v, uint x)
        {
            v.Add((byte)(x & 0xFF));
            v.Add((byte)((x >> 8) & 0xFF));
            v.Add((byte)((x >> 16) & 0xFF));
            v.Add((byte)(x >> 24));
        }

        private static void PutName(List<byte> v, string name)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(name);
            int n = Math.Min(bytes.Length, 20);
            for (int i = 0; i < 20; i++)
            {
                v.Add(i < n ? bytes[i] : (byte)0);
            }
        }

        private static void PutInfoChunk(List<byte> body, string id, List<byte> value)
        {
            Span<char> id4 = stackalloc char[4] { ' ', ' ', ' ', ' ' };
            for (int i = 0; i < 4 && i < id.Length; i++)
            {
                id4[i] = id[i];
            }

            bool isVersion = id == "ifil" || id == "iver";
            if (!isVersion && (value.Count == 0 || value[^1] != 0))
            {
                value.Add(0);
            }

            if ((value.Count & 1) != 0)
            {
                value.Add(0);
            }

            foreach (char c in id4)
            {
                body.Add((byte)c);
            }

            Put32(body, (uint)value.Count);
            body.AddRange(value);
        }

        private static int ChunkTotal(int size) => 8 + size + (size & 1);

        private static int ListTotal(int body) => 8 + 4 + body + ((4 + body) & 1);

        private static void PutId(List<byte> v, string id)
        {
            for (int i = 0; i < 4; i++)
            {
                v.Add((byte)id[i]);
            }
        }

        private static void WriteChunk(List<byte> output, string id, List<byte> body)
        {
            PutId(output, id);
            Put32(output, (uint)body.Count);
            output.AddRange(body);
            if ((body.Count & 1) != 0)
            {
                output.Add(0);
            }
        }
    }

    public static ChunkLoc FindChunk(byte[] sf2, string id)
    {
        if (sf2.Length < 12 || !IdEquals(sf2, 0, "RIFF"))
        {
            return ChunkLoc.NotFound;
        }

        uint riffSize = BinaryPrimitives.ReadUInt32LittleEndian(sf2.AsSpan(4));
        if (riffSize + 8 > (ulong)sf2.Length || riffSize < 4)
        {
            return ChunkLoc.NotFound;
        }

        return WalkFind(sf2, 12, (int)riffSize - 4, id, 12) ?? ChunkLoc.NotFound;
    }

    public static byte[] ExtractChunk(byte[] sf2, string id)
    {
        ChunkLoc loc = FindChunk(sf2, id);
        if (!loc.Found)
        {
            return Array.Empty<byte>();
        }

        byte[] result = new byte[loc.Size];
        Array.Copy(sf2, loc.DataOffset, result, 0, loc.Size);
        return result;
    }

    public static bool WriteFile(string path, byte[] data)
    {
        try
        {
            File.WriteAllBytes(path, data);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static byte[] ReadFile(string path)
    {
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<byte>();
        }
    }

    public static bool MakeDir(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void RemoveFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static ChunkLoc? WalkFind(byte[] data, int start, int length, string id, int baseOffset)
    {
        int offset = 0;
        while (offset + 8 <= length)
        {
            int at = start + offset;
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 4));
            int dataAt = at + 8;
            int dataOff = offset + 8;
            if (size > (uint)(length - dataOff))
            {
                return null;
            }

            if (IdEquals(data, at, id))
            {
                return new ChunkLoc(true, baseOffset + offset, dataAt, (int)size);
            }

            if (IdEquals(data, at, "LIST") && size >= 4)
            {
                ChunkLoc? nested = WalkFind(data, dataAt + 4, (int)size - 4, id, baseOffset + dataOff + 4);
                if (nested is not null)
                {
                    return nested;
                }
            }

            offset = dataOff + (int)size + ((int)size & 1);
        }

        return null;
    }

    private static bool IdEquals(byte[] data, int offset, string id)
    {
        if (offset + 4 > data.Length)
        {
            return false;
        }

        for (int i = 0; i < 4; i++)
        {
            if (data[offset + i] != (byte)id[i])
            {
                return false;
            }
        }

        return true;
    }
}
