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

using System.Runtime.CompilerServices;
using Russkyc.Sflib.Sharp;

namespace Russkyc.Sflib.Sharp.Tests;

internal static class Check
{
    public static int Checks { get; private set; }

    public static int Failures { get; private set; }

    public static void That(bool condition, string expr, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        Checks++;
        if (!condition)
        {
            Failures++;
            Console.WriteLine($"FAIL {Path.GetFileName(file)}:{line}: {expr}");
        }
    }

    public static void Equal<T>(T expected, T actual, string expr, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        Checks++;
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            Failures++;
            Console.WriteLine($"FAIL {Path.GetFileName(file)}:{line}: {expr} (expected {expected}, got {actual})");
        }
    }

    public static void Throws<T>(Action action, string expr, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        where T : Exception
    {
        Checks++;
        try
        {
            action();
            Failures++;
            Console.WriteLine($"FAIL {Path.GetFileName(file)}:{line}: {expr} (no exception)");
        }
        catch (T)
        {
        }
        catch (Exception ex)
        {
            Failures++;
            Console.WriteLine($"FAIL {Path.GetFileName(file)}:{line}: {expr} (got {ex.GetType().Name}: {ex.Message})");
        }
    }

    public static void ThrowsSoundFont(SoundFontStatus expected, Action action, string expr, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        Checks++;
        try
        {
            action();
            Failures++;
            Console.WriteLine($"FAIL {Path.GetFileName(file)}:{line}: {expr} (no exception)");
        }
        catch (SoundFontException ex)
        {
            if (ex.Status != expected)
            {
                Failures++;
                Console.WriteLine($"FAIL {Path.GetFileName(file)}:{line}: {expr} (expected {expected}, got {ex.Status}: {ex.Message})");
            }
        }
        catch (Exception ex)
        {
            Failures++;
            Console.WriteLine($"FAIL {Path.GetFileName(file)}:{line}: {expr} (got {ex.GetType().Name}: {ex.Message})");
        }
    }

    public static void RecordFailure(string message, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        Checks++;
        Failures++;
        Console.WriteLine($"FAIL {Path.GetFileName(file)}:{line}: {message}");
    }
}
