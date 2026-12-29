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

internal sealed class ByteBuilder
{
    private readonly List<byte> _v = new();

    public int Count => _v.Count;

    public void U16(uint x)
    {
        _v.Add((byte)(x & 0xFF));
        _v.Add((byte)((x >> 8) & 0xFF));
    }

    public void U32(uint x)
    {
        _v.Add((byte)(x & 0xFF));
        _v.Add((byte)((x >> 8) & 0xFF));
        _v.Add((byte)((x >> 16) & 0xFF));
        _v.Add((byte)(x >> 24));
    }

    public void Byte(byte b) => _v.Add(b);

    public void Zeros(int n)
    {
        for (int i = 0; i < n; i++)
        {
            _v.Add(0);
        }
    }

    public void Raw(ReadOnlySpan<byte> data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            _v.Add(data[i]);
        }
    }

    public void NameFromRaw(ReadOnlySpan<byte> field)
    {
        int n = field.IndexOf((byte)0);
        if (n < 0)
        {
            n = field.Length;
        }

        n = Math.Min(n, 20);
        for (int i = 0; i < 20; i++)
        {
            _v.Add(i < n ? field[i] : (byte)0);
        }
    }

    public void NameLiteral(string name)
    {
        int n = Math.Min(name.Length, 20);
        for (int i = 0; i < 20; i++)
        {
            _v.Add(i < n ? (byte)name[i] : (byte)0);
        }
    }

    public byte[] ToArray() => _v.ToArray();
}
