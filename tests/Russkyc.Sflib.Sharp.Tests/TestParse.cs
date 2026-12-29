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

internal static class TestParse
{
    public static void Run(string dir)
    {
        byte[] bytes = MainFont().Build(false);
        SoundFont? font = MustLoad(bytes);
        if (font is null)
        {
            return;
        }

        using (font)
        {
            SoundFontInfo info = font.Info;
            Check.That(info.Name == "TestFont", "info.Name == TestFont");
            Check.That(info.SampleEngine == "EMU8000", "info.SampleEngine == EMU8000");
            Check.That(info.RomName == "ROM", "info.RomName == ROM");
            Check.That(info.Product == "Product", "info.Product == Product");
            Check.That(info.Copyright == "Copyright", "info.Copyright == Copyright");
            Check.That(info.Engineer == "Engineer", "info.Engineer == Engineer");
            Check.That(info.Software == "Software", "info.Software == Software");
            Check.That(info.Comment == "Comment", "info.Comment == Comment");
            Check.That(info.CreateDate == "2026-01-01", "info.CreateDate == 2026-01-01");
            Check.That(info.SfVersion == 0x0201, "info.SfVersion == 0x0201");
            Check.That(info.RomVersion == 0, "info.RomVersion == 0");
            Check.That(info.Warnings == SoundFontWarnings.None, "info.Warnings == None");

            Check.That(font.InfoFieldCount == 9, "InfoFieldCount == 9");
            Check.That(InfoValue(font, "INAM") == "TestFont", "info field INAM");
            Check.That(InfoValue(font, "isng") == "EMU8000", "info field isng");
            Check.That(InfoValue(font, "IPRD") == "Product", "info field IPRD");

            Check.That(font.PresetCount == 4, "PresetCount == 4");
            Check.That(font.InstrumentCount == 3, "InstrumentCount == 3");
            Check.That(font.SampleCount == 3, "SampleCount == 3");
            Check.That(font.BankCount == 3, "BankCount == 3");

            SoundFontBank bank = font.GetBank(0);
            Check.That(bank.Bank == 0 && bank.PresetFirst == 0 && bank.PresetCount == 2, "bank 0");
            bank = font.GetBank(1);
            Check.That(bank.Bank == 3 && bank.PresetFirst == 3 && bank.PresetCount == 1, "bank 1");
            bank = font.GetBank(2);
            Check.That(bank.Bank == 128 && bank.PresetFirst == 2 && bank.PresetCount == 1, "bank 2");

            SoundFontPreset preset = font.GetPreset(0);
            Check.That(preset.Name == "PresetA", "preset0 name");
            Check.That(preset.Bank == 0 && preset.Program == 0, "preset0 bank/program");
            Check.That(preset.ZoneFirst == 0 && preset.ZoneCount == 2, "preset0 zones");
            preset = font.GetPreset(1);
            Check.That(preset.ZoneFirst == 2 && preset.ZoneCount == 1, "preset1 zones");
            preset = font.GetPreset(2);
            Check.That(preset.Bank == 128 && preset.ZoneFirst == 3 && preset.ZoneCount == 1, "preset2");
            preset = font.GetPreset(3);
            Check.That(preset.Bank == 3 && preset.Program == 7, "preset3 bank/program");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetPreset(4), "GetPreset(4) throws");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetPreset(-1), "GetPreset(-1) throws");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetInstrument(3), "GetInstrument(3) throws");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetSample(3), "GetSample(3) throws");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetInfoField(9), "GetInfoField(9) throws");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetZone((SoundFontScope)99, 0), "GetZone bad scope throws");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetGenerator((SoundFontScope)99, 0), "GetGenerator bad scope throws");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetModulator((SoundFontScope)99, 0), "GetModulator bad scope throws");

            SoundFontInstrument inst = font.GetInstrument(0);
            Check.That(inst.Name == "InstA", "instrument0 name");
            Check.That(inst.ZoneFirst == 0 && inst.ZoneCount == 2, "instrument0 zones");

            SoundFontSample sample = font.GetSample(0);
            Check.That(sample.Start == 0 && sample.End == 3, "sample0 range");
            Check.That(sample.StartLoop == 0 && sample.EndLoop == 3, "sample0 loops");
            sample = font.GetSample(1);
            Check.That(sample.Start == 50 && sample.End == 50, "sample1 range (empty data = 1 word)");
            Check.That(sample.SampleRate == 22050 && sample.OriginalPitch == 72, "sample1 rate/pitch");
            Check.That(sample.PitchCorrection == -3, "sample1 correction");
            sample = font.GetSample(2);
            Check.That(sample.Start == 97 && sample.End == 99, "sample2 range");

            SoundFontZone zone = font.GetZone(SoundFontScope.Preset, 0);
            Check.That(zone.GenCount == 1, "preset zone0 genCount");
            zone = font.GetZone(SoundFontScope.Instrument, 0);
            Check.That(zone.GenFirst == 0 && zone.GenCount == 1, "instrument zone0");
            zone = font.GetZone(SoundFontScope.Instrument, 1);
            Check.That(zone.GenFirst == 1 && zone.GenCount == 2, "instrument zone1 gens");
            Check.That(zone.ModFirst == 0 && zone.ModCount == 1, "instrument zone1 mods");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetZone(SoundFontScope.Preset, 100), "GetZone(100) throws");

            SoundFontGenerator gen = font.GetGenerator(SoundFontScope.Instrument, 0);
            Check.That(gen.Op == 48 && gen.Lo == 100 && gen.Hi == 0, "gen0");
            gen = font.GetGenerator(SoundFontScope.Instrument, 1);
            Check.That(gen.Op == 53 && gen.Lo == 0, "gen1");
            gen = font.GetGenerator(SoundFontScope.Instrument, 2);
            Check.That(gen.Op == 43 && gen.Lo == 0 && gen.Hi == 127, "gen2 range");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetGenerator(SoundFontScope.Preset, 100), "GetGenerator(100) throws");

            SoundFontModulator mod = font.GetModulator(SoundFontScope.Instrument, 0);
            Check.That(mod.Dest == 0x0100 && mod.Src1 == 0x0502 && mod.Amount == -960, "mod0");
            Check.That(mod.Src2 == 0 && mod.Trans == 0, "mod0 src2/trans");
            Check.Throws<ArgumentOutOfRangeException>(() => font.GetModulator(SoundFontScope.Instrument, 1), "GetModulator(1) throws");

            Check.That(font.FindPreset(0, 1) == 1, "FindPreset(0,1) == 1");
            Check.That(font.FindPreset(9, 9) is null, "FindPreset miss is null");
            Check.That(font.FindPresetByName("preseta") == 0, "FindPresetByName preseta");
            Check.That(font.FindPresetByName("PRESETB") == 1, "FindPresetByName PRESETB");
            Check.That(font.FindPresetByName("nope") is null, "FindPresetByName miss is null");
            Check.Throws<ArgumentNullException>(() => font.FindPresetByName(null!), "FindPresetByName(null) throws");
        }

        {
            Fixtures.Builder b = MainFont();
            b.RemoveInfo("INAM");
            b.RemoveInfo("isng");
            SoundFont? mf = MustLoad(b.Build(false));
            if (mf is not null)
            {
                using (mf)
                {
                    Check.That(mf.Info.Name is null, "missing INAM is null");
                    Check.That(mf.Info.SampleEngine is null, "missing ISNG is null");
                    Check.That((mf.Info.Warnings & SoundFontWarnings.MissingInfo) != 0, "missing info warning");
                }
            }
        }

        {
            var b = new Fixtures.Builder();
            var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2, 3, 4 }, StartLoop = 3, EndLoop = 1, EndLoopSet = true };
            uint sample = b.AddSample(s);
            var iz = new Fixtures.Zone();
            iz.Gens.Add(Fixtures.G(53, sample));
            uint inst = b.AddInstrument("I", new[] { iz });
            var pz = new Fixtures.Zone();
            pz.Gens.Add(Fixtures.G(41, inst));
            b.AddPreset(0, 0, "Rev", new[] { pz });
            SoundFont? rf = MustLoad(b.Build(false));
            if (rf is not null)
            {
                using (rf)
                {
                    Check.That((rf.Info.Warnings & SoundFontWarnings.ReversedLoop) != 0, "reversed loop warning");
                    SoundFontSample rs = rf.GetSample(0);
                    Check.That(rs.StartLoop == 3 && rs.EndLoop == 1, "reversed loop values kept");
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
            pz.Gens.Add(Fixtures.Range(43, 0, 10));
            pz.Gens.Add(Fixtures.Range(43, 20, 30));
            pz.Gens.Add(Fixtures.G(41, inst));
            b.AddPreset(0, 0, "Dup", new[] { pz });
            SoundFont? df = MustLoad(b.Build(false));
            if (df is not null)
            {
                using (df)
                {
                    Check.That((df.Info.Warnings & SoundFontWarnings.DuplicateGenerator) != 0, "dup gen warning");
                    SoundFontZone dz = df.GetZone(SoundFontScope.Preset, 0);
                    Check.That(dz.GenCount == 3, "dup gen zone count");
                    SoundFontGenerator dg = df.GetGenerator(SoundFontScope.Preset, dz.GenFirst);
                    Check.That(dg.Op == 43, "dup gen first op");
                }
            }
        }

        {
            var b = new Fixtures.Builder();
            var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2 }, Type = 2, Link = 999 };
            uint sample = b.AddSample(s);
            var iz = new Fixtures.Zone();
            iz.Gens.Add(Fixtures.G(53, sample));
            uint inst = b.AddInstrument("I", new[] { iz });
            var pz = new Fixtures.Zone();
            pz.Gens.Add(Fixtures.G(41, inst));
            b.AddPreset(0, 0, "Link", new[] { pz });
            SoundFont? lf = MustLoad(b.Build(false));
            if (lf is not null)
            {
                using (lf)
                {
                    Check.That((lf.Info.Warnings & SoundFontWarnings.LinkCleared) != 0, "out-of-range link warns at load");
                    Check.That(lf.GetSample(0).SampleLink == 999, "out-of-range link kept verbatim at load");
                }
            }
        }

        {
            var b = new Fixtures.Builder();
            var s = new Fixtures.SampleSpec { Name = "ThisNameIsLongerThanTwenty", Data = new short[] { 1 } };
            uint sample = b.AddSample(s);
            var iz = new Fixtures.Zone();
            iz.Gens.Add(Fixtures.G(53, sample));
            uint inst = b.AddInstrument("ThisInstrumentNameIsLongerThanTwenty", new[] { iz });
            var pz = new Fixtures.Zone();
            pz.Gens.Add(Fixtures.G(41, inst));
            b.AddPreset(0, 0, "ThisPresetNameIsLongerThanTwenty", new[] { pz });
            SoundFont? nf = MustLoad(b.Build(false));
            if (nf is not null)
            {
                using (nf)
                {
                    Check.That(nf.GetSample(0).Name.Length == 20, "long sample name truncated to 20");
                    Check.That(nf.GetInstrument(0).Name.Length == 20, "long instrument name truncated to 20");
                    Check.That(nf.GetPreset(0).Name.Length == 20, "long preset name truncated to 20");
                }
            }
        }

        {
            byte[] fdBytes = MainFont().Build(false);
            string path = Path.Combine(dir, "parse_tmp.sf2");
            Check.That(Fixtures.WriteFile(path, fdBytes), "write fd temp file");
            using (var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                SoundFont? ff = null;
                try
                {
                    ff = SoundFont.Load(handle, ownsHandle: false);
                    Check.That(true, "SafeFileHandle load succeeds");
                }
                catch (Exception ex)
                {
                    Check.RecordFailure($"SafeFileHandle load failed: {ex.Message}");
                }

                if (ff is not null)
                {
                    using (ff)
                    {
                        Check.That(ff.Info.Name == "TestFont", "fd info name");
                    }
                }

                Check.That(!handle.IsClosed, "borrowed handle stays open after font dispose");
            }
        }

        {
            var rb = new Fixtures.Builder();
            var a = new Fixtures.SampleSpec { Name = "A", Data = new short[] { 1, 2 }, Rate = 44100 };
            uint sa = rb.AddSample(a);
            var c = new Fixtures.SampleSpec { Name = "C", Data = new short[] { 3, 4 }, Rate = 22050 };
            uint sc = rb.AddSample(c);
            var za = new Fixtures.Zone();
            za.Gens.Add(Fixtures.G(53, sa));
            var zc = new Fixtures.Zone();
            zc.Gens.Add(Fixtures.G(53, sc));
            uint i0 = rb.AddInstrument("I0", new[] { za, zc });
            var p0 = new Fixtures.Zone();
            p0.Gens.Add(Fixtures.G(41, i0));
            rb.AddPreset(0, 0, "Mix", new[] { p0 });
            var glob = new Fixtures.Zone();
            glob.Gens.Add(Fixtures.G(48, 0));
            rb.AddPreset(0, 1, "GlobalOnly", new[] { glob });
            SoundFont? rf = MustLoad(rb.Build(false));
            if (rf is not null)
            {
                using (rf)
                {
                    uint[] rates = rf.GetPresetSampleRates(0);
                    Check.That(rates.Length == 2, "sample rates count 2");
                    Check.That(rates.Length == 2 && rates[0] == 22050 && rates[1] == 44100, "sample rates ascending distinct");
                    Check.That(rf.GetPresetSampleRates(1).Length == 0, "global-only preset has no rates");
                    Check.Throws<ArgumentOutOfRangeException>(() => rf.GetPresetSampleRates(2), "sample rates bad index throws");
                }
            }
        }

        {
            byte[] srcBytes = MainFont().Build(false);
            var source = new MemSource(srcBytes);
            SoundFont? sf = null;
            try
            {
                sf = SoundFont.Load(source);
                Check.That(true, "custom source load succeeds");
            }
            catch (Exception ex)
            {
                Check.RecordFailure($"custom source load failed: {ex.Message}");
            }

            if (sf is not null)
            {
                Check.That(sf.Info.Name == "TestFont", "custom source info name");
                Check.That(source.Destroyed == 0, "custom source not destroyed before close");
                sf.Dispose();
                Check.That(source.Destroyed == 1, "custom source destroyed once on close");
                sf.Dispose();
                Check.That(source.Destroyed == 1, "custom source destroyed exactly once after double dispose");
            }
        }
    }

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

    private static string? InfoValue(SoundFont font, string id)
    {
        for (int i = 0; i < font.InfoFieldCount; i++)
        {
            SoundFontInfoField field = font.GetInfoField(i);
            if (field.Id == id)
            {
                return field.Value;
            }
        }

        return null;
    }

    private static Fixtures.Builder MainFont()
    {
        var b = new Fixtures.Builder();
        b.AddInfo("irom", "ROM");
        b.AddInfo("IPRD", "Product");
        b.AddInfo("ICOP", "Copyright");
        b.AddInfo("IENG", "Engineer");
        b.AddInfo("ISFT", "Software");
        b.AddInfo("ICMT", "Comment");
        b.AddInfo("ICRD", "2026-01-01");

        var s0 = new Fixtures.SampleSpec { Name = "S0", Data = new short[] { 1, 2, 3, 4 } };
        uint sample0 = b.AddSample(s0);

        var s1 = new Fixtures.SampleSpec { Name = "S1", Rate = 22050, Pitch = 72, Correction = -3 };
        uint sample1 = b.AddSample(s1);

        var s2 = new Fixtures.SampleSpec { Name = "S2", Data = new short[] { 10, 11, 12 }, Rate = 48000, Pitch = 36, Correction = 2 };
        uint sample2 = b.AddSample(s2);

        var global = new Fixtures.Zone();
        global.Gens.Add(Fixtures.G(48, 100));
        var local = new Fixtures.Zone();
        local.Gens.Add(Fixtures.G(53, sample0));
        local.Gens.Add(Fixtures.Range(43, 0, 127));
        local.Mods.Add(new Fixtures.Mod { Dest = 0x0100, Src1 = 0x0502, Amount = -960 });
        uint inst0 = b.AddInstrument("InstA", new[] { global, local });

        var i1 = new Fixtures.Zone();
        i1.Gens.Add(Fixtures.G(53, sample1));
        uint inst1 = b.AddInstrument("InstB", new[] { i1 });

        var i2 = new Fixtures.Zone();
        i2.Gens.Add(Fixtures.G(53, sample2));
        uint inst2 = b.AddInstrument("InstC", new[] { i2 });

        var p0g = new Fixtures.Zone();
        p0g.Gens.Add(Fixtures.G(48, 20));
        var p0l = new Fixtures.Zone();
        p0l.Gens.Add(Fixtures.G(41, inst0));
        b.AddPreset(0, 0, "PresetA", new[] { p0g, p0l });

        var p1 = new Fixtures.Zone();
        p1.Gens.Add(Fixtures.G(41, inst1));
        b.AddPreset(0, 1, "PresetB", new[] { p1 });

        var p2 = new Fixtures.Zone();
        p2.Gens.Add(Fixtures.G(41, inst2));
        b.AddPreset(128, 0, "PresetC", new[] { p2 });

        var p3 = new Fixtures.Zone();
        p3.Gens.Add(Fixtures.G(41, inst0));
        b.AddPreset(3, 7, "PresetD", new[] { p3 });
        return b;
    }

    private sealed class MemSource : ISoundFontSource
    {
        private readonly byte[] _data;

        public MemSource(byte[] data)
        {
            _data = data;
        }

        public int Destroyed { get; private set; }

        public long Length => _data.Length;

        public int Read(long offset, Span<byte> destination)
        {
            if (offset >= _data.Length)
            {
                return 0;
            }

            int count = (int)Math.Min((long)destination.Length, _data.Length - offset);
            _data.AsSpan((int)offset, count).CopyTo(destination);
            return count;
        }

        public void Dispose()
        {
            Destroyed++;
        }
    }
}
