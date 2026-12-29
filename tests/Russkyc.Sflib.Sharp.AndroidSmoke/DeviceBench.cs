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

namespace Russkyc.Sflib.Sharp.AndroidSmoke;

internal static class DeviceBench
{
    public static IReadOnlyList<string> Run(string filesDir, string? externalFilesDir)
    {
        var lines = new List<string>();
        string? fontsDir = externalFilesDir is null ? null : Path.Combine(externalFilesDir, "fonts");
        string[] files = Array.Empty<string>();
        if (fontsDir is not null)
        {
            try
            {
                Directory.CreateDirectory(fontsDir);
                files = Directory.GetFiles(fontsDir, "*.sf2");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                lines.Add($"bench: cannot read fonts dir: {ex.GetType().Name}: {ex.Message}");
                return lines;
            }
        }

        if (files.Length == 0)
        {
            lines.Add("bench: no *.sf2 in fonts/");
            return lines;
        }

        const int LoadIterations = 10;
        const int SplitIterations = 3;
        const ulong MinSplit = 8UL * 1024 * 1024;
        const ulong MaxSplit = 600UL * 1024 * 1024;

        foreach (string file in files)
        {
            string label = Path.GetFileName(file);
            try
            {
                long size = new FileInfo(file).Length;
                int presetCount;
                int chosen = -1;
                ulong chosenEstimate = 0;
                using (SoundFont warm = SoundFont.Load(file))
                {
                    presetCount = warm.PresetCount;
                    for (int i = 0; i < presetCount; i++)
                    {
                        ulong estimate = warm.EstimateSplitSize(i);
                        if (estimate >= MinSplit && estimate <= MaxSplit)
                        {
                            chosen = i;
                            chosenEstimate = estimate;
                            break;
                        }

                        if (estimate <= MaxSplit && estimate > chosenEstimate)
                        {
                            chosen = i;
                            chosenEstimate = estimate;
                        }
                    }
                }

                var watch = Stopwatch.StartNew();
                for (int i = 0; i < LoadIterations; i++)
                {
                    using SoundFont font = SoundFont.Load(file);
                }

                watch.Stop();
                double loadMs = watch.Elapsed.TotalMilliseconds / LoadIterations;
                double sizeMb = size / (1024.0 * 1024.0);

                if (chosen < 0)
                {
                    lines.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "bench font={0} sizeMB={1:F1} presets={2} loadMs={3:F2} split=skipped",
                        label, sizeMb, presetCount, loadMs));
                    continue;
                }

                string outPath = Path.Combine(filesDir, "bench_out.sf2");
                SplitStatistics stats = default;
                double splitMs;
                using (SoundFont font = SoundFont.Load(file))
                {
                    watch.Restart();
                    for (int i = 0; i < SplitIterations; i++)
                    {
                        stats = font.SplitToFile(chosen, outPath);
                    }

                    watch.Stop();
                    splitMs = watch.Elapsed.TotalMilliseconds / SplitIterations;
                }

                long outLength = new FileInfo(outPath).Length;
                bool verify = (ulong)outLength == chosenEstimate;
                if (verify)
                {
                    using SoundFont reparsed = SoundFont.Load(outPath);
                    verify = reparsed.PresetCount == 1;
                }

                File.Delete(outPath);
                double outMb = stats.SampleBytes / (1024.0 * 1024.0);
                double mbps = splitMs > 0 ? outMb / (splitMs / 1000.0) : 0.0;
                lines.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "bench font={0} sizeMB={1:F1} presets={2} preset={3} outMB={4:F1} loadMs={5:F2} splitMs={6:F1} splitMBps={7:F1} samples={8} instruments={9} verify={10}",
                    label,
                    sizeMb,
                    presetCount,
                    chosen,
                    outMb,
                    loadMs,
                    splitMs,
                    mbps,
                    stats.KeptSamples,
                    stats.KeptInstruments,
                    verify ? "OK" : "FAILED"));
            }
            catch (Exception ex)
            {
                lines.Add($"bench font={label} FAILED: {ex.GetType().Name}: {ex.Message}");
            }
        }

        lines.Add($"bench done fonts={files.Length}");
        return lines;
    }
}
