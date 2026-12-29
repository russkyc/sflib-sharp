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

using Android.OS;
using Microsoft.Win32.SafeHandles;
using Russkyc.Sflib.Sharp;
using Russkyc.Sflib.Sharp.Tests;

namespace Russkyc.Sflib.Sharp.AndroidSmoke;

internal static class SmokeTests
{
    private static readonly List<string> Failures = new();
    private static int _checks;

    public static string Run(string filesDir)
    {
        Failures.Clear();
        _checks = 0;
        try
        {
            RunMemoryAndFile(filesDir);
            RunStream(filesDir, out byte[] memoryBytes);
            RunBorrowedHandle(filesDir);
            RunParcelFileDescriptor(filesDir);
            RunResampleAndConvert();
            RunCancellation(filesDir);
            RunDispose();
            _ = memoryBytes;
        }
        catch (Exception ex)
        {
            Failures.Add($"unhandled {ex.GetType().Name}: {ex.Message}");
        }

        string result = $"{_checks} checks, {Failures.Count} failure(s)";
        if (Failures.Count == 0)
        {
            return result;
        }

        return result + System.Environment.NewLine + string.Join(System.Environment.NewLine, Failures);
    }

    private static void RunMemoryAndFile(string filesDir)
    {
        byte[] bytes = BuildFont(rate: 48000, sampleCount: 4, sm24: false);
        using SoundFont font = SoundFont.Load(bytes);
        That(font.Info.Name == "TestFont", "memory info name");
        That(font.Info.SampleEngine == "EMU8000", "memory sample engine");
        That(font.PresetCount == 1, "preset count 1");
        SoundFontPreset preset = font.GetPreset(0);
        That(preset.Name == "P" && preset.Bank == 0 && preset.Program == 0, "preset fields");
        SoundFontSample sample = font.GetSample(0);
        That(sample.Start == 0 && sample.End == 3 && sample.SampleRate == 48000, "sample fields");
        uint[] rates = font.GetPresetSampleRates(0);
        That(rates.Length == 1 && rates[0] == 48000, "sample rates");

        SplitMemoryResult memory = font.SplitToMemory(0);
        That(font.EstimateSplitSize(0) == (ulong)memory.Data.Length, "estimate equals split size");
        That(memory.Statistics.KeptSamples == 1 && memory.Statistics.KeptInstruments == 1, "split counts");

        using SoundFont reparsed = SoundFont.Load(memory.Data);
        That(reparsed.PresetCount == 1 && reparsed.GetPreset(0).Name == "P", "memory split reparses");
        That(reparsed.Info.Name == "P", "split INAM is preset name");

        string path = Path.Combine(filesDir, "split.sf2");
        SplitStatistics fileStats = font.SplitToFile(0, path);
        That(fileStats == memory.Statistics, "file split stats equal memory");
        byte[] fileBytes = File.ReadAllBytes(path);
        That(fileBytes.AsSpan().SequenceEqual(memory.Data), "file bytes equal memory bytes");

        using SoundFont fromPath = SoundFont.Load(path);
        That(fromPath.GetPreset(0).Name == "P", "load(path) preset");
        That(fromPath.SampleCount == 1, "load(path) samples");
    }

