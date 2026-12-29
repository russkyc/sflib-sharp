# Android Guide

Russkyc.Sflib.Sharp targets plain `net10.0` and uses only BCL APIs, so Android apps (`net10.0-android` or newer) reference the same NuGet package. There is no JNI wrapper, no P/Invoke and no extra native library.

## Table of Contents

1. [Loading a Font on Android](#loading-a-font-on-android)
2. [Writing Output on Android](#writing-output-on-android)
3. [Native AOT Publishing](#native-aot-publishing)
4. [Smoke App and Headless Benchmark](#smoke-app-and-headless-benchmark)
5. [Mobile Notes](#mobile-notes)

## Loading a Font on Android

The loader needs random access to the file, so pick the path that matches your source:

| Source | How to load it | Ownership |
|---|---|---|
| SAF file descriptor | Borrow `ParcelFileDescriptor.Fd` as `SafeFileHandle`, call `Load(handle, ownsHandle: false)` | You keep the descriptor alive |
| Detached file descriptor | `pfd.DetachFd()`, wrap in `SafeFileHandle(fd, ownsHandle: true)`, call `Load(handle, ownsHandle: true)` | Font closes the fd |
| Seekable `Stream` | `Load(stream, leaveOpen: ...)` | You control disposal |
| Small buffer in memory | `Load(ReadOnlyMemory<byte>)` | Keep the buffer valid until dispose |
| Non-seekable content stream | Stage to a cache file, then `Load(cachePath)` | You delete the cache file |
| Custom backend | Implement `ISoundFontSource` | Font disposes it |

### Borrowed ParcelFileDescriptor

```csharp
using Android.Content;
using Android.OS;
using Microsoft.Win32.SafeHandles;
using Russkyc.Sflib.Sharp;

// Open the document from a picker
using ParcelFileDescriptor pfd = resolver.OpenFileDescriptor(uri, "r")!;

// Borrow the fd; ownsHandle false leaves the descriptor owned by pfd
using var handle = new SafeFileHandle((nint)pfd.Fd, ownsHandle: false);
using var font = SoundFont.Load(handle, ownsHandle: false);

// Use the font while pfd, handle and font are all alive
SoundFontPreset preset = font.GetPreset(0);
Console.WriteLine(preset.Name);
```

Keep the `ParcelFileDescriptor` alive for the whole lifetime of the font, and dispose in order: font, handle, then pfd (the `using` order above does this). If you need to return the font from a method, wrap all three in a small `IDisposable` owner so the descriptor is not closed early.

### Staging a Non-Seekable Stream

Some content providers return a pipe instead of a seekable file. `Load(Stream)` requires `CanRead` and `CanSeek` and throws `ArgumentException` otherwise. Copy the stream to cache first:

```csharp
string cache = Path.Combine(context.CacheDir!.AbsolutePath, $"font-{Guid.NewGuid():N}.sf2");
try
{
    // Copy the content stream into a seekable cache file
    using (Stream input = resolver.OpenInputStream(uri)!)
    using (FileStream file = File.Create(cache))
        input.CopyTo(file);

    using SoundFont font = SoundFont.Load(cache);
    // Use the font while the cache file exists
}
finally
{
    File.Delete(cache);
}
```

## Writing Output on Android

```csharp
// Write straight into a SAF output document. Non-seekable streams are fine.
using Stream output = resolver.OpenOutputStream(outUri)!;
font.SplitToStream(0, output);
```

- `SplitToStream` never seeks, flushes or disposes your stream. If it fails or is cancelled, partial bytes may remain in the document; delete it with `DocumentsContract` or overwrite on retry.
- `SplitToFile` works with normal paths (app-private/cache) and deletes partial files on failure.
- `SplitToMemory` is capped at 256 MiB; stream larger presets instead.
- Batch splitting writes to a directory; for a SAF tree, loop presets and call `SplitToStream`.
- `EstimateSplitSize` gives the exact byte count before opening an output document.

## Native AOT Publishing

The library has no reflection, dynamic code or partial types, and publishes cleanly with the Android workload:

```bash
dotnet publish tests/Russkyc.Sflib.Sharp.AndroidSmoke -f net11.0-android -c Release -r android-arm64 \
  -p:PublishAot=true -p:IlcTreatWarningsAsErrors=true -p:ILLinkTreatWarningsAsErrors=true
```

The resulting APK contains `lib/arm64-v8a/libRusskyc.Sflib.Sharp.AndroidSmoke.so` and no managed assemblies. `tests/Russkyc.Sflib.Sharp.AndroidSmoke` is a small programmatic Activity kept out of `Russkyc.Sflib.Sharp.slnx`; it checks memory/path/stream/handle/ParcelFileDescriptor loading, splits, resampling, dithering, cancellation cleanup and dispose behavior.

## Smoke App and Headless Benchmark

`DeviceBench` scans `Android/data/com.russkyc.sflibsharp.smoke/files/fonts/*.sf2` and times 10 loads and 3 splits per font. It verifies `estimate == file length` and reparses each output, then deletes the output.

```bash
# First launch lets the app create its files/fonts directory
adb shell am start -W -n <resolved-activity>

# Copy real fonts into the app directory
adb push "font.sf2" /sdcard/Android/data/com.russkyc.sflibsharp.smoke/files/fonts/

# Launch headlessly and read the results from logcat
adb logcat -c
adb shell am start -W -n <resolved-activity>
adb logcat -d -s SflibSharp
```

The activity name can be resolved with `adb shell cmd package resolve-activity --brief com.russkyc.sflibsharp.smoke`.

A note from the tablet run: creating the `fonts` directory with `adb shell mkdir` before launching the app caused `UnauthorizedAccessException` when the app listed it (FUSE ownership). Letting the app create the directory on first launch fixed it, and fonts are pushed in afterward.

Verified on an Infinix X1103 tablet (Android 16/API 36, arm64-v8a): 40 smoke checks passed, and four real fonts from 30 MB to 1.6 GB split and reparsed with verify=OK. Numbers are in [PERFORMANCE.md](PERFORMANCE.md#android-tablet).

## Mobile Notes

- Loading reads only INFO and `pdta` tables; PCM streams in 64 KiB chunks during splits.
- Batch splitting is sequential; run it on a background thread or use the thin `*Async` wrappers (`SplitToFileAsync`, `SplitToStreamAsync`, `SplitBatchAsync`, and so on) with a `CancellationToken`.
- The async wrappers use one thread-pool thread per call; `SplitBatchAsync` still processes presets sequentially. Serialize multiple concurrent splits behind one worker or `SemaphoreSlim(1, 1)`.
- One `SoundFont` is single-threaded. Use separate handles for concurrent work.
