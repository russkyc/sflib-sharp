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
using Microsoft.Win32.SafeHandles;

namespace Russkyc.Sflib.Sharp;

public sealed class SoundFont : IDisposable
{
    private readonly FontData _data;
    private bool _disposed;

    private SoundFont(FontData data)
    {
        _data = data;
    }

    public SoundFontInfo Info
    {
        get
        {
            ThrowIfDisposed();
            return _data.Info;
        }
    }

    public int PresetCount
    {
        get
        {
            ThrowIfDisposed();
            return _data.PresetCount;
        }
    }

    public int InstrumentCount
    {
        get
        {
            ThrowIfDisposed();
            return _data.InstrumentCount;
        }
    }

    public int SampleCount
    {
        get
        {
            ThrowIfDisposed();
            return _data.SampleCount;
        }
    }

    public int BankCount
    {
        get
        {
            ThrowIfDisposed();
            return _data.BankCount;
        }
    }

    public int InfoFieldCount
    {
        get
        {
            ThrowIfDisposed();
            return _data.InfoFieldCount;
        }
    }

    public static SoundFont Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        SafeFileHandle handle = OpenPath(path);
        long length;
        try
        {
            length = HandleLength(handle);
        }
        catch
        {
            handle.Dispose();
            throw;
        }

        return LoadFromSource(new HandleSource(handle, true, length));
    }

    public static SoundFont Load(ReadOnlyMemory<byte> data) =>
        LoadFromSource(new MemorySource(data));

    public static SoundFont Load(SafeFileHandle handle, bool ownsHandle = false)
    {
        ArgumentNullException.ThrowIfNull(handle);
        long length;
        try
        {
            length = HandleLength(handle);
        }
        catch
        {
            if (ownsHandle)
            {
                handle.Dispose();
            }

            throw;
        }

        return LoadFromSource(new HandleSource(handle, ownsHandle, length));
    }

    public static SoundFont Load(Stream stream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek)
        {
            throw new ArgumentException("stream must be seekable", nameof(stream));
        }

        if (!stream.CanRead)
        {
            throw new ArgumentException("stream must be readable", nameof(stream));
        }

        long baseOffset;
        long length;
        try
        {
            baseOffset = stream.Position;
            length = stream.Length - baseOffset;
            if (length < 0)
            {
                throw new SoundFontException(SoundFontStatus.IoError, "cannot determine source size");
            }
        }
        catch (SoundFontException)
        {
            DisposeStreamOnFailure(stream, leaveOpen);
            throw;
        }
        catch (Exception)
        {
            DisposeStreamOnFailure(stream, leaveOpen);
            throw new SoundFontException(SoundFontStatus.IoError, "cannot determine source size");
        }

        return LoadFromSource(new StreamSource(stream, baseOffset, length, leaveOpen));
    }

    public static SoundFont Load(ISoundFontSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return LoadFromSource(source);
    }

    public static Task<SoundFont> LoadAsync(string path, CancellationToken cancellationToken = default) =>
        Task.Run(() => Load(path), cancellationToken);

    public static Task<SoundFont> LoadAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
        Task.Run(() => Load(data), cancellationToken);

    public static Task<SoundFont> LoadAsync(SafeFileHandle handle, bool ownsHandle = false, CancellationToken cancellationToken = default) =>
        Task.Run(() => Load(handle, ownsHandle), cancellationToken);

    public static Task<SoundFont> LoadAsync(Stream stream, bool leaveOpen = false, CancellationToken cancellationToken = default) =>
        Task.Run(() => Load(stream, leaveOpen), cancellationToken);

    public static Task<SoundFont> LoadAsync(ISoundFontSource source, CancellationToken cancellationToken = default) =>
        Task.Run(() => Load(source), cancellationToken);

    public static Task<RepairResult> RepairFileAsync(string path, bool truncate = false, CancellationToken cancellationToken = default) =>
        Task.Run(() => RepairFile(path, truncate), cancellationToken);

    public static RepairResult RepairFile(string path, bool truncate = false)
    {
        ArgumentNullException.ThrowIfNull(path);
        SafeFileHandle handle = OpenPath(path);
        long stored;
        try
        {
            stored = HandleLength(handle);
        }
        catch
        {
            handle.Dispose();
            throw;
        }

        var source = new HandleSource(handle, true, stored);
        long declaredEnd;
        try
        {
            FontData data = FontLoader.Load(source);
            declaredEnd = data.RiffEnd;
            if (stored == declaredEnd)
            {
                return new RepairResult(RepairState.Clean, (ulong)declaredEnd, (ulong)stored);
            }

            if (stored < declaredEnd)
            {
                throw new SoundFontException(SoundFontStatus.Truncated, "stored size is smaller than the declared RIFF end");
            }

            if (stored != 2 * declaredEnd)
            {
                throw new SoundFontException(SoundFontStatus.TrailingData, "trailing data is not a complete second copy");
            }

            CompareCopies(source, declaredEnd);
            if (!truncate)
            {
                return new RepairResult(RepairState.Duplicate, (ulong)declaredEnd, (ulong)stored);
            }
        }
        finally
        {
            source.Dispose();
        }

        TruncateFile(path, declaredEnd);

        SafeFileHandle repairedHandle;
        try
        {
            repairedHandle = OpenPath(path);
        }
        catch (SoundFontException ex)
        {
            throw new SoundFontException(ex.Status, "file was truncated but the repaired file failed to load");
        }

        try
        {
            long repairedLength = HandleLength(repairedHandle);
            var repairedSource = new HandleSource(repairedHandle, true, repairedLength);
            try
            {
                FontLoader.Load(repairedSource);
            }
            finally
            {
                repairedSource.Dispose();
            }
        }
        catch (SoundFontException ex)
        {
            throw new SoundFontException(ex.Status, "file was truncated but the repaired file failed to load");
        }

        return new RepairResult(RepairState.Repaired, (ulong)declaredEnd, (ulong)stored);
    }

    public SoundFontInfoField GetInfoField(int index)
    {
        ThrowIfDisposed();
        if ((uint)index >= (uint)_data.InfoFieldCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        int remaining = index;
        foreach (InfoRawEntry entry in _data.InfoRaw)
        {
            if (entry.IsVersion)
            {
                continue;
            }

            if (remaining == 0)
            {
                return new SoundFontInfoField(TextDecode.DecodeId(entry.Id), TextDecode.DecodeInfoValue(entry.Value));
            }

            remaining--;
        }

        throw new ArgumentOutOfRangeException(nameof(index));
    }

    public SoundFontPreset GetPreset(int index)
    {
        ThrowIfDisposed();
        if ((uint)index >= (uint)_data.PresetCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        int offset = index * 38;
        string name = TextDecode.DecodeName(_data.Phdr.AsSpan(offset, 20));
        uint program = Rd16(_data.Phdr, offset + 20);
        uint bank = Rd16(_data.Phdr, offset + 22);
        int zoneFirst = Rd16(_data.Phdr, offset + 24);
        int nextZoneFirst = Rd16(_data.Phdr, offset + 38 + 24);
        return new SoundFontPreset(name, bank, program, zoneFirst, nextZoneFirst - zoneFirst);
    }

    public SoundFontInstrument GetInstrument(int index)
    {
        ThrowIfDisposed();
        if ((uint)index >= (uint)_data.InstrumentCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        int offset = index * 22;
        string name = TextDecode.DecodeName(_data.Inst.AsSpan(offset, 20));
        int zoneFirst = Rd16(_data.Inst, offset + 20);
        int nextZoneFirst = Rd16(_data.Inst, offset + 22 + 20);
        return new SoundFontInstrument(name, zoneFirst, nextZoneFirst - zoneFirst);
    }

    public SoundFontSample GetSample(int index)
    {
        ThrowIfDisposed();
        if ((uint)index >= (uint)_data.SampleCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        int offset = index * 46;
        byte[] shdr = _data.Shdr;
        return new SoundFontSample(
            TextDecode.DecodeName(shdr.AsSpan(offset, 20)),
            FontLoader.Rd32(shdr, offset + 20),
            FontLoader.Rd32(shdr, offset + 24),
            FontLoader.Rd32(shdr, offset + 28),
            FontLoader.Rd32(shdr, offset + 32),
            FontLoader.Rd32(shdr, offset + 36),
            shdr[offset + 40],
            unchecked((sbyte)shdr[offset + 41]),
            Rd16(shdr, offset + 42),
            Rd16(shdr, offset + 44));
    }

    public SoundFontBank GetBank(int index)
    {
        ThrowIfDisposed();
        if ((uint)index >= (uint)_data.BankCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return new SoundFontBank(_data.BankNumbers[index], _data.BankPresetFirst[index], _data.BankPresetCount[index]);
    }

    public SoundFontZone GetZone(SoundFontScope scope, int index)
    {
        ThrowIfDisposed();
        byte[] bags = BagsFor(scope, nameof(scope));
        int bagCount = bags.Length / 4;
        if ((uint)index >= (uint)(bagCount - 1))
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        int genFirst = Rd16(bags, index * 4);
        int genCount = Rd16(bags, (index * 4) + 4) - genFirst;
        int modFirst = Rd16(bags, (index * 4) + 2);
        int modCount = Rd16(bags, (index * 4) + 4 + 2) - modFirst;
        return new SoundFontZone(genFirst, genCount, modFirst, modCount);
    }

    public SoundFontGenerator GetGenerator(SoundFontScope scope, int index)
    {
        ThrowIfDisposed();
        byte[] gens = scope switch
        {
            SoundFontScope.Preset => _data.Pgen,
            SoundFontScope.Instrument => _data.Igen,
            _ => throw new ArgumentOutOfRangeException(nameof(scope)),
        };
        if ((uint)index >= (uint)(gens.Length / 4))
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        uint op = Rd16(gens, index * 4);
        uint amount = Rd16(gens, (index * 4) + 2);
        if (op is 43 or 44)
        {
            return new SoundFontGenerator(op, amount & 0xFF, amount >> 8);
        }

        return new SoundFontGenerator(op, amount, 0);
    }

    public SoundFontModulator GetModulator(SoundFontScope scope, int index)
    {
        ThrowIfDisposed();
        byte[] mods = scope switch
        {
            SoundFontScope.Preset => _data.Pmod,
            SoundFontScope.Instrument => _data.Imod,
            _ => throw new ArgumentOutOfRangeException(nameof(scope)),
        };
        if ((uint)index >= (uint)(mods.Length / 10))
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        int offset = index * 10;
        uint src = Rd16(mods, offset);
        uint dest = Rd16(mods, offset + 2);
        short amount = unchecked((short)Rd16(mods, offset + 4));
        uint amtSrc = Rd16(mods, offset + 6);
        uint trans = Rd16(mods, offset + 8);
        return new SoundFontModulator(dest, src, amtSrc, trans, amount);
    }

    public int? FindPreset(uint bank, uint program)
    {
        ThrowIfDisposed();
        for (int i = 0; i < _data.PresetCount; i++)
        {
            int offset = i * 38;
            if (Rd16(_data.Phdr, offset + 22) == bank && Rd16(_data.Phdr, offset + 20) == program)
            {
                return i;
            }
        }

        return null;
    }

    public int? FindPresetByName(string name)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(name);
        for (int i = 0; i < _data.PresetCount; i++)
        {
            string presetName = TextDecode.DecodeName(_data.Phdr.AsSpan(i * 38, 20));
            if (NameEquals(presetName, name))
            {
                return i;
            }
        }

        return null;
    }

    public uint[] GetPresetSampleRates(int presetIndex)
    {
        ThrowIfDisposed();
        if ((uint)presetIndex >= (uint)_data.PresetCount)
        {
            throw new ArgumentOutOfRangeException(nameof(presetIndex));
        }

        var found = new List<uint>();
        int zoneFirst = Rd16(_data.Phdr, (presetIndex * 38) + 24);
        int zoneEnd = Rd16(_data.Phdr, ((presetIndex + 1) * 38) + 24);
        for (int pz = zoneFirst; pz < zoneEnd; pz++)
        {
            int g0 = Rd16(_data.Pbag, pz * 4);
            int g1 = Rd16(_data.Pbag, (pz + 1) * 4);
            for (int g = g0; g < g1; g++)
            {
                if (Rd16(_data.Pgen, g * 4) != 41)
                {
                    continue;
                }

                int instrument = Rd16(_data.Pgen, (g * 4) + 2);
                if (instrument >= _data.InstrumentCount)
                {
                    continue;
                }

                int instZoneFirst = Rd16(_data.Inst, (instrument * 22) + 20);
                int instZoneEnd = Rd16(_data.Inst, ((instrument + 1) * 22) + 20);
                for (int iz = instZoneFirst; iz < instZoneEnd; iz++)
                {
                    int ig0 = Rd16(_data.Ibag, iz * 4);
                    int ig1 = Rd16(_data.Ibag, (iz + 1) * 4);
                    for (int ig = ig0; ig < ig1; ig++)
                    {
                        if (Rd16(_data.Igen, ig * 4) != 53)
                        {
                            continue;
                        }

                        int sample = Rd16(_data.Igen, (ig * 4) + 2);
                        if (sample < _data.SampleCount)
                        {
                            found.Add(FontLoader.Rd32(_data.Shdr, (sample * 46) + 36));
                        }
                    }
                }
            }
        }

        found.Sort();
        int distinct = 0;
        for (int i = 0; i < found.Count; i++)
        {
            if (distinct == 0 || found[i] != found[distinct - 1])
            {
                found[distinct++] = found[i];
            }
        }

        uint[] result = new uint[distinct];
        found.CopyTo(0, result, 0, distinct);
        return result;
    }

    public ulong EstimateSplitSize(int presetIndex, SplitOptions? options = null)
    {
        ThrowIfDisposed();
        return Splitter.Estimate(_data, presetIndex, options);
    }

    public SplitStatistics SplitToFile(int presetIndex, string path, SplitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(path);
        return Splitter.SplitToFile(_data, presetIndex, path, options, cancellationToken);
    }

    public SplitStatistics SplitToStream(int presetIndex, Stream destination, SplitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(destination);
        return Splitter.SplitToStream(_data, presetIndex, destination, options, cancellationToken);
    }

    public SplitMemoryResult SplitToMemory(int presetIndex, SplitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return Splitter.SplitToMemory(_data, presetIndex, options, cancellationToken);
    }

    public IReadOnlyList<SplitItemResult> SplitBatch(SplitOptions options, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(options);
        return Splitter.SplitBatch(_data, options, cancellationToken);
    }

    public Task<SplitStatistics> SplitToFileAsync(int presetIndex, string path, SplitOptions? options = null, CancellationToken cancellationToken = default) =>
        Task.Run(() => SplitToFile(presetIndex, path, options, cancellationToken), cancellationToken);

    public Task<SplitStatistics> SplitToStreamAsync(int presetIndex, Stream destination, SplitOptions? options = null, CancellationToken cancellationToken = default) =>
        Task.Run(() => SplitToStream(presetIndex, destination, options, cancellationToken), cancellationToken);

    public Task<SplitMemoryResult> SplitToMemoryAsync(int presetIndex, SplitOptions? options = null, CancellationToken cancellationToken = default) =>
        Task.Run(() => SplitToMemory(presetIndex, options, cancellationToken), cancellationToken);

    public Task<IReadOnlyList<SplitItemResult>> SplitBatchAsync(SplitOptions options, CancellationToken cancellationToken = default) =>
        Task.Run(() => SplitBatch(options, cancellationToken), cancellationToken);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _data.Source.Dispose();
    }

    private static SoundFont LoadFromSource(ISoundFontSource source)
    {
        try
        {
            FontData data = FontLoader.Load(source);
            return new SoundFont(data);
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    private static SafeFileHandle OpenPath(string path)
    {
        try
        {
            return File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception ex)
        {
            throw new SoundFontException(SoundFontStatus.IoError, $"cannot open '{path}': {ex.Message}");
        }
    }

    private static long HandleLength(SafeFileHandle handle)
    {
        try
        {
            return RandomAccess.GetLength(handle);
        }
        catch (Exception)
        {
            throw new SoundFontException(SoundFontStatus.IoError, "cannot determine source size");
        }
    }

    private static void DisposeStreamOnFailure(Stream stream, bool leaveOpen)
    {
        if (leaveOpen)
        {
            return;
        }

        try
        {
            stream.Dispose();
        }
        catch (Exception)
        {
            // Load failure disposal must not mask the original error.
        }
    }

    private static void TruncateFile(string path, long end)
    {
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
        }
        catch (Exception ex)
        {
            throw new SoundFontException(SoundFontStatus.IoError, $"cannot open '{path}' for truncation: {ex.Message}");
        }

        using (stream)
        {
            try
            {
                stream.SetLength(end);
            }
            catch (Exception ex)
            {
                throw new SoundFontException(SoundFontStatus.IoError, $"cannot truncate '{path}' to {end} byte(s): {ex.Message}");
            }
        }
    }

    private static void CompareCopies(ISoundFontSource source, long declaredEnd)
    {
        byte[] first = ArrayPool<byte>.Shared.Rent(65536);
        byte[] second = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            for (long offset = 0; offset < declaredEnd;)
            {
                int length = declaredEnd - offset < 65536 ? (int)(declaredEnd - offset) : 65536;
                FontLoader.ReadExact(source, offset, first.AsSpan(0, length), "cannot read the first copy");
                FontLoader.ReadExact(source, declaredEnd + offset, second.AsSpan(0, length), "cannot read the second copy");
                if (!first.AsSpan(0, length).SequenceEqual(second.AsSpan(0, length)))
                {
                    throw new SoundFontException(SoundFontStatus.TrailingData, "the second copy differs from the first");
                }

                offset += length;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(first);
            ArrayPool<byte>.Shared.Return(second);
        }
    }

    private byte[] BagsFor(SoundFontScope scope, string paramName) => scope switch
    {
        SoundFontScope.Preset => _data.Pbag,
        SoundFontScope.Instrument => _data.Ibag,
        _ => throw new ArgumentOutOfRangeException(paramName),
    };

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, nameof(SoundFont));

    private static ushort Rd16(byte[] data, int offset) => FontLoader.Rd16(data, offset);

    private static bool NameEquals(string a, string b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            char x = a[i];
            char y = b[i];
            if (x is >= 'A' and <= 'Z')
            {
                x = (char)(x - 'A' + 'a');
            }

            if (y is >= 'A' and <= 'Z')
            {
                y = (char)(y - 'A' + 'a');
            }

            if (x != y)
            {
                return false;
            }
        }

        return true;
    }
}
