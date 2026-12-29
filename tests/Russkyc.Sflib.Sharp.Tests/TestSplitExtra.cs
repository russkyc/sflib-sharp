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

using Russkyc.Sflib.Sharp;

namespace Russkyc.Sflib.Sharp.Tests;

internal static class TestSplitExtra
{
    public static void Run(string dir)
    {
        byte[] bytes = BuildFont();
        SoundFont? font = null;
        try
        {
            font = SoundFont.Load(bytes);
            Check.That(true, "extra font loads");
        }
        catch (Exception ex)
        {
            Check.RecordFailure($"extra font load failed: {ex.Message}");
            return;
        }

        using (font)
        {
            SplitMemoryResult memory = font.SplitToMemory(0);
            Check.That(font.EstimateSplitSize(0) == (ulong)memory.Data.Length, "extra estimate equals memory size");

            {
                using var stream = new NonSeekableWriteStream();
                SplitStatistics stats = font.SplitToStream(0, stream);
                Check.That(stats == memory.Statistics, "non-seekable stream stats equal");
                Check.That(
                    stream.Written.ToArray().AsSpan().SequenceEqual(memory.Data),
                    "non-seekable stream bytes equal");
                Check.That(stream.CanWrite, "destination stream not disposed");
                stream.WriteByte(0xAB);
                Check.That(true, "destination stream still writable");
            }

            {
                var reports = new List<SplitProgress>();
                var progress = new SyncProgress(p => reports.Add(p));
                var opts = new SplitOptions { Progress = progress };
                font.SplitToMemory(0, opts);
                Check.That(reports.Count > 0, "progress reported");
                SplitProgress last = reports[^1];
                Check.That(last.Done == 1000 && last.Total == 1000, "final progress 1000/1000");
                bool totalsOk = true;
                foreach (SplitProgress p in reports)
                {
                    if (p.Total != 1000)
                    {
                        totalsOk = false;
                    }
                }

                Check.That(totalsOk, "progress totals are 1000");
            }

            {
                using var cts = new CancellationTokenSource();
                string path = Path.Combine(dir, "cancel_file.sf2");
                Fixtures.RemoveFile(path);
                var progress = new SyncProgress(_ => cts.Cancel());
                var opts = new SplitOptions { Progress = progress };
                Check.Throws<OperationCanceledException>(
                    () => font.SplitToFile(0, path, opts, cts.Token),
                    "cancel in progress SplitToFile throws OCE");
                Check.That(!File.Exists(path), "cancelled SplitToFile deletes partial");
            }

            {
                using var cts = new CancellationTokenSource();
                var progress = new SyncProgress(_ => cts.Cancel());
                var opts = new SplitOptions { Progress = progress };
                Check.Throws<OperationCanceledException>(
                    () => font.SplitToMemory(0, opts, cts.Token),
                    "cancel in progress SplitToMemory throws OCE");
            }

            {
                string outDir = Path.Combine(dir, "batch_precancel");
                Directory.CreateDirectory(outDir);
                using var cts = new CancellationTokenSource();
                cts.Cancel();
                int calls = 0;
                var progress = new SyncProgress(_ => calls++);
                var opts = new SplitOptions { OutputDirectory = outDir, Progress = progress };
                IReadOnlyList<SplitItemResult> results = font.SplitBatch(opts, cts.Token);
                Check.That(results.Count == 2, "pre-cancelled batch count");
                Check.That(
                    results.Count == 2 && results[0].Status == SoundFontStatus.Cancelled &&
                    results[0].Path is null && results[1].Status == SoundFontStatus.Cancelled &&
                    results[1].Path is null,
                    "pre-cancelled batch items cancelled");
                Check.That(calls == 0, "pre-cancelled batch no progress calls");
            }

            {
                Check.Throws<ArgumentOutOfRangeException>(
                    () => font.EstimateSplitSize(99), "estimate bad index throws");
                Check.Throws<ArgumentNullException>(
                    () => font.SplitToFile(0, null!), "SplitToFile null path throws");
                Check.Throws<ArgumentNullException>(
                    () => font.SplitToStream(0, null!), "SplitToStream null dest throws");
                Check.Throws<ArgumentNullException>(
                    () => font.SplitBatch(null!), "SplitBatch null options throws");
                Check.Throws<ArgumentException>(
                    () => font.SplitToMemory(0, new SplitOptions { InamMode = (InamMode)99 }),
                    "invalid INAM mode throws");

                string? message = null;
                try
                {
                    font.SplitToMemory(0, new SplitOptions { InamMode = InamMode.Custom });
                }
                catch (ArgumentException ex)
                {
                    message = ex.Message;
                }

                Check.That(message == "custom INAM requires meta->name", "custom INAM message exact");

                string? batchMessage = null;
                try
                {
                    font.SplitBatch(new SplitOptions());
                }
                catch (ArgumentException ex)
                {
                    batchMessage = ex.Message;
                }

                Check.That(batchMessage == "outputDir is required for batch split", "batch outputDir message exact");
            }
        }
    }

    private static byte[] BuildFont()
    {
        var b = new Fixtures.Builder();
        var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2, 3, 4 } };
        uint sample = b.AddSample(s);
        var iz = new Fixtures.Zone();
        iz.Gens.Add(Fixtures.G(53, sample));
        uint inst = b.AddInstrument("I", new[] { iz });
        var pz = new Fixtures.Zone();
        pz.Gens.Add(Fixtures.G(41, inst));
        b.AddPreset(0, 0, "P", new[] { pz });
        b.AddPreset(0, 1, "P2", new[] { pz });
        return b.Build(false);
    }

    private sealed class SyncProgress : IProgress<SplitProgress>
    {
        private readonly Action<SplitProgress> _report;

        public SyncProgress(Action<SplitProgress> report)
        {
            _report = report;
        }

        public void Report(SplitProgress value) => _report(value);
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

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);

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
