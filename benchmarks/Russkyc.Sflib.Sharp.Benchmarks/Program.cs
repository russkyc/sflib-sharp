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

using System.Diagnostics;
using System.Globalization;
using Russkyc.Sflib.Sharp;
using Russkyc.Sflib.Sharp.Tests;

namespace Russkyc.Sflib.Sharp.Benchmarks;

internal static class Program
{
    private const uint Samples = 30000;
    private const uint Instruments = 8000;
    private const uint Presets = 2000;
    private const uint PresetZones = 30;
    private const uint InstZones = 8;
    private const int Words = 5000;

    private static int Main()
    {
        var buildWatch = Stopwatch.StartNew();
        byte[] bytes;
        {
            var b = new Fixtures.Builder();
            b.AddInfo("ICOP", "benchmark");
            for (uint i = 0; i < Samples; i++)
            {
                var data = new short[Words];
                uint v = i * 37u;
                for (int k = 0; k < Words; k++)
                {
                    data[k] = unchecked((short)(v + (uint)k));
                }

                b.AddSample(new Fixtures.SampleSpec { Name = "Sample", Data = data });
            }

            for (uint i = 0; i < Instruments; i++)
            {
                var zones = new List<Fixtures.Zone>();
                for (uint z = 0; z < InstZones; z++)
                {
                    var zone = new Fixtures.Zone();
                    zone.Gens.Add(Fixtures.G(53, ((i * InstZones) + z) % Samples));
                    zones.Add(zone);
                }

                b.AddInstrument("Instrument", zones);
            }

            for (uint p = 0; p < Presets; p++)
            {
                var zones = new List<Fixtures.Zone>();
                for (uint z = 0; z < PresetZones; z++)
                {
                    var zone = new Fixtures.Zone();
                    zone.Gens.Add(Fixtures.G(41, ((p * PresetZones) + z) % Instruments));
                    zones.Add(zone);
                }

                b.AddPreset(0, p % 128, "Preset", zones);
            }

            bytes = b.Build(false);
        }

        buildWatch.Stop();
        double buildMs = buildWatch.Elapsed.TotalMilliseconds;
        double buildMb = bytes.Length / (1024.0 * 1024.0);
        Console.WriteLine(string.Format(
            CultureInfo.InvariantCulture, "generate: {0:F1} ms, {1:F1} MB", buildMs, buildMb));

        SoundFont font;
        var loadWatch = Stopwatch.StartNew();
        try
        {
            font = SoundFont.Load(bytes);
        }
        catch (SoundFontException ex)
        {
            loadWatch.Stop();
            Console.WriteLine(string.Format(
                CultureInfo.InvariantCulture, "load failed ({0}): {1}", (int)ex.Status, ex.Message));
            return 1;
        }

        loadWatch.Stop();
        double loadMs = loadWatch.Elapsed.TotalMilliseconds;
        Console.WriteLine(string.Format(
            CultureInfo.InvariantCulture, "load: {0:F1} ms (PCM not read)", loadMs));

        string path = Path.Combine(Path.GetTempPath(), "sflib_sharp_bench_out.sf2");
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        SplitStatistics stats;
        var splitWatch = Stopwatch.StartNew();
        try
        {
            stats = font.SplitToFile(1000, path);
        }
        catch (SoundFontException ex)
        {
            splitWatch.Stop();
            Console.WriteLine(string.Format(
                CultureInfo.InvariantCulture, "split failed ({0}): {1}", (int)ex.Status, ex.Message));
            font.Dispose();
            return 1;
        }

        splitWatch.Stop();
        double splitMs = splitWatch.Elapsed.TotalMilliseconds;
        double outMb = stats.SampleBytes / (1024.0 * 1024.0);
        double mbps = splitMs > 0 ? outMb / (splitMs / 1000.0) : 0.0;
        Console.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "split_to_file: {0:F1} ms, {1} samples, {2} instruments, {3:F1} MB PCM, {4:F1} MB/s",
            splitMs, stats.KeptSamples, stats.KeptInstruments, outMb, mbps));

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        font.Dispose();
        return 0;
    }
}
