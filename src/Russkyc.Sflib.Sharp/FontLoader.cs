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

internal static class FontLoader
{
    internal const long MaxFileSize = 2L * 1024 * 1024 * 1024 - 1;

    private const int PhdrSize = 38;
    private const int BagSize = 4;
    private const int ModSize = 10;
    private const int GenSize = 4;
    private const int InstSize = 22;
    private const int ShdrSize = 46;

    public static FontData Load(ISoundFontSource source)
    {
        long length = GetLength(source);
        List<ChunkRef> top = ParseRiff(source, length, out long riffEnd);

        SoundFontWarnings warnings = SoundFontWarnings.None;
        if (length > riffEnd)
        {
            warnings |= SoundFontWarnings.TrailingData;
        }

        ChunkRef? infoList = FindList(source, top, ChunkIds.Info);
        ChunkRef? sdtaList = FindList(source, top, ChunkIds.Sdta);
        ChunkRef? pdtaList = FindList(source, top, ChunkIds.Pdta);
        if (infoList is null)
        {
            throw Fail(SoundFontStatus.FormatError, "missing LIST INFO chunk");
        }

        if (sdtaList is null)
        {
            throw Fail(SoundFontStatus.FormatError, "missing LIST sdta chunk");
        }

        if (pdtaList is null)
        {
            throw Fail(SoundFontStatus.FormatError, "missing LIST pdta chunk");
        }

        List<ChunkRef> info = WalkChunks(source, infoList.Value.Offset + 4, infoList.Value.Offset + infoList.Value.Size, "INFO");
        var rawList = new List<InfoRawEntry>(info.Count);
        bool haveIfil = false;
        bool haveIver = false;
        uint ifilMajor = 0;
        uint ifilMinor = 0;
        uint iverMajor = 0;
        uint iverMinor = 0;
        int infoFieldCount = 0;
        foreach (ChunkRef chunk in info)
        {
            byte[] value = new byte[chunk.Size];
            if (chunk.Size > 0)
            {
                ReadExact(
                    source,
                    chunk.Offset,
                    value,
                    $"cannot read INFO field '{ChunkIds.ToString(chunk.Id)}'");
            }

            bool isVersion = chunk.Id == ChunkIds.Ifil || chunk.Id == ChunkIds.Iver;
            rawList.Add(new InfoRawEntry(chunk.Id, value, isVersion));
            if (isVersion)
            {
                if (value.Length < 4)
                {
                    throw Fail(SoundFontStatus.FormatError, $"{ChunkIds.ToString(chunk.Id)} is shorter than 4 bytes");
                }

                uint major = BinaryPrimitives.ReadUInt16LittleEndian(value.AsSpan(0));
                uint minor = BinaryPrimitives.ReadUInt16LittleEndian(value.AsSpan(2));
                if (chunk.Id == ChunkIds.Ifil)
                {
                    haveIfil = true;
                    ifilMajor = major;
                    ifilMinor = minor;
                }
                else
                {
                    haveIver = true;
                    iverMajor = major;
                    iverMinor = minor;
                }
            }
            else
            {
                infoFieldCount++;
            }
        }

        if (!haveIfil)
        {
            throw Fail(SoundFontStatus.FormatError, "INFO is missing ifil");
        }

        if (ifilMajor != 2)
        {
            throw Fail(SoundFontStatus.Unsupported, $"ifil major version {ifilMajor} is not supported (need 2)");
        }

        InfoRawEntry[] raw = rawList.ToArray();
        if (!TryFindInfo(raw, "isng", out _) || !TryFindInfo(raw, "INAM", out _))
        {
            warnings |= SoundFontWarnings.MissingInfo;
        }

        uint sfVersion = (ifilMajor << 8) | ifilMinor;
        uint romVersion = haveIver ? ((iverMajor << 8) | iverMinor) : 0;

        List<ChunkRef> sdta = WalkChunks(source, sdtaList.Value.Offset + 4, sdtaList.Value.Offset + sdtaList.Value.Size, "sdta");
        ChunkRef? smpl = FindChunk(sdta, ChunkIds.Smpl);
        if (smpl is null)
        {
            throw Fail(SoundFontStatus.FormatError, "sdta is missing smpl");
        }

        if ((smpl.Value.Size & 1) != 0)
        {
            throw Fail(SoundFontStatus.FormatError, "smpl size is not a multiple of 2");
        }

        long smplOffset = smpl.Value.Offset;
        uint smplBytes = smpl.Value.Size;
        uint smplWords = smplBytes / 2;
        bool hasSm24 = false;
        long sm24Offset = 0;
        uint sm24Bytes = 0;
        ChunkRef? sm24 = FindChunk(sdta, ChunkIds.Sm24);
        if (sm24 is not null && sm24.Value.Size == smplWords)
        {
            hasSm24 = true;
            sm24Offset = sm24.Value.Offset;
            sm24Bytes = sm24.Value.Size;
        }

        List<ChunkRef> pdta = WalkChunks(source, pdtaList.Value.Offset + 4, pdtaList.Value.Offset + pdtaList.Value.Size, "pdta");
        ChunkRef? phdr = FindChunk(pdta, ChunkIds.Phdr);
        ChunkRef? pbag = FindChunk(pdta, ChunkIds.Pbag);
        ChunkRef? pmod = FindChunk(pdta, ChunkIds.Pmod);
        ChunkRef? pgen = FindChunk(pdta, ChunkIds.Pgen);
        ChunkRef? inst = FindChunk(pdta, ChunkIds.Inst);
        ChunkRef? ibag = FindChunk(pdta, ChunkIds.Ibag);
        ChunkRef? imod = FindChunk(pdta, ChunkIds.Imod);
        ChunkRef? igen = FindChunk(pdta, ChunkIds.Igen);
        ChunkRef? shdr = FindChunk(pdta, ChunkIds.Shdr);

        int nPhdr = TableCount(phdr, PhdrSize, 1, "phdr");
        int nPbag = TableCount(pbag, BagSize, 1, "pbag");
        int nPmod = TableCount(pmod, ModSize, 0, "pmod");
        int nPgen = TableCount(pgen, GenSize, 0, "pgen");
        int nInst = TableCount(inst, InstSize, 1, "inst");
        int nIbag = TableCount(ibag, BagSize, 1, "ibag");
        int nImod = TableCount(imod, ModSize, 0, "imod");
        int nIgen = TableCount(igen, GenSize, 0, "igen");
        int nShdr = TableCount(shdr, ShdrSize, 1, "shdr");

        byte[] phdrData = LoadTable(source, phdr!.Value);
        byte[] pbagData = LoadTable(source, pbag!.Value);
        byte[] pmodData = LoadTable(source, pmod!.Value);
        byte[] pgenData = LoadTable(source, pgen!.Value);
        byte[] instData = LoadTable(source, inst!.Value);
        byte[] ibagData = LoadTable(source, ibag!.Value);
        byte[] imodData = LoadTable(source, imod!.Value);
        byte[] igenData = LoadTable(source, igen!.Value);
        byte[] shdrData = LoadTable(source, shdr!.Value);

        if (!StartsWith(phdrData, phdrData.Length - PhdrSize, 'E', 'O', 'P'))
        {
            throw Fail(SoundFontStatus.FormatError, "last phdr record is not EOP");
        }

        if (!StartsWith(instData, instData.Length - InstSize, 'E', 'O', 'I'))
        {
            throw Fail(SoundFontStatus.FormatError, "last inst record is not EOI");
        }

        if (!StartsWith(shdrData, shdrData.Length - ShdrSize, 'E', 'O', 'S'))
        {
            throw Fail(SoundFontStatus.FormatError, "last shdr record is not EOS");
        }

        CheckBagTable(pbagData, nPgen, nPmod, "pbag");
        CheckBagTable(ibagData, nIgen, nImod, "ibag");
        CheckRecordBags(phdrData, PhdrSize, 24, nPbag, "phdr");
        CheckRecordBags(instData, InstSize, 20, nIbag, "inst");

        ValidateZonesAndSamples(
            phdrData,
            pbagData,
            pgenData,
            instData,
            ibagData,
            igenData,
            shdrData,
            nPhdr,
            nInst,
            nShdr,
            smplWords,
            ref warnings);

        (uint[] bankNumbers, int[] bankFirst, int[] bankCount) = BuildBanks(phdrData, nPhdr);

        SoundFontInfo fontInfo = BuildInfo(raw, sfVersion, romVersion, warnings);

        return new FontData
        {
            Source = source,
            InfoRaw = raw,
            Info = fontInfo,
            Phdr = phdrData,
            Pbag = pbagData,
            Pmod = pmodData,
            Pgen = pgenData,
            Inst = instData,
            Ibag = ibagData,
            Imod = imodData,
            Igen = igenData,
            Shdr = shdrData,
            BankNumbers = bankNumbers,
            BankPresetFirst = bankFirst,
            BankPresetCount = bankCount,
            InfoFieldCount = infoFieldCount,
            RiffEnd = riffEnd,
            SmplOffset = smplOffset,
            SmplBytes = smplBytes,
            SmplWords = smplWords,
            HasSm24 = hasSm24,
            Sm24Offset = sm24Offset,
            Sm24Bytes = sm24Bytes,
        };
    }

