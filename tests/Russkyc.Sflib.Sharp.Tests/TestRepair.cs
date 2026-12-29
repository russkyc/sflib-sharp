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

internal static class TestRepair
{
    public static void Run(string dir)
    {
        string repairDir = Path.Combine(dir, "repair");
        Check.That(Fixtures.MakeDir(repairDir), "make repair dir");

        byte[] clean = BuildFont();
        byte[] doubled = new byte[clean.Length * 2];
        Array.Copy(clean, doubled, clean.Length);
        Array.Copy(clean, 0, doubled, clean.Length, clean.Length);

        {
            string file = Path.Combine(repairDir, "clean.sf2");
            Check.That(Fixtures.WriteFile(file, clean), "write clean");
            RepairResult r = SoundFont.RepairFile(file);
            Check.That(r.State == RepairState.Clean, "repair clean state");
            Check.That(r.DeclaredEnd == (ulong)clean.Length, "repair clean declaredEnd");
            Check.That(r.StoredSize == (ulong)clean.Length, "repair clean storedSize");
            Check.That(Fixtures.ReadFile(file).AsSpan().SequenceEqual(clean), "clean unchanged (dry)");

            r = SoundFont.RepairFile(file, truncate: true);
            Check.That(r.State == RepairState.Clean, "repair clean with truncate state");
            Check.That(Fixtures.ReadFile(file).AsSpan().SequenceEqual(clean), "clean unchanged (truncate)");
        }

        {
            string file = Path.Combine(repairDir, "duplicate.sf2");
            Check.That(Fixtures.WriteFile(file, doubled), "write doubled");
            RepairResult r = SoundFont.RepairFile(file);
            Check.That(r.State == RepairState.Duplicate, "repair duplicate state");
            Check.That(r.DeclaredEnd == (ulong)clean.Length, "repair duplicate declaredEnd");
            Check.That(r.StoredSize == (ulong)doubled.Length, "repair duplicate storedSize");
            Check.That(Fixtures.ReadFile(file).AsSpan().SequenceEqual(doubled), "duplicate unchanged (dry run)");
        }

        {
            string file = Path.Combine(repairDir, "repaired.sf2");
            Check.That(Fixtures.WriteFile(file, doubled), "write doubled for repair");
            RepairResult r = SoundFont.RepairFile(file, truncate: true);
            Check.That(r.State == RepairState.Repaired, "repair repaired state");
            Check.That(r.DeclaredEnd == (ulong)clean.Length, "repair repaired declaredEnd");
            Check.That(r.StoredSize == (ulong)doubled.Length, "repair repaired storedSize");
            byte[] repaired = Fixtures.ReadFile(file);
            Check.That(repaired.Length == clean.Length, "repaired size");
            Check.That(repaired.AsSpan().SequenceEqual(clean), "repaired bytes equal clean");

            using SoundFont f = SoundFont.Load(file);
            Check.That((f.Info.Warnings & SoundFontWarnings.TrailingData) == 0, "repaired has no trailing warning");
            Check.That(f.FindPreset(0, 0) == 0, "repaired preset found");
        }

        {
            string file = Path.Combine(repairDir, "mismatch.sf2");
            byte[] mismatch = (byte[])doubled.Clone();
            mismatch[^1] ^= 0xFF;
            ExpectTrailing(mismatch, file, truncate: false);
            ExpectTrailing(mismatch, file, truncate: true);
        }

        {
            byte[] one = new byte[clean.Length + 1];
            Array.Copy(clean, one, clean.Length);
            string file = Path.Combine(repairDir, "extra1.sf2");
            ExpectTrailing(one, file, truncate: false);
        }

        {
            byte[] many = new byte[clean.Length + 1000];
            Array.Copy(clean, many, clean.Length);
            for (int i = clean.Length; i < many.Length; i++)
            {
                many[i] = 0xAA;
            }

            string file = Path.Combine(repairDir, "extra1000.sf2");
            ExpectTrailing(many, file, truncate: true);
        }

        {
            byte[] between = new byte[clean.Length + clean.Length / 2];
            Array.Copy(clean, between, clean.Length);
            Array.Copy(clean, 0, between, clean.Length, clean.Length / 2);
            string file = Path.Combine(repairDir, "between.sf2");
            ExpectTrailing(between, file, truncate: false);
        }

        {
            byte[] over = new byte[doubled.Length + 1];
            Array.Copy(doubled, over, doubled.Length);
            string file = Path.Combine(repairDir, "over.sf2");
            ExpectTrailing(over, file, truncate: true);
        }

        {
            string file = Path.Combine(repairDir, "truncated.sf2");
            byte[] truncated = clean.AsSpan(0, clean.Length - 1).ToArray();
            Check.That(Fixtures.WriteFile(file, truncated), "write truncated");
            Check.ThrowsSoundFont(SoundFontStatus.Truncated, () => SoundFont.RepairFile(file), "repair truncated status");
            Check.That(Fixtures.ReadFile(file).AsSpan().SequenceEqual(truncated), "truncated unchanged");
        }

        {
            string file = Path.Combine(repairDir, "garbage.sf2");
            byte[] garbage = new byte[11];
            for (int i = 0; i < garbage.Length; i++)
            {
                garbage[i] = (byte)'x';
            }

            Check.That(Fixtures.WriteFile(file, garbage), "write garbage");
            Check.Throws<SoundFontException>(() => SoundFont.RepairFile(file), "repair garbage throws");
            Check.That(Fixtures.ReadFile(file).AsSpan().SequenceEqual(garbage), "garbage unchanged");
        }

        {
            string file = Path.Combine(repairDir, "empty.sf2");
            Check.That(Fixtures.WriteFile(file, Array.Empty<byte>()), "write empty");
            Check.Throws<SoundFontException>(() => SoundFont.RepairFile(file), "repair empty throws");
            Check.That(Fixtures.ReadFile(file).Length == 0, "empty unchanged");
        }

        {
            using SoundFont f = SoundFont.Load(doubled);
            Check.That((f.Info.Warnings & SoundFontWarnings.TrailingData) != 0, "doubled load warns trailing");
        }

        {
            using SoundFont f = SoundFont.Load(clean);
            Check.That((f.Info.Warnings & SoundFontWarnings.TrailingData) == 0, "clean load no trailing warning");
        }

        {
            string file = Path.Combine(repairDir, "missing.sf2");
            Check.ThrowsSoundFont(SoundFontStatus.IoError, () => SoundFont.RepairFile(file), "repair missing is IoError");
            Check.Throws<ArgumentNullException>(() => SoundFont.RepairFile(null!), "repair null path throws");
        }
    }

    private static byte[] BuildFont()
    {
        var b = new Fixtures.Builder();
        var s = new Fixtures.SampleSpec { Name = "S", Data = new short[] { 1, 2, 3, 4 } };
        uint sample = b.AddSample(s);
        var iz = new Fixtures.Zone();
        iz.Gens.Add(Fixtures.G(53, sample));
        uint inst = b.AddInstrument("I", new[] { iz });
        var pz = new Fixtures.Zone();
        pz.Gens.Add(Fixtures.G(41, inst));
        b.AddPreset(0, 0, "P", new[] { pz });
        return b.Build(false);
    }

    private static void ExpectTrailing(byte[] data, string file, bool truncate)
    {
        Check.That(Fixtures.WriteFile(file, data), "write trailing case");
        Check.ThrowsSoundFont(
            SoundFontStatus.TrailingData,
            () => SoundFont.RepairFile(file, truncate),
            "repair trailing status");
        Check.That(Fixtures.ReadFile(file).AsSpan().SequenceEqual(data), "trailing case unchanged");
    }
}
