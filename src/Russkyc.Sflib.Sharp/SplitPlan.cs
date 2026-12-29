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

internal sealed class SplitPlan
{
    public required byte[] InfoBody { get; init; }
    public required byte[] Phdr { get; init; }
    public required byte[] Pbag { get; init; }
    public required byte[] Pmod { get; init; }
    public required byte[] Pgen { get; init; }
    public required byte[] Inst { get; init; }
    public required byte[] Ibag { get; init; }
    public required byte[] Imod { get; init; }
    public required byte[] Igen { get; init; }
    public required byte[] Shdr { get; init; }
    public required SampleRange[] Ranges { get; init; }
    public required SplitStatistics Statistics { get; init; }
    public bool IncludeSm24 { get; init; }
    public bool Dither { get; init; }
    public uint Bank { get; init; }
    public uint Program { get; init; }
    public ulong SmplBytes { get; init; }
    public ulong Sm24Bytes { get; init; }
    public ulong TotalSize { get; init; }
}
