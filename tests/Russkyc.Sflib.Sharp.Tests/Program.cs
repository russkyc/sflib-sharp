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

namespace Russkyc.Sflib.Sharp.Tests;

internal static class Program
{
    private static int Main()
    {
        string dir = Directory.CreateTempSubdirectory("sflib-sharp-tests-").FullName;
        try
        {
            try
            {
                TestParse.Run(dir);
                TestMalformed.Run();
                TestRoundtrip.Run(dir);
                TestResample.Run();
                TestRepair.Run(dir);
                TestSources.Run(dir);
                TestSplitExtra.Run(dir);
                TestAsync.Run(dir);
            }
            catch (Exception ex)
            {
                Check.RecordFailure($"unhandled {ex.GetType().Name}: {ex.Message}");
            }
        }
        finally
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        Console.WriteLine($"{Check.Checks} checks, {Check.Failures} failure(s)");
        return Check.Failures == 0 ? 0 : 1;
    }
}
