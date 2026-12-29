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

namespace Russkyc.Sflib.Sharp;

internal sealed class MemorySource : ISoundFontSource
{
    private readonly ReadOnlyMemory<byte> _data;

    public MemorySource(ReadOnlyMemory<byte> data)
    {
        _data = data;
        Length = data.Length;
    }

    public long Length { get; }

    public int Read(long offset, Span<byte> destination)
    {
        if (offset < 0)
        {
            throw new SoundFontException(SoundFontStatus.IoError, "negative read offset");
        }

        if (offset >= _data.Length)
        {
            return 0;
        }

        int available = _data.Length - (int)offset;
        int count = Math.Min(available, destination.Length);
        _data.Span.Slice((int)offset, count).CopyTo(destination);
        return count;
    }

    public void Dispose()
    {
    }
}