    internal static long GetLength(ISoundFontSource source)
    {
        long length;
        try
        {
            length = source.Length;
        }
        catch (Exception)
        {
            throw Fail(SoundFontStatus.IoError, "cannot determine source size");
        }

        if (length < 0)
        {
            throw Fail(SoundFontStatus.IoError, "cannot determine source size");
        }

        if (length > MaxFileSize)
        {
            throw Fail(SoundFontStatus.TooLarge, "source is larger than 2 GiB - 1");
        }

        return length;
    }

    internal static void ReadExact(ISoundFontSource source, long offset, Span<byte> destination, string errorMessage)
    {
        int done = 0;
        while (done < destination.Length)
        {
            int got;
            try
            {
                got = source.Read(offset + done, destination[done..]);
            }
            catch (SoundFontException)
            {
                throw;
            }
            catch (Exception)
            {
                throw Fail(SoundFontStatus.IoError, errorMessage);
            }

            if (got < 0 || got > destination.Length - done)
            {
                throw Fail(SoundFontStatus.IoError, errorMessage);
            }

            if (got == 0)
            {
                throw Fail(SoundFontStatus.IoError, errorMessage);
            }

            done += got;
        }
    }

    internal static SoundFontException Fail(SoundFontStatus status, string message) => new(status, message);

