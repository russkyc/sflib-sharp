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

internal sealed class BufferedWriter : IDisposable
{
    private static readonly byte[] Zero64 = new byte[64];

    private readonly IByteSink _sink;
    private readonly byte[] _buf;
    private int _used;
    private bool _disposed;

    public BufferedWriter(IByteSink sink)
    {
        _sink = sink;
        _buf = ArrayPool<byte>.Shared.Rent(65536);
    }

    public ulong Written { get; private set; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ArrayPool<byte>.Shared.Return(_buf);
    }

    public void Flush()
    {
        if (_used == 0)
        {
            return;
        }

        _sink.Write(_buf.AsSpan(0, _used));
        Written += (ulong)_used;
        _used = 0;
    }

    public void Put(ReadOnlySpan<byte> data)
    {
        int offset = 0;
        while (offset < data.Length)
        {
            int room = _buf.Length - _used;
            if (room == 0)
            {
                Flush();
                room = _buf.Length;
            }

            int n = Math.Min(data.Length - offset, room);
            data.Slice(offset, n).CopyTo(_buf.AsSpan(_used));
            _used += n;
            offset += n;
            if (_used == _buf.Length)
            {
                Flush();
            }
        }
    }

    public void Zeros(int length)
    {
        while (length > 0)
        {
            int n = Math.Min(length, Zero64.Length);
            Put(Zero64.AsSpan(0, n));
            length -= n;
        }
    }

    public void WriteU32(uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        Put(bytes);
    }

    public void WriteId(uint packedId)
    {
        Span<byte> bytes = stackalloc byte[4];
        bytes[0] = (byte)ChunkIds.ByteAt(packedId, 0);
        bytes[1] = (byte)ChunkIds.ByteAt(packedId, 1);
        bytes[2] = (byte)ChunkIds.ByteAt(packedId, 2);
        bytes[3] = (byte)ChunkIds.ByteAt(packedId, 3);
        Put(bytes);
    }
}
