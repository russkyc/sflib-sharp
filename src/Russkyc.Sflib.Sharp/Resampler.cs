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

internal sealed class Resampler
{
    private const int Taps = 48;
    private const int Phases = 64;
    private const double Pi = 3.14159265358979323846;

    private readonly float[] _coeff;
    private readonly double _step;
    private readonly ulong _inWords;
    private readonly ulong _outWords;
    private readonly List<float> _buf = new(4096);
    private ulong _inPos;
    private ulong _outPos;
    private int _start;
    private ulong _bufBase;

    public Resampler(uint inRate, uint outRate, ulong inWords, ulong outWords)
    {
        _inWords = inWords;
        _outWords = outWords;
        _step = outRate != 0 ? (double)inRate / outRate : 0.0;
        _coeff = new float[Phases * Taps];

        const double beta = 9.0;
        double cutoff = inRate != 0
            ? 0.945 * Math.Min(inRate, outRate) / (double)inRate
            : 0.0;
        double i0Beta = BesselI0(beta);
        Span<double> raw = stackalloc double[Taps];
        for (int p = 0; p < Phases; p++)
        {
            double frac = (double)p / Phases;
            double sum = 0.0;
            for (int j = 0; j < Taps; j++)
            {
                double d = j - 23.0 - frac;
                double r = d / 24.0;
                double window = 0.0;
                if (r > -1.0 && r < 1.0)
                {
                    window = BesselI0(beta * Math.Sqrt(1.0 - (r * r))) / i0Beta;
                }

                double c = cutoff * Sinc(cutoff * d) * window;
                raw[j] = c;
                sum += c;
            }

            double inv = sum != 0.0 ? 1.0 / sum : 0.0;
            for (int j = 0; j < Taps; j++)
            {
                _coeff[(p * Taps) + j] = (float)(raw[j] * inv);
            }
        }
    }

    public static bool ShouldResample(uint inRate, uint targetRate) =>
        targetRate != 0 && inRate > targetRate;

    public static ulong ResampledWords(ulong inWords, uint inRate, uint outRate)
    {
        if (inRate == 0 || outRate == 0)
        {
            return inWords;
        }

        ulong scaled = inWords * outRate;
        ulong words = scaled / inRate + (scaled % inRate != 0 ? 1UL : 0UL);
        return words == 0 ? 1UL : words;
    }

    public static short Quantize16(float x, bool dither, ref uint rng)
    {
        double scaled = (double)x * 32768.0;
        if (dither)
        {
            scaled += Uniform01(ref rng) - Uniform01(ref rng);
        }

        double q = Math.Round(scaled, MidpointRounding.AwayFromZero);
        if (q < -32768.0)
        {
            q = -32768.0;
        }
        else if (q > 32767.0)
        {
            q = 32767.0;
        }

        return (short)q;
    }

    public static int Quantize24(float x)
    {
        double scaled = (double)x * 8388608.0;
        double q = Math.Round(scaled, MidpointRounding.AwayFromZero);
        if (q < -8388608.0)
        {
            q = -8388608.0;
        }
        else if (q > 8388607.0)
        {
            q = 8388607.0;
        }

        return (int)q;
    }

    public void Push(ReadOnlySpan<float> input, List<float> output)
    {
        if (!input.IsEmpty)
        {
            for (int i = 0; i < input.Length; i++)
            {
                _buf.Add(input[i]);
            }

            _inPos += (ulong)input.Length;
        }

        Emit(output);
    }

    public void Flush(List<float> output)
    {
        _inPos = _inWords;
        Emit(output);
    }

    private static uint NextRand(ref uint s)
    {
        unchecked
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
        }

        return s;
    }

    private static double Uniform01(ref uint s) => (NextRand(ref s) >> 8) * (1.0 / 16777216.0);

    private static double BesselI0(double x)
    {
        double sum = 1.0;
        double term = 1.0;
        double half = x * x * 0.25;
        for (int k = 1; k < 64; k++)
        {
            term *= half / ((double)k * k);
            sum += term;
            if (term < 1e-15 * sum)
            {
                break;
            }
        }

        return sum;
    }

    private static double Sinc(double x)
    {
        if (x == 0.0)
        {
            return 1.0;
        }

        double px = Pi * x;
        return Math.Sin(px) / px;
    }

    private float SampleAt(ulong index)
    {
        if (index < _bufBase)
        {
            return 0.0f;
        }

        ulong rel = index - _bufBase;
        if (rel >= (ulong)(_buf.Count - _start))
        {
            return 0.0f;
        }

        return _buf[_start + (int)rel];
    }

    private void Emit(List<float> output)
    {
        while (_outPos < _outWords)
        {
            double pos = (double)_outPos * _step;
            double floorPos = Math.Floor(pos);
            long ipos = (long)floorPos;
            long needHi = ipos + 24;
            if (_inPos < _inWords && needHi >= (long)_inPos)
            {
                break;
            }

            double frac = pos - floorPos;
            int phase = (int)(frac * Phases);
            if (phase < 0)
            {
                phase = 0;
            }
            else if (phase >= Phases)
            {
                phase = Phases - 1;
            }

            int coeffBase = phase * Taps;
            long low = ipos - 23;
            double acc = 0.0;
            for (int j = 0; j < Taps; j++)
            {
                long idx = low + j;
                if (idx >= 0 && idx < (long)_inWords)
                {
                    acc += (double)SampleAt((ulong)idx) * _coeff[coeffBase + j];
                }
            }

            output.Add((float)acc);
            _outPos++;

            long nextPos = (long)Math.Floor((double)_outPos * _step);
            long keepFrom = nextPos - 23;
            if (keepFrom > (long)_bufBase)
            {
                ulong drop = (ulong)(keepFrom - (long)_bufBase);
                ulong avail = (ulong)(_buf.Count - _start);
                if (drop > avail)
                {
                    drop = avail;
                }

                _start += (int)drop;
                _bufBase += drop;
                if (_start >= 4096 && (ulong)_start * 2 >= (ulong)_buf.Count)
                {
                    _buf.RemoveRange(0, _start);
                    _start = 0;
                }
            }
        }
    }
}