    private static void RunStream(string filesDir, out byte[] memoryBytes)
    {
        string path = Path.Combine(filesDir, "split.sf2");
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read))
        {
            SoundFont font = SoundFont.Load(stream, leaveOpen: true);
            That(font.PresetCount == 1, "stream load preset");
            font.Dispose();
            That(stream.CanRead, "leaveOpen stream still usable");
            stream.Position = 0;
            That(stream.ReadByte() == 'R', "leaveOpen stream readable at start");
        }

        using SoundFont font2 = SoundFont.Load(Path.Combine(filesDir, "split.sf2"));
        SplitMemoryResult memory = font2.SplitToMemory(0);
        memoryBytes = memory.Data;

        var writeStream = new NonSeekableWriteStream();
        SplitStatistics stats = font2.SplitToStream(0, writeStream);
        That(stats == memory.Statistics, "non-seekable stream stats");
        That(
            writeStream.Written.ToArray().AsSpan().SequenceEqual(memoryBytes),
            "non-seekable stream bytes equal memory");
        That(writeStream.CanWrite, "non-seekable dest not disposed");
    }

    private static void RunBorrowedHandle(string filesDir)
    {
        string path = Path.Combine(filesDir, "split.sf2");
        var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        SoundFont font = SoundFont.Load(handle, ownsHandle: false);
        That(font.PresetCount == 1, "borrowed handle load");
        font.Dispose();
        That(!handle.IsClosed, "borrowed handle stays open");
        handle.Dispose();
        That(handle.IsClosed, "borrowed handle manual dispose");
    }

    private static void RunParcelFileDescriptor(string filesDir)
    {
        string path = Path.Combine(filesDir, "split.sf2");
        var javaFile = new Java.IO.File(path);
        using ParcelFileDescriptor? descriptor =
            ParcelFileDescriptor.Open(javaFile, ParcelFileMode.ReadOnly);
        That(descriptor is not null, "parcel descriptor opened");
        if (descriptor is null)
        {
            return;
        }

        That(descriptor.Fd >= 0, "parcel descriptor fd valid");
        var handle = new SafeFileHandle((IntPtr)descriptor.Fd, ownsHandle: false);
        SoundFont font = SoundFont.Load(handle, ownsHandle: false);
        That(font.PresetCount == 1, "parcel fd load");
        font.Dispose();
        That(!handle.IsClosed, "parcel borrowed handle stays open");
        That(descriptor.StatSize >= 0, "parcel descriptor still usable");
        That(descriptor.FileDescriptor?.Valid() == true, "parcel file descriptor valid");
    }

    private static void RunResampleAndConvert()
    {
        byte[] resampleBytes = BuildFont(rate: 96000, sampleCount: 2000, sm24: false);
        using SoundFont resampleFont = SoundFont.Load(resampleBytes);
        var resampleOpts = new SplitOptions { Resample = true, TargetSampleRate = 48000 };
        SplitMemoryResult resampled = resampleFont.SplitToMemory(0, resampleOpts);
        That(
            (resampled.Statistics.Warnings & SoundFontWarnings.Resampled) != 0,
            "resample warning set");
        using SoundFont resampleOut = SoundFont.Load(resampled.Data);
        SoundFontSample sample = resampleOut.GetSample(0);
        That(sample.SampleRate == 48000, "resampled rate 48000");
        That(sample.End - sample.Start + 1 == 1000, "resampled word count 1000");

        byte[] convertBytes = BuildFont(rate: 44100, sampleCount: 2000, sm24: true);
        using SoundFont convertFont = SoundFont.Load(convertBytes);
        var convertOpts = new SplitOptions { To16Bit = true, Dither = true };
        SplitMemoryResult converted = convertFont.SplitToMemory(0, convertOpts);
        That(
            (converted.Statistics.Warnings & SoundFontWarnings.TruncatedTo16Bit) != 0,
            "truncated16 warning set");
        That(!Fixtures.FindChunk(converted.Data, "sm24").Found, "converted output has no sm24");
        using SoundFont convertOut = SoundFont.Load(converted.Data);
        That(convertOut.SampleCount == 1, "converted output reparses");
    }

    private static void RunCancellation(string filesDir)
    {
        byte[] bytes = BuildFont(rate: 48000, sampleCount: 4, sm24: false);
        using SoundFont font = SoundFont.Load(bytes);

        using var preCancelled = new CancellationTokenSource();
        preCancelled.Cancel();
        Throws<global::System.OperationCanceledException>(
            () => font.SplitToMemory(0, null, preCancelled.Token),
            "pre-cancelled split throws OCE");

        string path = Path.Combine(filesDir, "cancelled.sf2");
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress(() => cts.Cancel());
        var opts = new SplitOptions { Progress = progress };
        Throws<global::System.OperationCanceledException>(
            () => font.SplitToFile(0, path, opts, cts.Token),
            "progress cancel throws OCE");
        That(!File.Exists(path), "progress cancel deletes incomplete file");
    }

    private static void RunDispose()
    {
        byte[] bytes = BuildFont(rate: 48000, sampleCount: 4, sm24: false);
        SoundFont font = SoundFont.Load(bytes);
        font.Dispose();
        font.Dispose();
        That(true, "double dispose safe");
        Throws<ObjectDisposedException>(() => font.GetPreset(0), "disposed use throws");
    }

    private static byte[] BuildFont(uint rate, int sampleCount, bool sm24)
    {
        var builder = new Fixtures.Builder();
        var data = new short[sampleCount];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (short)(i + 1);
        }

        var spec = new Fixtures.SampleSpec { Name = "S", Data = data, Rate = rate };
        uint sample = builder.AddSample(spec);
        var instrumentZone = new Fixtures.Zone();
        instrumentZone.Gens.Add(Fixtures.G(53, sample));
        uint instrument = builder.AddInstrument("I", new[] { instrumentZone });
        var presetZone = new Fixtures.Zone();
        presetZone.Gens.Add(Fixtures.G(41, instrument));
        builder.AddPreset(0, 0, "P", new[] { presetZone });
        return builder.Build(sm24);
    }

    private static void That(bool condition, string name)
    {
        _checks++;
        if (!condition)
        {
            Failures.Add(name);
        }
    }

    private static void Throws<T>(Action action, string name)
        where T : Exception
    {
        _checks++;
        try
        {
            action();
            Failures.Add(name + " (no exception)");
        }
        catch (T)
        {
        }
        catch (Exception ex)
        {
            Failures.Add($"{name} (got {ex.GetType().Name})");
        }
    }

    private sealed class SyncProgress : IProgress<SplitProgress>
    {
        private readonly Action _onReport;

        public SyncProgress(Action onReport)
        {
            _onReport = onReport;
        }

        public void Report(SplitProgress value) => _onReport();
    }

    private sealed class NonSeekableWriteStream : Stream
    {
        private readonly MemoryStream _inner = new();

        public MemoryStream Written => _inner;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => _inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            _inner.Write(buffer, offset, count);

        public override void Write(ReadOnlySpan<byte> buffer) => _inner.Write(buffer);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
