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

internal static class TestAsync
{
    public static void Run(string dir)
    {
        byte[] bytes = BuildFont();
        string inputPath = Path.Combine(dir, "async_input.sf2");
        File.WriteAllBytes(inputPath, bytes);

        using SoundFont pathFont = SoundFont.LoadAsync(inputPath).GetAwaiter().GetResult();
        Check.That(pathFont.PresetCount == 1, "async load path");

        using SoundFont memoryFont = SoundFont.LoadAsync(bytes).GetAwaiter().GetResult();
        Check.That(memoryFont.PresetCount == 1, "async load memory");

        using (var stream = new MemoryStream(bytes))
        {
            using SoundFont streamFont = SoundFont.LoadAsync(stream, leaveOpen: true).GetAwaiter().GetResult();
            Check.That(streamFont.PresetCount == 1, "async load stream");
            Check.That(stream.CanRead, "async load stream leaveOpen");
        }

        using (var handle = File.OpenHandle(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            using SoundFont handleFont = SoundFont.LoadAsync(handle, ownsHandle: false).GetAwaiter().GetResult();
            Check.That(handleFont.PresetCount == 1, "async load handle");
        }

        SplitMemoryResult memory = pathFont.SplitToMemoryAsync(0).GetAwaiter().GetResult();
        Check.That(memory.Data.Length > 0, "async split memory");

        string outPath = Path.Combine(dir, "async_out.sf2");
        SplitStatistics fileStats = pathFont.SplitToFileAsync(0, outPath).GetAwaiter().GetResult();
        Check.That(fileStats == memory.Statistics, "async split file stats");
        Check.That(File.ReadAllBytes(outPath).AsSpan().SequenceEqual(memory.Data), "async split file bytes");

        using (var output = new MemoryStream())
        {
            SplitStatistics streamStats = pathFont.SplitToStreamAsync(0, output).GetAwaiter().GetResult();
            Check.That(streamStats == memory.Statistics, "async split stream stats");
            Check.That(output.ToArray().AsSpan().SequenceEqual(memory.Data), "async split stream bytes");
        }

        string batchDir = Path.Combine(dir, "async_batch");
        Directory.CreateDirectory(batchDir);
        IReadOnlyList<SplitItemResult> batch = pathFont
            .SplitBatchAsync(new SplitOptions { OutputDirectory = batchDir })
            .GetAwaiter()
            .GetResult();
        Check.That(batch.Count == 1 && batch[0].Status == SoundFontStatus.Ok, "async split batch ok");
        Check.That(batch[0].Path is not null && File.Exists(batch[0].Path), "async split batch file exists");

        RepairResult repair = SoundFont.RepairFileAsync(outPath).GetAwaiter().GetResult();
        Check.That(repair.State == RepairState.Clean, "async repair clean");

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        string canceledPath = Path.Combine(dir, "async_canceled.sf2");
        Check.Throws<OperationCanceledException>(
            () => pathFont.SplitToFileAsync(0, canceledPath, null, cts.Token).GetAwaiter().GetResult(),
            "async split pre-cancelled throws");
        Check.That(!File.Exists(canceledPath), "async split pre-cancelled writes nothing");
    }

    private static byte[] BuildFont()
    {
        var builder = new Fixtures.Builder();
        var sample = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2, 3, 4 } };
        uint sampleIndex = builder.AddSample(sample);
        var instrumentZone = new Fixtures.Zone();
        instrumentZone.Gens.Add(Fixtures.G(53, sampleIndex));
        uint instrument = builder.AddInstrument("I", new[] { instrumentZone });
        var presetZone = new Fixtures.Zone();
        presetZone.Gens.Add(Fixtures.G(41, instrument));
        builder.AddPreset(0, 0, "Async", new[] { presetZone });
        return builder.Build(false);
    }
}
