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

internal static class TestSources
{
    public static void Run(string dir)
    {
        byte[] bytes = BuildFont();

        {
            // Stream positioned past a 4-byte prefix: load reads from current Position.
            var stream = new MemoryStream();
            stream.Write(new byte[] { 9, 9, 9, 9 });
            stream.Write(bytes);
            stream.Position = 4;
            using SoundFont font = SoundFont.Load(stream, leaveOpen: true);
            Check.That(font.PresetCount == 1, "stream load from current position");
            font.Dispose();
            Check.That(stream.CanRead, "leaveOpen stream stays open");
            stream.Position = 0;
            Check.That(stream.ReadByte() == 9, "leaveOpen stream still readable");
            stream.Dispose();
        }

        {
            var stream = new MemoryStream(bytes);
            SoundFont font = SoundFont.Load(stream, leaveOpen: false);
            font.Dispose();
            Check.Throws<ObjectDisposedException>(() => { _ = stream.Position; }, "leaveOpen:false stream disposed with font");
        }

        {
            var stream = new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 });
            Check.ThrowsSoundFont(SoundFontStatus.FormatError, () => SoundFont.Load(stream, leaveOpen: false), "garbage stream load fails");
            Check.Throws<ObjectDisposedException>(() => { _ = stream.Position; }, "failed load disposes owned stream");
        }

        {
            using var stream = new TestStream(readable: true, seekable: false);
            Check.Throws<ArgumentException>(() => SoundFont.Load(stream, leaveOpen: true), "non-seekable stream rejected");
        }

        {
            using var stream = new TestStream(readable: false, seekable: true);
            Check.Throws<ArgumentException>(() => SoundFont.Load(stream, leaveOpen: true), "non-readable stream rejected");
        }

        {
            string path = Path.Combine(dir, "borrowed.sf2");
            Check.That(Fixtures.WriteFile(path, bytes), "write borrowed handle file");
            var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            SoundFont font = SoundFont.Load(handle);
            Check.That(font.PresetCount == 1, "borrowed handle load");
            font.Dispose();
            Check.That(!handle.IsClosed, "borrowed handle stays open");
            handle.Dispose();
            Check.That(handle.IsClosed, "borrowed handle manual dispose closes");

            var owned = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            SoundFont ownedFont = SoundFont.Load(owned, ownsHandle: true);
            ownedFont.Dispose();
            Check.That(owned.IsClosed, "owned handle disposed with font");
        }

        {
            var source = new FailingSource();
            Check.ThrowsSoundFont(SoundFontStatus.IoError, () => SoundFont.Load((ISoundFontSource)source), "throwing source maps to IoError");
            Check.That(source.Destroyed == 1, "source disposed on load failure");
        }

        {
            var source = new FailingSource(length: 12);
            Check.That(source.Length == 12, "failing source length setup");
            var bad = new MemSource(new byte[] { (byte)'X', (byte)'X', (byte)'X', (byte)'X', 4, 0, 0, 0, (byte)'s', (byte)'f', (byte)'b', (byte)'k' });
            Check.ThrowsSoundFont(SoundFontStatus.FormatError, () => SoundFont.Load((ISoundFontSource)bad), "bad RIFF from custom source");
            Check.That(bad.Destroyed == 1, "custom source disposed on format failure");
        }

        {
            SoundFont font = SoundFont.Load(bytes);
            font.Dispose();
            font.Dispose();
            Check.That(true, "double dispose is safe");
            Check.Throws<ObjectDisposedException>(() => font.GetPreset(0), "disposed GetPreset throws");
            Check.Throws<ObjectDisposedException>(() => { _ = font.PresetCount; }, "disposed count throws");
            Check.Throws<ObjectDisposedException>(() => { _ = font.Info; }, "disposed Info throws");
        }

        Check.Throws<ArgumentNullException>(() => SoundFont.Load((string)null!), "Load((string)null) throws");
        Check.Throws<ArgumentNullException>(() => SoundFont.Load((Stream)null!), "Load((Stream)null) throws");
        Check.Throws<ArgumentNullException>(() => SoundFont.Load((ISoundFontSource)null!), "Load(source null) throws");

        {
            string missing = Path.Combine(dir, "does-not-exist.sf2");
            Check.ThrowsSoundFont(SoundFontStatus.IoError, () => SoundFont.Load(missing), "missing path is IoError");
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
        return b.Build(false);
    }

    private sealed class MemSource : ISoundFontSource
    {
        private readonly byte[] _data;

        public MemSource(byte[] data)
        {
            _data = data;
        }

        public int Destroyed { get; private set; }

        public long Length => _data.Length;

        public int Read(long offset, Span<byte> destination)
        {
            if (offset >= _data.Length)
            {
                return 0;
            }

            int count = (int)Math.Min((long)destination.Length, _data.Length - offset);
            _data.AsSpan((int)offset, count).CopyTo(destination);
            return count;
        }

        public void Dispose()
        {
            Destroyed++;
        }
    }

    private sealed class FailingSource : ISoundFontSource
    {
        public FailingSource(long length = 100)
        {
            Length = length;
        }

        public int Destroyed { get; private set; }

        public long Length { get; }

        public int Read(long offset, Span<byte> destination) => throw new IOException("boom");

        public void Dispose()
        {
            Destroyed++;
        }
    }

    private sealed class TestStream : Stream
    {
        private readonly MemoryStream _inner = new();
        private readonly bool _readable;
        private readonly bool _seekable;

        public TestStream(bool readable, bool seekable)
        {
            _readable = readable;
            _seekable = seekable;
        }

        public override bool CanRead => _readable;

        public override bool CanSeek => _seekable;

        public override bool CanWrite => false;

        public override long Length => _seekable ? _inner.Length : throw new NotSupportedException();

        public override long Position
        {
            get => _seekable ? _inner.Position : throw new NotSupportedException();
            set
            {
                if (!_seekable)
                {
                    throw new NotSupportedException();
                }

                _inner.Position = value;
            }
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => _inner.Read(buffer);

        public override long Seek(long offset, SeekOrigin origin) =>
            _seekable ? _inner.Seek(offset, origin) : throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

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
