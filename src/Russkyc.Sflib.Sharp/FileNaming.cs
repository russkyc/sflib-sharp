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

using System.Globalization;
using System.Text;

namespace Russkyc.Sflib.Sharp;

internal static class FileNaming
{
    public static string SanitizeName(ReadOnlySpan<byte> nameField)
    {
        int inputLength = nameField.IndexOf((byte)0);
        if (inputLength < 0)
        {
            inputLength = nameField.Length;
        }

        var spaced = new List<byte>(inputLength);
        for (int i = 0; i < inputLength; i++)
        {
            byte c = nameField[i];
            bool forbidden = c < 0x20 || c is (byte)'<' or (byte)'>' or (byte)':' or (byte)'"' or
                             (byte)'/' or (byte)'\\' or (byte)'|' or (byte)'?' or (byte)'*';
            spaced.Add(forbidden ? (byte)' ' : c);
        }

        var words = new List<byte>(spaced.Count + 8);
        for (int i = 0; i < spaced.Count; i++)
        {
            byte c = spaced[i];
            bool upper = c is >= (byte)'A' and <= (byte)'Z';
            if (upper && i > 0)
            {
                byte prev = spaced[i - 1];
                bool prevLower = prev is >= (byte)'a' and <= (byte)'z';
                bool prevUpper = prev is >= (byte)'A' and <= (byte)'Z';
                bool nextLower = i + 1 < spaced.Count &&
                                 spaced[i + 1] is >= (byte)'a' and <= (byte)'z';
                if (prevLower || (prevUpper && nextLower))
                {
                    words.Add((byte)' ');
                }
            }

            words.Add(c);
        }

        var output = new List<byte>(words.Count);
        bool prevSpace = false;
        foreach (byte c in words)
        {
            if (c == (byte)' ')
            {
                if (!prevSpace && output.Count > 0)
                {
                    output.Add((byte)' ');
                }

                prevSpace = true;
            }
            else
            {
                output.Add(c);
                prevSpace = false;
            }
        }

        while (output.Count > 0 && (output[^1] == (byte)' ' || output[^1] == (byte)'.'))
        {
            output.RemoveAt(output.Count - 1);
        }

        int lead = 0;
        while (lead < output.Count && output[lead] == (byte)'.')
        {
            lead++;
        }

        if (lead > 0)
        {
            output.RemoveRange(0, lead);
        }

        if (output.Count > 100)
        {
            int cut = 100;
            while (cut > 0 && (output[cut] & 0xC0) == 0x80)
            {
                cut--;
            }

            output.RemoveRange(cut, output.Count - cut);
            while (output.Count > 0 && (output[^1] == (byte)' ' || output[^1] == (byte)'.'))
            {
                output.RemoveAt(output.Count - 1);
            }
        }

        bool atWordStart = true;
        for (int i = 0; i < output.Count; i++)
        {
            byte c = output[i];
            if (c == (byte)' ')
            {
                atWordStart = true;
                continue;
            }

            if (atWordStart && c is >= (byte)'a' and <= (byte)'z')
            {
                output[i] = (byte)(c - (byte)'a' + (byte)'A');
            }

            atWordStart = false;
        }

        bool onlyPadding = true;
        foreach (byte c in output)
        {
            if (c != (byte)'_' && c != (byte)' ')
            {
                onlyPadding = false;
                break;
            }
        }

        if (output.Count == 0 || onlyPadding)
        {
            return "preset";
        }

        var stem = new List<byte>();
        foreach (byte c in output)
        {
            if (c == (byte)'.')
            {
                break;
            }

            stem.Add(c is >= (byte)'a' and <= (byte)'z' ? (byte)(c - (byte)'a' + (byte)'A') : c);
        }

        if (IsReserved(stem))
        {
            output.Add((byte)'_');
        }

        return Encoding.UTF8.GetString(output.ToArray());
    }

    public static string ExpandTemplate(string template, uint bank, uint program, string name, uint index)
    {
        var result = new StringBuilder(template.Length + 16);
        int i = 0;
        while (i < template.Length)
        {
            ReadOnlySpan<char> rest = template.AsSpan(i);
            if (rest.StartsWith("{bank}"))
            {
                result.Append(bank.ToString(CultureInfo.InvariantCulture));
                i += 6;
            }
            else if (rest.StartsWith("{prog}"))
            {
                result.Append(program.ToString(CultureInfo.InvariantCulture));
                i += 6;
            }
            else if (rest.StartsWith("{name}"))
            {
                result.Append(name);
                i += 6;
            }
            else if (rest.StartsWith("{idx}"))
            {
                result.Append(index.ToString(CultureInfo.InvariantCulture));
                i += 5;
            }
            else
            {
                result.Append(template[i]);
                i++;
            }
        }

        return result.ToString();
    }

    public static string WithSuffix(string name, uint n)
    {
        int dot = name.LastIndexOf('.');
        int slash = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
        string suffix = "-" + n.ToString(CultureInfo.InvariantCulture);
        if (dot >= 0 && (slash < 0 || dot > slash))
        {
            return name[..dot] + suffix + name[dot..];
        }

        return name + suffix;
    }

    public static string UniqueName(string baseName, HashSet<string> used)
    {
        if (!used.Contains(baseName))
        {
            return baseName;
        }

        for (uint n = 2;; n++)
        {
            string candidate = WithSuffix(baseName, n);
            if (!used.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    public static string JoinPath(string directory, string name)
    {
        if (directory.Length == 0)
        {
            return name;
        }

        char last = directory[^1];
        return last is '/' or '\\' ? directory + name : directory + '/' + name;
    }

    private static bool IsReserved(List<byte> stem)
    {
        ReadOnlySpan<string> reserved =
        [
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        ];
        foreach (string word in reserved)
        {
            if (stem.Count != word.Length)
            {
                continue;
            }

            bool same = true;
            for (int i = 0; i < stem.Count; i++)
            {
                if (stem[i] != (byte)word[i])
                {
                    same = false;
                    break;
                }
            }

            if (same)
            {
                return true;
            }
        }

        return false;
    }
}
