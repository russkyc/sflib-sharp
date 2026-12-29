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

internal static class ChunkIds
{
    public const uint Riff = 'R' | ('I' << 8) | ('F' << 16) | ('F' << 24);
    public const uint List = 'L' | ('I' << 8) | ('S' << 16) | ('T' << 24);
    public const uint Sfbk = 's' | ('f' << 8) | ('b' << 16) | ('k' << 24);
    public const uint Info = 'I' | ('N' << 8) | ('F' << 16) | ('O' << 24);
    public const uint Sdta = 's' | ('d' << 8) | ('t' << 16) | ('a' << 24);
    public const uint Pdta = 'p' | ('d' << 8) | ('t' << 16) | ('a' << 24);
    public const uint Smpl = 's' | ('m' << 8) | ('p' << 16) | ('l' << 24);
    public const uint Sm24 = 's' | ('m' << 8) | ('2' << 16) | ('4' << 24);
    public const uint Phdr = 'p' | ('h' << 8) | ('d' << 16) | ('r' << 24);
    public const uint Pbag = 'p' | ('b' << 8) | ('a' << 16) | ('g' << 24);
    public const uint Pmod = 'p' | ('m' << 8) | ('o' << 16) | ('d' << 24);
    public const uint Pgen = 'p' | ('g' << 8) | ('e' << 16) | ('n' << 24);
    public const uint Inst = 'i' | ('n' << 8) | ('s' << 16) | ('t' << 24);
    public const uint Ibag = 'i' | ('b' << 8) | ('a' << 16) | ('g' << 24);
    public const uint Imod = 'i' | ('m' << 8) | ('o' << 16) | ('d' << 24);
    public const uint Igen = 'i' | ('g' << 8) | ('e' << 16) | ('n' << 24);
    public const uint Shdr = 's' | ('h' << 8) | ('d' << 16) | ('r' << 24);
    public const uint Ifil = 'i' | ('f' << 8) | ('i' << 16) | ('l' << 24);
    public const uint Iver = 'i' | ('v' << 8) | ('e' << 16) | ('r' << 24);

    public static uint Pack(ReadOnlySpan<byte> bytes) =>
        bytes[0] | ((uint)bytes[1] << 8) | ((uint)bytes[2] << 16) | ((uint)bytes[3] << 24);

    public static char ByteAt(uint packed, int index) => (char)((packed >> (index * 8)) & 0xFF);

    public static string ToString(uint packed) =>
        new string(new[] { ByteAt(packed, 0), ByteAt(packed, 1), ByteAt(packed, 2), ByteAt(packed, 3) });
}