    internal static ushort Rd16(byte[] data, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));

    internal static uint Rd32(byte[] data, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));

    internal static bool TryFindInfo(InfoRawEntry[] raw, string id, out string? value)
    {
        foreach (InfoRawEntry entry in raw)
        {
            if (entry.IsVersion)
            {
                continue;
            }

            bool same = true;
            for (int i = 0; i < 4; i++)
            {
                char a = ChunkIds.ByteAt(entry.Id, i);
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
                    same = false;
                    break;
                }
            }

            if (same)
            {
                value = TextDecode.DecodeInfoValue(entry.Value);
                return true;
            }
        }

        value = null;
        return false;
    }

    private static List<ChunkRef> ParseRiff(ISoundFontSource source, long length, out long end)
    {
        if (length < 12)
        {
            throw Fail(SoundFontStatus.Truncated, "file is too small for a RIFF header");
        }

        Span<byte> header = stackalloc byte[12];
        ReadExact(source, 0, header, "cannot read RIFF header");
        if (ChunkIds.Pack(header) != ChunkIds.Riff)
        {
            throw Fail(SoundFontStatus.FormatError, "missing RIFF signature");
        }

        uint riffSize = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (riffSize < 4)
        {
            throw Fail(SoundFontStatus.FormatError, $"RIFF chunk size {riffSize} is too small");
        }

        if (ChunkIds.Pack(header[8..]) != ChunkIds.Sfbk)
        {
            throw Fail(SoundFontStatus.FormatError, "RIFF form is not 'sfbk'");
        }

        end = (long)riffSize + 8;
        if (end > length)
        {
            throw Fail(SoundFontStatus.Truncated, "RIFF chunk extends past the source");
        }

        return WalkChunks(source, 12, end, "RIFF");
    }

    private static List<ChunkRef> WalkChunks(ISoundFontSource source, long start, long end, string what)
    {
        var result = new List<ChunkRef>();
        long offset = start;
        Span<byte> header = stackalloc byte[8];
        while (offset < end)
        {
            if (end - offset < 8)
            {
                throw Fail(SoundFontStatus.FormatError, $"{what} has {end - offset} trailing byte(s)");
            }

            ReadExact(source, offset, header, $"cannot read {what} chunk header");
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
            long dataOffset = offset + 8;
            long need = (long)size + (size & 1u);
            if (need > end - dataOffset)
            {
                throw Fail(
                    SoundFontStatus.Truncated,
                    $"{what} chunk '{ChunkIds.ToString(ChunkIds.Pack(header))}' at {offset} declares {size} bytes, past the end");
            }

            result.Add(new ChunkRef(ChunkIds.Pack(header), dataOffset, size));
            offset = dataOffset + need;
        }

        return result;
    }

    private static ChunkRef? FindChunk(List<ChunkRef> chunks, uint id)
    {
        foreach (ChunkRef chunk in chunks)
        {
            if (chunk.Id == id)
            {
                return chunk;
            }
        }

        return null;
    }

    private static ChunkRef? FindList(ISoundFontSource source, List<ChunkRef> chunks, uint type)
    {
        Span<byte> typeBytes = stackalloc byte[4];
        foreach (ChunkRef chunk in chunks)
        {
            if (chunk.Id != ChunkIds.List)
            {
                continue;
            }

            if (chunk.Size < 4)
            {
                throw Fail(SoundFontStatus.FormatError, "LIST chunk is shorter than its type");
            }

            ReadExact(source, chunk.Offset, typeBytes, "cannot read LIST type");
            if (ChunkIds.Pack(typeBytes) == type)
            {
                return chunk;
            }
        }

        return null;
    }

    private static int TableCount(ChunkRef? chunk, int recordSize, int minimum, string name)
    {
        if (chunk is null)
        {
            throw Fail(SoundFontStatus.FormatError, $"pdta is missing the {name} table");
        }

        if (chunk.Value.Size % (uint)recordSize != 0)
        {
            throw Fail(SoundFontStatus.FormatError, $"{name} size {chunk.Value.Size} is not a multiple of {recordSize}");
        }

        int count = (int)(chunk.Value.Size / (uint)recordSize);
        if (count < minimum)
        {
            throw Fail(SoundFontStatus.FormatError, $"{name} has only {count} record(s)");
        }

        return count;
    }

    private static byte[] LoadTable(ISoundFontSource source, ChunkRef chunk)
    {
        if (chunk.Size == 0)
        {
            return Array.Empty<byte>();
        }

        byte[] data = new byte[chunk.Size];
        ReadExact(source, chunk.Offset, data, "cannot read table data");
        return data;
    }

    private static bool StartsWith(byte[] data, int offset, char a, char b, char c) =>
        data[offset] == (byte)a && data[offset + 1] == (byte)b && data[offset + 2] == (byte)c;

    private static void CheckBagTable(byte[] bags, int genCount, int modCount, string name)
    {
        int count = bags.Length / BagSize;
        int prevGen = 0;
        int prevMod = 0;
        for (int i = 0; i < count; i++)
        {
            int genIdx = Rd16(bags, i * BagSize);
            int modIdx = Rd16(bags, (i * BagSize) + 2);
            if (genIdx > genCount || modIdx > modCount)
            {
                throw Fail(SoundFontStatus.FormatError, $"{name}[{i}] points outside its generator table");
            }

            if (i > 0 && (genIdx < prevGen || modIdx < prevMod))
            {
                throw Fail(SoundFontStatus.FormatError, $"{name} indices are not non-decreasing");
            }

            prevGen = genIdx;
            prevMod = modIdx;
        }

        int lastGen = Rd16(bags, ((count - 1) * BagSize));
        int lastMod = Rd16(bags, ((count - 1) * BagSize) + 2);
        bool genOk = lastGen == genCount || (genCount > 0 && lastGen == genCount - 1);
        bool modOk = lastMod == modCount || (modCount > 0 && lastMod == modCount - 1);
        if (!genOk || !modOk)
        {
            throw Fail(SoundFontStatus.FormatError, $"{name} terminal bag does not match table sizes");
        }
    }

    private static void CheckRecordBags(byte[] records, int recordSize, int bagOffset, int bagCount, string name)
    {
        if (bagCount == 0)
        {
            throw Fail(SoundFontStatus.FormatError, $"{name} table is empty");
        }

        int count = records.Length / recordSize;
        int prev = 0;
        int last = 0;
        for (int i = 0; i < count; i++)
        {
            int bagIdx = Rd16(records, (i * recordSize) + bagOffset);
            if (bagIdx >= bagCount)
            {
                throw Fail(SoundFontStatus.FormatError, $"{name}[{i}] points outside its bag table");
            }

            if (i > 0 && bagIdx < prev)
            {
                throw Fail(SoundFontStatus.FormatError, $"{name} bag indices are not non-decreasing");
            }

            prev = bagIdx;
            last = bagIdx;
        }

        if (last != bagCount - 1)
        {
            throw Fail(SoundFontStatus.FormatError, $"{name} terminal record does not point at the terminal bag");
        }
    }

    private static void ValidateZonesAndSamples(
        byte[] phdr,
        byte[] pbag,
        byte[] pgen,
        byte[] inst,
        byte[] ibag,
        byte[] igen,
        byte[] shdr,
        int nPhdr,
        int nInst,
        int nShdr,
        uint smplWords,
        ref SoundFontWarnings warnings)
    {
        uint[] seen = ArrayPool<uint>.Shared.Rent(65536);
        try
        {
            seen.AsSpan().Clear();
            uint stamp = 0;

            for (int p = 0; p + 1 < nPhdr; p++)
            {
                int begin = Rd16(phdr, (p * PhdrSize) + 24);
                int end = Rd16(phdr, ((p + 1) * PhdrSize) + 24);
                for (int z = begin; z < end; z++)
                {
                    bool local = false;
                    int g0 = Rd16(pbag, z * BagSize);
                    int g1 = Rd16(pbag, (z + 1) * BagSize);
                    ScanZone(pgen, g0, g1, seen, ref stamp, ref warnings);
                    for (int g = g0; g < g1; g++)
                    {
                        uint op = Rd16(pgen, g * GenSize);
                        uint amount = Rd16(pgen, (g * GenSize) + 2);
                        if (op == 41)
                        {
                            if (amount >= (uint)(nInst - 1))
                            {
                                throw Fail(SoundFontStatus.FormatError, $"preset zone {z} references instrument {amount} out of range");
                            }

                            local = true;
                        }
                        else if (op == 53)
                        {
                            if (amount >= (uint)(nShdr - 1))
                            {
                                throw Fail(SoundFontStatus.FormatError, $"preset zone {z} references sample {amount} out of range");
                            }
                        }
                    }

                    if (!local && z != begin)
                    {
                        throw Fail(SoundFontStatus.FormatError, "preset global zone is not first");
                    }
                }
            }

            for (int i = 0; i + 1 < nInst; i++)
            {
                int begin = Rd16(inst, (i * InstSize) + 20);
                int end = Rd16(inst, ((i + 1) * InstSize) + 20);
                for (int z = begin; z < end; z++)
                {
                    bool local = false;
                    int g0 = Rd16(ibag, z * BagSize);
                    int g1 = Rd16(ibag, (z + 1) * BagSize);
                    ScanZone(igen, g0, g1, seen, ref stamp, ref warnings);
                    for (int g = g0; g < g1; g++)
                    {
                        uint op = Rd16(igen, g * GenSize);
                        uint amount = Rd16(igen, (g * GenSize) + 2);
                        if (op == 53)
                        {
                            if (amount >= (uint)(nShdr - 1))
                            {
                                throw Fail(SoundFontStatus.FormatError, $"instrument zone {z} references sample {amount} out of range");
                            }

                            local = true;
                        }
                        else if (op == 41)
                        {
                            if (amount >= (uint)(nInst - 1))
                            {
                                throw Fail(SoundFontStatus.FormatError, $"instrument zone {z} references instrument {amount} out of range");
                            }
                        }
                    }

                    if (!local && z != begin)
                    {
                        throw Fail(SoundFontStatus.FormatError, "instrument global zone is not first");
                    }
                }
            }
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(seen);
        }

        for (int i = 0; i + 1 < nShdr; i++)
        {
            int offset = i * ShdrSize;
            uint start = Rd32(shdr, offset + 20);
            uint endValue = Rd32(shdr, offset + 24);
            uint startLoop = Rd32(shdr, offset + 28);
            uint endLoop = Rd32(shdr, offset + 32);
            uint link = Rd16(shdr, offset + 42);
            uint type = Rd16(shdr, offset + 44);
            if (start > endValue || endValue >= smplWords)
            {
                string sampleName = TextDecode.DecodeName(shdr.AsSpan(offset, 20));
                throw Fail(SoundFontStatus.FormatError, $"sample {i} ('{sampleName}') end {endValue} is beyond smpl");
            }

            if (startLoop >= smplWords || endLoop >= smplWords || startLoop < start)
            {
                string sampleName = TextDecode.DecodeName(shdr.AsSpan(offset, 20));
                throw Fail(SoundFontStatus.FormatError, $"sample {i} ('{sampleName}') has a loop point outside its range");
            }

            if (startLoop > endLoop)
            {
                warnings |= SoundFontWarnings.ReversedLoop;
            }

            if ((type is 2 or 4 or 8) && link >= (uint)(nShdr - 1))
            {
                warnings |= SoundFontWarnings.LinkCleared;
            }
        }
    }

    private static void ScanZone(byte[] gens, int g0, int g1, uint[] seen, ref uint stamp, ref SoundFontWarnings warnings)
    {
        stamp++;
        for (int g = g0; g < g1; g++)
        {
            uint op = Rd16(gens, g * GenSize);
            if (seen[op] == stamp)
            {
                warnings |= SoundFontWarnings.DuplicateGenerator;
            }
            else
            {
                seen[op] = stamp;
            }
        }
    }

    private static (uint[] BankNumbers, int[] BankFirst, int[] BankCount) BuildBanks(byte[] phdr, int nPhdr)
    {
        int presetCount = nPhdr - 1;
        if (presetCount <= 0)
        {
            return (Array.Empty<uint>(), Array.Empty<int>(), Array.Empty<int>());
        }

        uint[] numbers = new uint[presetCount];
        for (int i = 0; i < presetCount; i++)
        {
            numbers[i] = Rd16(phdr, (i * PhdrSize) + 22);
        }

        Array.Sort(numbers);
        int distinct = 0;
        for (int i = 0; i < numbers.Length; i++)
        {
            if (i == 0 || numbers[i] != numbers[i - 1])
            {
                numbers[distinct++] = numbers[i];
            }
        }

        if (distinct != numbers.Length)
        {
            Array.Resize(ref numbers, distinct);
        }

        int[] first = new int[distinct];
        int[] count = new int[distinct];
        for (int b = 0; b < distinct; b++)
        {
            uint bank = numbers[b];
            for (int i = 0; i < presetCount; i++)
            {
                if (Rd16(phdr, (i * PhdrSize) + 22) == bank)
                {
                    if (count[b] == 0)
                    {
                        first[b] = i;
                    }

                    count[b]++;
                }
            }
        }

        return (numbers, first, count);
    }

    private static SoundFontInfo BuildInfo(InfoRawEntry[] raw, uint sfVersion, uint romVersion, SoundFontWarnings warnings)
    {
        TryFindInfo(raw, "INAM", out string? name);
        TryFindInfo(raw, "isng", out string? sampleEngine);
        TryFindInfo(raw, "irom", out string? romName);
        TryFindInfo(raw, "IPRD", out string? product);
        TryFindInfo(raw, "ICOP", out string? copyright);
        TryFindInfo(raw, "IENG", out string? engineer);
        TryFindInfo(raw, "ISFT", out string? software);
        TryFindInfo(raw, "ICMT", out string? comment);
        TryFindInfo(raw, "ICRD", out string? createDate);
        return new SoundFontInfo
        {
            Name = name,
            SampleEngine = sampleEngine,
            RomName = romName,
            Product = product,
            Copyright = copyright,
            Engineer = engineer,
            Software = software,
            Comment = comment,
            CreateDate = createDate,
            SfVersion = sfVersion,
            RomVersion = romVersion,
            Warnings = warnings,
        };
    }
}
