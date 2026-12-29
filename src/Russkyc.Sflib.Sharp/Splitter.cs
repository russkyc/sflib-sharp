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

internal static class Splitter
{
    private const ulong MemoryCap = 256UL * 1024 * 1024;

    public static ulong Estimate(FontData font, int presetIndex, SplitOptions? options)
    {
        SplitOptions opts = PlanBuilder.NormalizeOptions(options, batch: false);
        ValidatePresetIndex(font, presetIndex);
        SplitPlan plan = PlanBuilder.Build(font, presetIndex, opts);
        return plan.TotalSize;
    }

    public static SplitStatistics SplitToFile(
        FontData font, int presetIndex, string path, SplitOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        SplitOptions opts = PlanBuilder.NormalizeOptions(options, batch: false);
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePresetIndex(font, presetIndex);
        SplitPlan plan = PlanBuilder.Build(font, presetIndex, opts);

        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw FontLoader.Fail(SoundFontStatus.IoError, "cannot open output file");
        }

        try
        {
            PlanWriter.Write(font, plan, new StreamSink(stream), opts.Progress, cancellationToken);
        }
        catch
        {
            DisposeQuietly(stream);
            DeleteQuietly(path);
            throw;
        }

        try
        {
            stream.Dispose();
        }
        catch (Exception)
        {
            DeleteQuietly(path);
            throw FontLoader.Fail(SoundFontStatus.IoError, "cannot close output file");
        }

        return plan.Statistics;
    }

    public static SplitStatistics SplitToStream(
        FontData font, int presetIndex, Stream destination, SplitOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        SplitOptions opts = PlanBuilder.NormalizeOptions(options, batch: false);
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePresetIndex(font, presetIndex);
        SplitPlan plan = PlanBuilder.Build(font, presetIndex, opts);
        PlanWriter.Write(font, plan, new StreamSink(destination), opts.Progress, cancellationToken);
        return plan.Statistics;
    }

    public static SplitMemoryResult SplitToMemory(
        FontData font, int presetIndex, SplitOptions? options, CancellationToken cancellationToken)
    {
        SplitOptions opts = PlanBuilder.NormalizeOptions(options, batch: false);
        cancellationToken.ThrowIfCancellationRequested();
        ValidatePresetIndex(font, presetIndex);
        SplitPlan plan = PlanBuilder.Build(font, presetIndex, opts);
        if (plan.TotalSize > MemoryCap)
        {
            throw FontLoader.Fail(SoundFontStatus.TooLarge, "split output exceeds the in-memory cap");
        }

        byte[] data = new byte[(int)plan.TotalSize];
        PlanWriter.Write(font, plan, new MemorySink(data), opts.Progress, cancellationToken);
        return new SplitMemoryResult(data, plan.Statistics);
    }

    public static IReadOnlyList<SplitItemResult> SplitBatch(
        FontData font, SplitOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        SplitOptions opts = PlanBuilder.NormalizeOptions(options, batch: true);
        int count = font.PresetCount;
        if (count == 0)
        {
            return Array.Empty<SplitItemResult>();
        }

        string template = opts.NameTemplate ?? "{name}.sf2";
        string outputDirectory = opts.OutputDirectory!;
        var results = new List<SplitItemResult>(count);
        var used = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < count; i++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                FillCancelled(results, i, count);
                return results;
            }

            SplitItemResult item;
            SplitPlan? plan = null;
            try
            {
                plan = PlanBuilder.Build(font, i, opts);
            }
            catch (SoundFontException ex)
            {
                item = new SplitItemResult(i, ex.Status, SoundFontWarnings.None, 0, 0, null, ex.Message);
                results.Add(item);
                opts.Progress?.Report(new SplitProgress(i + 1, count));
                if (cancellationToken.IsCancellationRequested)
                {
                    FillCancelled(results, i + 1, count);
                    return results;
                }

                continue;
            }

            string presetName = FileNaming.SanitizeName(font.Phdr.AsSpan(i * 38, 20));
            string baseName = FileNaming.ExpandTemplate(template, plan.Bank, plan.Program, presetName, (uint)i);
            if (baseName.Length == 0)
            {
                item = new SplitItemResult(
                    i, SoundFontStatus.InvalidArgument, SoundFontWarnings.None, 0, 0, null,
                    "empty output file name");
                results.Add(item);
            }
            else
            {
                string name = FileNaming.UniqueName(baseName, used);
                used.Add(name);
                string path = FileNaming.JoinPath(outputDirectory, name);
                FileStream? stream = null;
                try
                {
                    try
                    {
                        stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                    {
                        item = new SplitItemResult(
                            i, SoundFontStatus.IoError, SoundFontWarnings.None, 0, 0, null,
                            $"cannot open '{path}'");
                        results.Add(item);
                        goto AfterPreset;
                    }

                    PlanWriter.Write(font, plan, new StreamSink(stream), null, cancellationToken);
                    try
                    {
                        stream.Dispose();
                    }
                    catch (Exception)
                    {
                        DeleteQuietly(path);
                        item = new SplitItemResult(
                            i, SoundFontStatus.IoError, SoundFontWarnings.None, 0, 0, null,
                            "cannot close output file");
                        results.Add(item);
                        goto AfterPreset;
                    }

                    stream = null;
                    item = new SplitItemResult(
                        i,
                        SoundFontStatus.Ok,
                        plan.Statistics.Warnings,
                        plan.Statistics.KeptSamples,
                        plan.Statistics.KeptInstruments,
                        path,
                        null);
                    results.Add(item);
                }
                catch (OperationCanceledException)
                {
                    if (stream is not null)
                    {
                        DisposeQuietly(stream);
                    }

                    DeleteQuietly(path);
                    FillCancelled(results, i, count);
                    return results;
                }
                catch (SoundFontException ex)
                {
                    if (stream is not null)
                    {
                        DisposeQuietly(stream);
                    }

                    DeleteQuietly(path);
                    item = new SplitItemResult(i, ex.Status, SoundFontWarnings.None, 0, 0, null, ex.Message);
                    results.Add(item);
                }
            }

        AfterPreset:
            opts.Progress?.Report(new SplitProgress(i + 1, count));
            if (cancellationToken.IsCancellationRequested)
            {
                FillCancelled(results, i + 1, count);
                return results;
            }
        }

        return results;
    }

    private static void ValidatePresetIndex(FontData font, int presetIndex)
    {
        if ((uint)presetIndex >= (uint)font.PresetCount)
        {
            throw new ArgumentOutOfRangeException(nameof(presetIndex));
        }
    }

    private static void FillCancelled(List<SplitItemResult> results, int from, int count)
    {
        for (int j = from; j < count; j++)
        {
            results.Add(new SplitItemResult(
                j, SoundFontStatus.Cancelled, SoundFontWarnings.None, 0, 0, null, null));
        }
    }

    private static void DisposeQuietly(Stream stream)
    {
        try
        {
            stream.Dispose();
        }
        catch (Exception)
        {
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
