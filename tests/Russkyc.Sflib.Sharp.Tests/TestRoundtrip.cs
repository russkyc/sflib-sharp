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

using System.Buffers.Binary;
using Russkyc.Sflib.Sharp;

namespace Russkyc.Sflib.Sharp.Tests;

internal static class TestRoundtrip
{
    private static readonly int[] RoundtripOldSamples = { 1, 2, 3 };

    public static void Run(string dir)
    {
        byte[] sourceBytes = RoundtripFont().Build(true);
        SoundFont? font = MustLoad(sourceBytes);
        if (font is null)
        {
            return;
        }

        using (font)
        {
            SplitMemoryResult? split = SplitMem(font, 2);
            Check.That(split is not null, "roundtrip split succeeds");
            if (split is null)
            {
                return;
            }

            byte[] splitBytes = split.Value.Data;
            SplitStatistics stats = split.Value.Statistics;
            Check.That(stats.KeptSamples == 3, "roundtrip kept samples 3");
            Check.That(stats.KeptInstruments == 2, "roundtrip kept instruments 2");
            Check.That(stats.SampleBytes == 18, "roundtrip sample bytes 18");
            Check.That(stats.Warnings == SoundFontWarnings.None, "roundtrip warnings none");
            Check.That(font.EstimateSplitSize(2) == (ulong)splitBytes.Length, "estimate equals split size");

            SoundFont? output = MustLoad(splitBytes);
            if (output is null)
            {
                return;
            }

            using (output)
            {
                SoundFontPreset sourcePreset = font.GetPreset(2);
                SoundFontPreset outPreset = output.GetPreset(0);
                Check.That(outPreset.Name == "Target", "output preset name");
                Check.That(outPreset.Bank == 0 && outPreset.Program == 0, "output preset bank/program 0");
                Check.That(sourcePreset.Bank == 0 && sourcePreset.Program == 2, "source preset bank/program");
                Check.That(outPreset.ZoneFirst == 0 && outPreset.ZoneCount == 3, "output preset zones");

                Check.That(output.Info.Name == "Target", "output INAM is preset name");
                Check.That(output.Info.Copyright == "SourceCopyright", "output copyright kept");
                Check.That(output.Info.Product == "SourceProduct", "output product kept");
                Check.That(output.Info.Engineer == "SourceEngineer", "output engineer kept");
                Check.That(output.Info.Software == "SourceSoftware", "output software kept");
                Check.That(output.Info.Comment == "SourceComment", "output comment kept");
                Check.That(output.Info.CreateDate == "2026-01-01", "output date kept");

                CheckPresetZones(font, output, 2, 0);
                CheckInstrument(font, output, 1, 0);
                CheckInstrument(font, output, 2, 1);

                SoundFontSample os0 = output.GetSample(0);
                SoundFontSample os1 = output.GetSample(1);
                SoundFontSample os2 = output.GetSample(2);
                Check.That(os0.Start == 0 && os0.End == 0, "output sample0 range");
                Check.That(os1.Start == 47 && os1.End == 50, "output sample1 range");
                Check.That(os2.Start == 97 && os2.End == 100, "output sample2 range");
                Check.That(os0.SampleLink == 0, "output sample0 link");
                Check.That(os1.SampleLink == 2, "output sample1 link remapped");
                Check.That(os2.SampleLink == 1, "output sample2 link remapped");
                CheckPayload(font, output, sourceBytes, splitBytes, RoundtripOldSamples);
                CheckTerminals(splitBytes);
                Check.That(Rd32(splitBytes, 4) + 8 == (uint)splitBytes.Length, "RIFF size exact");
                CheckInfoSizesEven(splitBytes);
            }

            {
                string tmpPath = Path.Combine(dir, "roundtrip_tmp.sf2");
                SplitStatistics fileStats = font.SplitToFile(2, tmpPath);
                Check.That(fileStats == stats, "to_file stats equal to_mem");
                byte[] fileBytes = File.ReadAllBytes(tmpPath);
                Check.That(fileBytes.AsSpan().SequenceEqual(splitBytes), "to_file bytes equal to_mem");

                using var memory = new MemoryStream();
                SplitStatistics streamStats = font.SplitToStream(2, memory);
                Check.That(streamStats == stats, "to_stream stats equal");
                Check.That(memory.ToArray().AsSpan().SequenceEqual(splitBytes), "to_stream bytes equal to_mem");
            }

            {
                var keep = new SplitOptions { InamMode = InamMode.KeepSource };
                SplitMemoryResult? kr = SplitMem(font, 2, keep);
                if (kr is { } result)
                {
                    SoundFont? kf = MustLoad(result.Data);
                    if (kf is not null)
                    {
                        using (kf)
                        {
                            Check.That(kf.Info.Name == "TestFont", "keep source INAM");
                        }
                    }
                }
            }

            {
                var meta = new MetadataOverrides
                {
                    Copyright = "NewCopyright",
                    Comment = "",
                    Engineer = "NewEngineer",
                    Product = "Oboe",
                };
                var metaOpts = new SplitOptions { Metadata = meta };
                SplitMemoryResult? mr = SplitMem(font, 2, metaOpts);
                if (mr is { } result)
                {
                    SoundFont? mf = MustLoad(result.Data);
                    if (mf is not null)
                    {
                        using (mf)
                        {
                            Check.That(mf.Info.Copyright == "NewCopyright", "meta copyright replaced");
                            Check.That(mf.Info.Comment is null, "meta comment cleared");
                            Check.That(mf.Info.Engineer == "NewEngineer", "meta engineer replaced");
                            Check.That(mf.Info.Product == "Oboe", "meta product replaced");
                            Check.That(mf.Info.Software == "SourceSoftware", "meta software kept");
                            Check.That(mf.Info.SfVersion == 0x0201, "meta IFIL unchanged");
                        }

                        Fixtures.ChunkLoc iprd = Fixtures.FindChunk(result.Data, "IPRD");
                        Check.That(iprd.Found && iprd.Size == 6, "IPRD chunk size 6");
                        if (iprd.Found && iprd.Size == 6)
                        {
                            Check.That(
                                result.Data.AsSpan(iprd.DataOffset, 6).SequenceEqual("Oboe\0\0"u8),
                                "IPRD bytes Oboe\\0\\0");
                        }
                    }
                }

                var customMissing = new SplitOptions { InamMode = InamMode.Custom, Metadata = meta };
                Check.Throws<ArgumentException>(
                    () => font.SplitToMemory(2, customMissing), "custom INAM missing name throws");
                var custom = new SplitOptions
                {
                    InamMode = InamMode.Custom,
                    Metadata = new MetadataOverrides { Name = "CustomName" },
                };
                SplitMemoryResult? cr = SplitMem(font, 2, custom);
                if (cr is { } customResult)
                {
                    SoundFont? cf = MustLoad(customResult.Data);
                    if (cf is not null)
                    {
                        using (cf)
                        {
                            Check.That(cf.Info.Name == "CustomName", "custom INAM name");
                        }
                    }
                }
            }

            {
                var bankOpts = new SplitOptions { Bank = 5, Program = 42 };
                SplitMemoryResult? br = SplitMem(font, 2, bankOpts);
                if (br is { } result)
                {
                    SoundFont? bf = MustLoad(result.Data);
                    if (bf is not null)
                    {
                        using (bf)
                        {
                            SoundFontPreset p = bf.GetPreset(0);
                            Check.That(p.Bank == 5 && p.Program == 42, "explicit bank/program");
                        }
                    }
                }

                var sourceOpts = new SplitOptions { UseSourceBankProgram = true };
                SplitMemoryResult? sr = SplitMem(font, 2, sourceOpts);
                if (sr is { } sourceResult)
                {
                    SoundFont? sf = MustLoad(sourceResult.Data);
                    if (sf is not null)
                    {
                        using (sf)
                        {
                            SoundFontPreset p = sf.GetPreset(0);
                            Check.That(p.Bank == 0 && p.Program == 2, "source bank/program kept");
                        }
                    }
                }
            }

            {
                var noSm24 = new SplitOptions { DropSm24 = true };
                SplitMemoryResult? nr = SplitMem(font, 2, noSm24);
                if (nr is { } result)
                {
                    Check.That(!Fixtures.FindChunk(result.Data, "sm24").Found, "dropSm24 omits chunk");
                    SoundFont? nf = MustLoad(result.Data);
                    if (nf is not null)
                    {
                        using (nf)
                        {
                            Check.That(nf.Info.Name == "Target", "dropSm24 INAM still preset name");
                        }
                    }
                }
            }

            {
                SplitMemoryResult? gr = SplitMem(font, 3);
                if (gr is { } result)
                {
                    Check.That(
                        result.Statistics.KeptSamples == 0 && result.Statistics.KeptInstruments == 0,
                        "global-only kept counts zero");
                    SoundFont? gf = MustLoad(result.Data);
                    if (gf is not null)
                    {
                        using (gf)
                        {
                            Check.That(gf.InstrumentCount == 0, "global-only no instruments");
                            Check.That(gf.SampleCount == 0, "global-only no samples");
                            SoundFontPreset p = gf.GetPreset(0);
                            Check.That(p.ZoneCount == 1, "global-only preset zone count 1");
                            SoundFontZone z = gf.GetZone(SoundFontScope.Preset, 0);
                            SoundFontGenerator g = gf.GetGenerator(SoundFontScope.Preset, z.GenFirst);
                            Check.That(g.Op == 48 && g.Lo == 55, "global-only gen kept");
                        }
                    }
                }
            }
        }

        {
            var b = new Fixtures.Builder();
            var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2 } };
            uint sample = b.AddSample(s);
            var iz = new Fixtures.Zone();
            iz.Gens.Add(Fixtures.G(53, sample));
            uint inst = b.AddInstrument("I", new[] { iz });
            var pz = new Fixtures.Zone();
            pz.Gens.Add(Fixtures.G(41, inst));
            b.AddPreset(0, 0, "Empty", Array.Empty<Fixtures.Zone>());
            b.AddPreset(0, 1, "Oboe", new[] { pz });
            SoundFont? ef = MustLoad(b.Build(false));
            if (ef is not null)
            {
                using (ef)
                {
                    SplitMemoryResult? er = SplitMem(ef, 0);
                    if (er is { } emptyResult)
                    {
                        SoundFont? eo = MustLoad(emptyResult.Data);
                        if (eo is not null)
                        {
                            using (eo)
                            {
                                Check.That(eo.GetPreset(0).ZoneCount == 0, "empty preset zoneCount 0");
                            }
                        }
                    }

                    SplitMemoryResult? orr = SplitMem(ef, 1);
                    if (orr is { } oboeResult)
                    {
                        SoundFont? oo = MustLoad(oboeResult.Data);
                        if (oo is not null)
                        {
                            using (oo)
                            {
                                Check.That(oo.Info.Name == "Oboe", "oboe INAM");
                            }
                        }

                        Fixtures.ChunkLoc inam = Fixtures.FindChunk(oboeResult.Data, "INAM");
                        Check.That(inam.Found && inam.Size == 6, "INAM chunk size 6");
                        if (inam.Found && inam.Size == 6)
                        {
                            Check.That(
                                oboeResult.Data.AsSpan(inam.DataOffset, 6).SequenceEqual("Oboe\0\0"u8),
                                "INAM bytes Oboe\\0\\0");
                        }
                    }
                }
            }
        }

        RunBatchBankProgram(dir);
        RunBatchCancel(dir);
        RunBatchPartial(dir);
        RunBatchCollisions(dir);
        RunBatchSanitizedNames(dir);
        RunMetadataAndStripNames(dir);
    }

    private static void RunBatchBankProgram(string dir)
    {
        string outDir = Path.Combine(dir, "batch_bank");
        Directory.CreateDirectory(outDir);
        var b = new Fixtures.Builder();
        var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2, 3 } };
        uint sample = b.AddSample(s);
        var iz = new Fixtures.Zone();
        iz.Gens.Add(Fixtures.G(53, sample));
        uint inst = b.AddInstrument("I", new[] { iz });
        var p0 = new Fixtures.Zone();
        p0.Gens.Add(Fixtures.G(41, inst));
        b.AddPreset(0, 0, "P0", new[] { p0 });
        b.AddPreset(0, 1, "P1", new[] { p0 });
        SoundFont? bf = MustLoad(b.Build(false));
        if (bf is null)
        {
            return;
        }

        using (bf)
        {
            var options = new SplitOptions
            {
                OutputDirectory = outDir,
                Bank = 7,
                Program = 9,
                NameTemplate = "{bank}-{prog}-{name}.sf2",
            };
            IReadOnlyList<SplitItemResult> results = bf.SplitBatch(options);
            Check.That(results.Count == 2, "batch bank count 2");
            Check.That(
                results.Count == 2 && results[0].Status == SoundFontStatus.Ok && results[0].Path is not null,
                "batch bank result0 ok");
            Check.That(
                results.Count == 2 && results[1].Status == SoundFontStatus.Ok && results[1].Path is not null,
                "batch bank result1 ok");
            Check.That(
                results.Count == 2 && results[0].Path is not null &&
                results[0].Path!.Contains("7-9-P0.sf2", StringComparison.Ordinal),
                "batch bank result0 path");
            Check.That(results.Count == 2 && results[0].KeptSamples == 1, "batch bank kept samples");
        }
    }

    private static void RunBatchCancel(string dir)
    {
        string outDir = Path.Combine(dir, "batch_cancel");
        Directory.CreateDirectory(outDir);
        var b = new Fixtures.Builder();
        for (uint i = 0; i < 4; i++)
        {
            var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2 } };
            uint sample = b.AddSample(s);
            var iz = new Fixtures.Zone();
            iz.Gens.Add(Fixtures.G(53, sample));
            uint inst = b.AddInstrument("I", new[] { iz });
            var pz = new Fixtures.Zone();
            pz.Gens.Add(Fixtures.G(41, inst));
            b.AddPreset(0, i, "P", new[] { pz });
        }

        SoundFont? cf = MustLoad(b.Build(false));
        if (cf is null)
        {
            return;
        }

        using (cf)
        {
            using var cts = new CancellationTokenSource();
            int calls = 0;
            var progress = new SyncProgress(_ =>
            {
                calls++;
                if (calls >= 2)
                {
                    cts.Cancel();
                }
            });
            var options = new SplitOptions { OutputDirectory = outDir, Progress = progress };
            IReadOnlyList<SplitItemResult> results = cf.SplitBatch(options, cts.Token);
            Check.That(results.Count == 4, "batch cancel count 4");
            Check.That(results.Count == 4 && results[0].Status == SoundFontStatus.Ok, "batch cancel 0 ok");
            Check.That(results.Count == 4 && results[1].Status == SoundFontStatus.Ok, "batch cancel 1 ok");
            Check.That(
                results.Count == 4 && results[2].Status == SoundFontStatus.Cancelled && results[2].Path is null,
                "batch cancel 2 cancelled null path");
            Check.That(
                results.Count == 4 && results[3].Status == SoundFontStatus.Cancelled && results[3].Path is null,
                "batch cancel 3 cancelled null path");
        }
    }

    private static void RunBatchPartial(string dir)
    {
        string outDir = Path.Combine(dir, "batch_partial");
        Directory.CreateDirectory(outDir);
        var b = new Fixtures.Builder();
        var good = new Fixtures.SampleSpec { Name = "Good", Data = new short[] { 1, 2 } };
        uint goodSample = b.AddSample(good);
        var ogg = new Fixtures.SampleSpec { Name = "Ogg", Data = new short[] { 3, 4 }, Type = 0x10 };
        uint badSample = b.AddSample(ogg);
        var gz = new Fixtures.Zone();
        gz.Gens.Add(Fixtures.G(53, goodSample));
        uint goodInst = b.AddInstrument("GoodInst", new[] { gz });
        var bz = new Fixtures.Zone();
        bz.Gens.Add(Fixtures.G(53, badSample));
        uint badInst = b.AddInstrument("BadInst", new[] { bz });
        var pz = new Fixtures.Zone();
        pz.Gens.Add(Fixtures.G(41, goodInst));
        b.AddPreset(0, 0, "P0", new[] { pz });
        b.AddPreset(0, 1, "P1", new[] { pz });
        var bad = new Fixtures.Zone();
        bad.Gens.Add(Fixtures.G(41, badInst));
        b.AddPreset(0, 2, "P2", new[] { bad });
        b.AddPreset(0, 3, "P3", new[] { pz });
        SoundFont? pf = MustLoad(b.Build(false));
        if (pf is null)
        {
            return;
        }

        using (pf)
        {
            var options = new SplitOptions { OutputDirectory = outDir };
            IReadOnlyList<SplitItemResult> results = pf.SplitBatch(options);
            Check.That(results.Count == 4, "batch mixed count 4");
            Check.That(results.Count == 4 && results[0].Status == SoundFontStatus.Ok && results[0].Path is not null, "batch mixed 0 ok");
            Check.That(results.Count == 4 && results[1].Status == SoundFontStatus.Ok && results[1].Path is not null, "batch mixed 1 ok");
            Check.That(
                results.Count == 4 && results[2].Status == SoundFontStatus.Unsupported && results[2].Path is null,
                "batch mixed 2 unsupported");
            Check.That(
                results.Count == 4 && results[2].Error is not null &&
                results[2].Error!.Contains("P2", StringComparison.Ordinal),
                "batch mixed error names preset");
            Check.That(results.Count == 4 && results[3].Status == SoundFontStatus.Ok && results[3].Path is not null, "batch mixed 3 ok continues");
        }
    }

    private static void RunBatchCollisions(string dir)
    {
        string outDir = Path.Combine(dir, "batch_collide");
        Directory.CreateDirectory(outDir);
        var b = new Fixtures.Builder();
        var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2 } };
        uint sample = b.AddSample(s);
        var iz = new Fixtures.Zone();
        iz.Gens.Add(Fixtures.G(53, sample));
        uint inst = b.AddInstrument("I", new[] { iz });
        var pz = new Fixtures.Zone();
        pz.Gens.Add(Fixtures.G(41, inst));
        b.AddPreset(0, 0, "Same", new[] { pz });
        b.AddPreset(0, 1, "Same", new[] { pz });
        b.AddPreset(0, 2, "___", new[] { pz });
        SoundFont? cf = MustLoad(b.Build(false));
        if (cf is null)
        {
            return;
        }

        using (cf)
        {
            var options = new SplitOptions { OutputDirectory = outDir, NameTemplate = "{name}.sf2" };
            IReadOnlyList<SplitItemResult> results = cf.SplitBatch(options);
            Check.That(results.Count == 3, "batch collide count 3");
            Check.That(
                results.Count == 3 && results[0].Path is not null &&
                Path.GetFileName(results[0].Path!) == "Same.sf2",
                "collision first keeps name");
            Check.That(
                results.Count == 3 && results[1].Path is not null &&
                Path.GetFileName(results[1].Path!) == "Same-2.sf2",
                "collision second gets -2");
            Check.That(
                results.Count == 3 && results[2].Path is not null &&
                Path.GetFileName(results[2].Path!) == "preset.sf2",
                "collision underscores become preset");
        }
    }

    private static void RunBatchSanitizedNames(string dir)
    {
        string outDir = Path.Combine(dir, "batch_names");
        Directory.CreateDirectory(outDir);
        var b = new Fixtures.Builder();
        var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2 } };
        uint sample = b.AddSample(s);
        var iz = new Fixtures.Zone();
        iz.Gens.Add(Fixtures.G(53, sample));
        uint inst = b.AddInstrument("I", new[] { iz });
        var pz = new Fixtures.Zone();
        pz.Gens.Add(Fixtures.G(41, inst));
        b.AddPreset(0, 0, "choir pad ", new[] { pz });
        b.AddPreset(0, 1, "Voice: Lead/3", new[] { pz });
        b.AddPreset(0, 2, "CON", new[] { pz });
        b.AddPreset(0, 3, "Ångström Élan", new[] { pz });
        b.AddPreset(0, 4, "...", new[] { pz });
        b.AddPreset(0, 5, "PadVoiceOne", new[] { pz });
        b.AddPreset(0, 6, "ABCVoice", new[] { pz });
        SoundFont? nf = MustLoad(b.Build(false));
        if (nf is null)
        {
            return;
        }

        using (nf)
        {
            var options = new SplitOptions { OutputDirectory = outDir };
            IReadOnlyList<SplitItemResult> results = nf.SplitBatch(options);
            string[] expected =
            {
                "Choir Pad.sf2", "Voice Lead 3.sf2", "CON_.sf2", "Ångström Élan.sf2",
                "preset.sf2", "Pad Voice One.sf2", "ABC Voice.sf2",
            };
            Check.That(results.Count == 7, "batch names count 7");
            for (int i = 0; i < expected.Length && i < results.Count; i++)
            {
                string actual = results[i].Path is null ? "" : Path.GetFileName(results[i].Path!);
                Check.That(actual == expected[i], $"sanitized name {i}: {actual}");
            }
        }
    }

    private static void RunMetadataAndStripNames(string dir)
    {
        _ = dir;
        var b = new Fixtures.Builder();
        var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2 } };
        uint sample = b.AddSample(s);
        var iz = new Fixtures.Zone();
        iz.Gens.Add(Fixtures.G(53, sample));
        uint inst = b.AddInstrument("I", new[] { iz });
        var pz = new Fixtures.Zone();
        pz.Gens.Add(Fixtures.G(41, inst));
        b.AddPreset(0, 0, "PresetA", new[] { pz });
        SoundFont? mf = MustLoad(b.Build(false));
        if (mf is null)
        {
            return;
        }

        using (mf)
        {
            var metaOpts = new SplitOptions
            {
                Metadata = new MetadataOverrides { SampleEngine = "", RomName = "ROM X" },
            };
            SplitMemoryResult? mr = SplitMem(mf, 0, metaOpts);
            if (mr is { } result)
            {
                SoundFont? of = MustLoad(result.Data);
                if (of is not null)
                {
                    using (of)
                    {
                        Check.That(of.Info.SampleEngine is null, "meta clears sample engine");
                        Check.That(of.Info.RomName == "ROM X", "meta sets rom name");
                        Check.That(
                            (of.Info.Warnings & SoundFontWarnings.MissingInfo) != 0,
                            "cleared ISNG warns missing info");
                    }
                }
            }

            var stripOpts = new SplitOptions { StripNames = true };
            SplitMemoryResult? sr = SplitMem(mf, 0, stripOpts);
            if (sr is { } stripResult)
            {
                SoundFont? sf = MustLoad(stripResult.Data);
                if (sf is not null)
                {
                    using (sf)
                    {
                        Check.That(sf.GetPreset(0).Name.Length == 0, "strip preset name");
                        Check.That(sf.GetInstrument(0).Name.Length == 0, "strip instrument name");
                        Check.That(sf.GetSample(0).Name.Length == 0, "strip sample name");
                        Check.That(sf.Info.Name is null, "strip INAM omitted");
                    }
                }
            }
        }
    }

    private static Fixtures.Builder RoundtripFont()
    {
        var b = new Fixtures.Builder();
        b.AddInfo("ICOP", "SourceCopyright");
        b.AddInfo("IPRD", "SourceProduct");
        b.AddInfo("IENG", "SourceEngineer");
        b.AddInfo("ISFT", "SourceSoftware");
        b.AddInfo("ICMT", "SourceComment");
        b.AddInfo("ICRD", "2026-01-01");

        var piano = new Fixtures.SampleSpec { Name = "Piano", Data = new short[] { 1, 2, 3, 4 } };
        uint sPiano = b.AddSample(piano);

        var zero = new Fixtures.SampleSpec { Name = "Zero", Rate = 22050, Pitch = 72, Correction = -3 };
        uint sZero = b.AddSample(zero);

        var left = new Fixtures.SampleSpec { Name = "Left", Data = new short[] { 100, 101, 102, 103 }, Rate = 48000, Pitch = 64, Type = 2 };
        uint sLeft = b.AddSample(left);

        var right = new Fixtures.SampleSpec { Name = "Right", Data = new short[] { 200, 201, 202, 203 }, Rate = 48000, Pitch = 64, Type = 4 };
        uint sRight = b.AddSample(right);
        b.Sample((int)sLeft).Link = sRight;
        b.Sample((int)sRight).Link = sLeft;

        var za = new Fixtures.Zone();
        za.Gens.Add(Fixtures.G(53, sPiano));
        uint instA = b.AddInstrument("SharedA", new[] { za });

        var bg = new Fixtures.Zone();
        bg.Gens.Add(Fixtures.G(48, 10));
        var bz = new Fixtures.Zone();
        bz.Gens.Add(Fixtures.Range(43, 0, 127));
        bz.Gens.Add(Fixtures.G(53, sZero));
        uint instB = b.AddInstrument("ZeroInst", new[] { bg, bz });

        var zl = new Fixtures.Zone();
        zl.Gens.Add(Fixtures.G(53, sLeft));
        uint instLeft = b.AddInstrument("LeftInst", new[] { zl });

        var slz = new Fixtures.Zone();
        slz.Gens.Add(Fixtures.G(53, sLeft));
        var srz = new Fixtures.Zone();
        srz.Gens.Add(Fixtures.G(53, sRight));
        uint instStereo = b.AddInstrument("StereoInst", new[] { slz, srz });

        var zc = new Fixtures.Zone();
        zc.Gens.Add(Fixtures.G(53, sPiano));
        uint instC = b.AddInstrument("Sm24Inst", new[] { zc });

        var zr = new Fixtures.Zone();
        zr.Gens.Add(Fixtures.G(53, sRight));
        uint instRight = b.AddInstrument("RightInst", new[] { zr });

        var a = new Fixtures.Zone();
        a.Gens.Add(Fixtures.G(41, instA));
        var st = new Fixtures.Zone();
        st.Gens.Add(Fixtures.G(41, instStereo));
        b.AddPreset(0, 0, "First", new[] { a, st });

        var a2 = new Fixtures.Zone();
        a2.Gens.Add(Fixtures.G(41, instA));
        var l2 = new Fixtures.Zone();
        l2.Gens.Add(Fixtures.G(41, instLeft));
        b.AddPreset(0, 1, "Second", new[] { a2, l2 });

        var pg = new Fixtures.Zone();
        pg.Gens.Add(Fixtures.G(48, 100));
        pg.Mods.Add(new Fixtures.Mod { Dest = 0x0200, Src1 = 0x0100, Src2 = 0x0300, Trans = 1, Amount = -321 });
        var b2 = new Fixtures.Zone();
        b2.Gens.Add(Fixtures.G(48, 5));
        b2.Gens.Add(Fixtures.G(41, instB));
        var l3 = new Fixtures.Zone();
        l3.Gens.Add(Fixtures.G(48, 6));
        l3.Gens.Add(Fixtures.G(41, instLeft));
        b.AddPreset(0, 2, "Target", new[] { pg, b2, l3 });

        var onlyGlobal = new Fixtures.Zone();
        onlyGlobal.Gens.Add(Fixtures.G(48, 55));
        b.AddPreset(1, 0, "GlobalOnly", new[] { onlyGlobal });

        var c = new Fixtures.Zone();
        c.Gens.Add(Fixtures.G(41, instC));
        var r = new Fixtures.Zone();
        r.Gens.Add(Fixtures.G(41, instRight));
        b.AddPreset(1, 1, "Fourth", new[] { c, r });
        return b;
    }

    private static void CheckPresetZones(SoundFont src, SoundFont output, int srcPreset, int outPreset)
    {
        SoundFontPreset sp = src.GetPreset(srcPreset);
        SoundFontPreset op = output.GetPreset(outPreset);
        Check.That(sp.ZoneCount == op.ZoneCount, "preset zone counts match");
        for (int z = 0; z < sp.ZoneCount; z++)
        {
            SoundFontZone sz = src.GetZone(SoundFontScope.Preset, sp.ZoneFirst + z);
            SoundFontZone oz = output.GetZone(SoundFontScope.Preset, op.ZoneFirst + z);
            Check.That(sz.GenCount == oz.GenCount, "preset zone gen counts match");
            Check.That(sz.ModCount == oz.ModCount, "preset zone mod counts match");
            bool local = false;
            for (int k = 0; k < sz.GenCount; k++)
            {
                SoundFontGenerator sg = src.GetGenerator(SoundFontScope.Preset, sz.GenFirst + k);
                SoundFontGenerator og = output.GetGenerator(SoundFontScope.Preset, oz.GenFirst + k);
                Check.That(sg.Op == og.Op, "preset gen ops match");
                if (sg.Op == 41)
                {
                    Check.That(k + 1 == sz.GenCount, "instrument gen last");
                    Check.That(og.Lo < 2 && og.Hi == 0, "instrument gen remapped");
                    local = true;
                }
                else
                {
                    Check.That(sg.Lo == og.Lo && sg.Hi == og.Hi, "preset gen amounts match");
                }
            }

            Check.That(z == 0 ? !local : local, "preset global zone first only");
            for (int k = 0; k < sz.ModCount; k++)
            {
                SoundFontModulator sm = src.GetModulator(SoundFontScope.Preset, sz.ModFirst + k);
                SoundFontModulator om = output.GetModulator(SoundFontScope.Preset, oz.ModFirst + k);
                Check.That(
                    sm.Dest == om.Dest && sm.Src1 == om.Src1 && sm.Src2 == om.Src2 &&
                    sm.Trans == om.Trans && sm.Amount == om.Amount,
                    "preset mods match");
            }
        }
    }

    private static void CheckInstrument(SoundFont src, SoundFont output, int srcInst, int outInst)
    {
        SoundFontInstrument si = src.GetInstrument(srcInst);
        SoundFontInstrument oi = output.GetInstrument(outInst);
        Check.That(si.Name == oi.Name, "instrument names match");
        Check.That(si.ZoneCount == oi.ZoneCount, "instrument zone counts match");
        for (int z = 0; z < si.ZoneCount; z++)
        {
            SoundFontZone sz = src.GetZone(SoundFontScope.Instrument, si.ZoneFirst + z);
            SoundFontZone oz = output.GetZone(SoundFontScope.Instrument, oi.ZoneFirst + z);
            Check.That(sz.GenCount == oz.GenCount, "instrument zone gen counts match");
            for (int k = 0; k < sz.GenCount; k++)
            {
                SoundFontGenerator sg = src.GetGenerator(SoundFontScope.Instrument, sz.GenFirst + k);
                SoundFontGenerator og = output.GetGenerator(SoundFontScope.Instrument, oz.GenFirst + k);
                Check.That(sg.Op == og.Op, "instrument gen ops match");
                if (sg.Op == 53)
                {
                    Check.That(k + 1 == sz.GenCount, "sample gen last");
                    Check.That(og.Lo < 3 && og.Hi == 0, "sample gen remapped");
                }
                else
                {
                    Check.That(sg.Lo == og.Lo && sg.Hi == og.Hi, "instrument gen amounts match");
                }
            }
        }
    }

    private static void CheckPayload(
        SoundFont src, SoundFont output, byte[] srcBytes, byte[] outBytes, int[] oldSamples)
    {
        byte[] srcSmpl = Fixtures.ExtractChunk(srcBytes, "smpl");
        byte[] outSmpl = Fixtures.ExtractChunk(outBytes, "smpl");
        byte[] srcSm24 = Fixtures.ExtractChunk(srcBytes, "sm24");
        byte[] outSm24 = Fixtures.ExtractChunk(outBytes, "sm24");
        Check.That(outSmpl.Length == 296, "output smpl size 296");
        Check.That(outSm24.Length == 148, "output sm24 size 148");
        for (int n = 0; n < 3; n++)
        {
            SoundFontSample ss = src.GetSample(oldSamples[n]);
            SoundFontSample os = output.GetSample(n);
            uint len = ss.End - ss.Start + 1;
            Check.That(os.End - os.Start + 1 == len, "payload length matches");
            Check.That(
                (long)os.StartLoop - ss.StartLoop == (long)os.Start - ss.Start,
                "payload startLoop delta");
            Check.That(
                (long)os.EndLoop - ss.EndLoop == (long)os.Start - ss.Start,
                "payload endLoop delta");
            int srcOff = (int)(ss.Start * 2);
            int outOff = (int)(os.Start * 2);
            Check.That(outOff + (int)len * 2 <= outSmpl.Length, "payload within smpl");
            Check.That(
                outSmpl.AsSpan(outOff, (int)len * 2).SequenceEqual(srcSmpl.AsSpan(srcOff, (int)len * 2)),
                "payload PCM bytes match");
            bool zeros = true;
            for (int i = 0; i < 92; i++)
            {
                if (outSmpl[outOff + ((int)len * 2) + i] != 0)
                {
                    zeros = false;
                    break;
                }
            }

            Check.That(zeros, "payload PCM padding zero");
            Check.That(
                outSm24.AsSpan((int)os.Start, (int)len).SequenceEqual(srcSm24.AsSpan((int)ss.Start, (int)len)),
                "payload sm24 bytes match");
            bool sm24Zeros = true;
            for (int i = 0; i < 46; i++)
            {
                if (outSm24[(int)os.Start + (int)len + i] != 0)
                {
                    sm24Zeros = false;
                    break;
                }
            }

            Check.That(sm24Zeros, "payload sm24 padding zero");
        }
    }

    private static void CheckTerminals(byte[] bytes)
    {
        byte[] phdr = Fixtures.ExtractChunk(bytes, "phdr");
        byte[] pbag = Fixtures.ExtractChunk(bytes, "pbag");
        byte[] pgen = Fixtures.ExtractChunk(bytes, "pgen");
        byte[] pmod = Fixtures.ExtractChunk(bytes, "pmod");
        byte[] inst = Fixtures.ExtractChunk(bytes, "inst");
        byte[] ibag = Fixtures.ExtractChunk(bytes, "ibag");
        byte[] igen = Fixtures.ExtractChunk(bytes, "igen");
        byte[] imod = Fixtures.ExtractChunk(bytes, "imod");
        byte[] shdr = Fixtures.ExtractChunk(bytes, "shdr");
        Check.That(phdr.Length == 76 && inst.Length == 66 && shdr.Length == 184, "terminal table sizes");
        if (phdr.Length == 76)
        {
            Check.That(phdr.AsSpan(38, 3).SequenceEqual("EOP"u8), "phdr EOP");
            Check.That(Rd16(phdr, 62) == pbag.Length / 4 - 1, "EOP bag points at terminal bag");
        }

        if (inst.Length == 66)
        {
            Check.That(inst.AsSpan(44, 3).SequenceEqual("EOI"u8), "inst EOI");
        }

        if (shdr.Length == 184)
        {
            Check.That(shdr.AsSpan(138, 3).SequenceEqual("EOS"u8), "shdr EOS");
        }

        Check.That(Rd16(pbag, pbag.Length - 4) == pgen.Length / 4 - 1, "pbag terminal gen index");
        Check.That(Rd16(pbag, pbag.Length - 2) == pmod.Length / 10 - 1, "pbag terminal mod index");
        Check.That(Rd16(ibag, ibag.Length - 4) == igen.Length / 4 - 1, "ibag terminal gen index");
        Check.That(Rd16(ibag, ibag.Length - 2) == imod.Length / 10 - 1, "ibag terminal mod index");
    }

    private static void CheckInfoSizesEven(byte[] sf2)
    {
        Fixtures.ChunkLoc list = Fixtures.FindChunk(sf2, "LIST");
        Check.That(list.Found, "find INFO LIST");
        if (!list.Found || list.Size < 4)
        {
            return;
        }

        int off = list.DataOffset + 4;
        int end = list.DataOffset + list.Size;
        while (off + 8 <= end)
        {
            uint n = Rd32(sf2, off + 4);
            Check.That((n & 1) == 0, "info chunk size even");
            off += 8 + (int)n + ((int)n & 1);
        }

        Check.That(off == end, "info chunks exactly fill list");
    }

    private static ushort Rd16(byte[] v, int off) => BinaryPrimitives.ReadUInt16LittleEndian(v.AsSpan(off));

    private static uint Rd32(byte[] v, int off) => BinaryPrimitives.ReadUInt32LittleEndian(v.AsSpan(off));

    private static SoundFont? MustLoad(byte[] bytes)
    {
        try
        {
            SoundFont font = SoundFont.Load(bytes);
            Check.That(true, "MustLoad succeeds");
            return font;
        }
        catch (Exception ex)
        {
            Check.RecordFailure($"MustLoad failed: {ex.Message}");
            return null;
        }
    }

    private static SplitMemoryResult? SplitMem(SoundFont font, int preset, SplitOptions? options = null)
    {
        try
        {
            SplitMemoryResult result = font.SplitToMemory(preset, options);
            Check.That(true, "SplitMem succeeds");
            return result;
        }
        catch (Exception ex)
        {
            Check.RecordFailure($"SplitMem failed: {ex.Message}");
            return null;
        }
    }

    private sealed class SyncProgress : IProgress<SplitProgress>
    {
        private readonly Action<SplitProgress> _report;

        public SyncProgress(Action<SplitProgress> report)
        {
            _report = report;
        }

        public void Report(SplitProgress value) => _report(value);
    }
}
