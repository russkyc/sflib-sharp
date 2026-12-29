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

public sealed class SplitOptions
{
    public bool DropSm24 { get; init; }
    public InamMode InamMode { get; init; } = InamMode.PresetName;
    public bool UseSourceBankProgram { get; init; }
    public ushort Bank { get; init; }
    public ushort Program { get; init; }
    public string? OutputDirectory { get; init; }
    public string? NameTemplate { get; init; }
    public MetadataOverrides? Metadata { get; init; }
    public IProgress<SplitProgress>? Progress { get; init; }
    public bool StripNames { get; init; }
    public bool Resample { get; init; }
    public uint TargetSampleRate { get; init; }
    public bool To16Bit { get; init; }
    public bool Dither { get; init; }
}
