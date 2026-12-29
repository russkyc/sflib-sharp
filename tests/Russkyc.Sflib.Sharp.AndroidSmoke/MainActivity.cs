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

using Android.App;
using Android.OS;
using Android.Util;
using Android.Widget;

namespace Russkyc.Sflib.Sharp.AndroidSmoke;

[Activity(Label = "Russkyc.Sflib.Sharp Smoke", MainLauncher = true)]
public sealed class MainActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        string filesDir = FilesDir!.AbsolutePath;
        string summary = SmokeTests.Run(filesDir);
        IReadOnlyList<string> bench = DeviceBench.Run(filesDir, GetExternalFilesDir(null)?.AbsolutePath);
        Log.Info("SflibSharp", summary);
        foreach (string line in bench)
        {
            Log.Info("SflibSharp", line);
        }

        var textView = new TextView(this)
        {
            Text = summary + "\n" + string.Join("\n", bench),
        };
        SetContentView(textView);
    }
}
