// AppleCat, an accessible IRC client for Linux
// Copyright (C) 2026 Jeremiah Ticket
//
// This program is free software: you can redistribute it and/or modify it under
// the terms of the GNU General Public License as published by the Free Software
// Foundation, either version 3 of the License, or (at your option) any later
// version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
// PARTICULAR PURPOSE. See the GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along with
// this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace AppleCat.Linux;

/// <summary>
/// Plays sound files with libsox, in this program. It reads more kinds of files than we could, and
/// plays them through PulseAudio, which PipeWire answers for too, or through ALSA.
/// </summary>
public static unsafe partial class Sox
{
    private const string Library = "sox";

    /// <summary>What it is called on one system or another. Newer ones have a libsox that goes on under a longer name.</summary>
    private static readonly string[] _names = OperatingSystem.IsMacOS() ? [.. InHomebrew("sox", "libsox.dylib"), .. InHomebrew("sox_ng", "libsox_ng.dylib")]
        : ["libsox_ng.so.3", "libsox.so.3", "libsox.so"];

    /// <summary>Where Homebrew puts a library: in its own folder, or in that of a Mac with Intel.</summary>
    public static string[] InHomebrew(string formula, string library) =>
        [.. new[] { Environment.GetEnvironmentVariable("HOMEBREW_PREFIX"), "/opt/homebrew", "/usr/local" }.Where(p => Path.IsPathFullyQualified(p ?? "")).Distinct().Select(p => Path.Combine(p!, "opt", formula, "lib", library))];

    private static readonly Lazy<nint> _library = new(() => _names.Select(n => NativeLibrary.TryLoad(n, out var found) ? found : 0).FirstOrDefault(f => f != 0));

    /// <summary>What went wrong while it got ready, or null.</summary>
    private static readonly Lazy<string?> _start = new(Begin);

    /// <summary>The last thing it complained about on this thread.</summary>
    [ThreadStatic]
    private static string? _said;

    static Sox() => NativeLibrary.SetDllImportResolver(typeof(Sox).Assembly, (name, _, _) => name == Library ? _library.Value : 0);

    internal const string NotThere = "libsox isn't installed";

    /// <summary>Why it can't play anything, or null.</summary>
    public static string? Problem => _start.Value;

    private static string? Begin()
    {
        if (_library.Value == 0)
        {
            return _names.Select(MissingFor).FirstOrDefault(m => m is not null) is { } missing ? $"libsox needs {missing}, which isn't installed" : NotThere;
        }

        // It writes problems on the terminal by itself, in the middle of what is there. They are told from here.
        // Where that is set comes after how much it says, a small number. Newer ones have the name of the program before both.
        var globals = (nint*)sox_get_globals();
        var at = globals[0] is > 0 and < 10 ? 1 : (int)globals[1] is > 0 and < 10 ? 2 : 0;
        if (at > 0)
        {
            globals[at] = (nint)(delegate* unmanaged<uint, nint, nint, nint, void>)&Listen;
        }

        return sox_format_init() != 0 || sox_init() != 0 ? "libsox couldn't start" : null;
    }

    /// <summary>
    /// What a library needs that isn't on this system, or null when it isn't there itself. libsox needs
    /// every one that it was made with, also for kinds of files that nobody plays.
    /// </summary>
    private static string? MissingFor(string name)
    {
        try
        {
            NativeLibrary.Load(name);
            return null;
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException)
        {
            return MissingIn(e.Message, name);
        }
    }

    /// <summary>The library that the system's own words say isn't there, unless it is the one that was asked for.</summary>
    internal static string? MissingIn(string said, string asked) =>
        Missing().Matches(said).Select(m => m.Groups[1].Value).FirstOrDefault(n => n != asked && n != "lib" + asked && !n.StartsWith(asked + ".", StringComparison.Ordinal));

    [GeneratedRegex(@"([^\s/:]+\.so[^\s/:]*): cannot open shared object file")]
    private static partial Regex Missing();

    /// <summary>Why a file can't be read, or null.</summary>
    public static string? WhyNot(string file)
    {
        if (Problem is { } problem)
        {
            return problem;
        }

        _said = null;
        var from = sox_open_read(file, null, 0, null);
        var said = from is null ? _said ?? Path.GetFileName(file) + " can't be read" : null;
        Close(from);
        return said is null ? null : WithHint(said);
    }

    /// <summary>Some systems have most kinds of files, and what plays them, in packages beside libsox.</summary>
    internal static string WithHint(string said) => said.Contains("no handler", StringComparison.Ordinal) && !OperatingSystem.IsMacOS()
        ? said.TrimEnd('.') + ". On Debian and Ubuntu, the package libsox-fmt-all has what is missing" : said;

    [UnmanagedCallersOnly]
    private static void Listen(uint level, nint source, nint format, nint arguments)
    {
        // One is for what failed. The rest is only good to know.
        if (level == 1)
        {
            var text = stackalloc byte[512];
            _ = vsnprintf(text, 512, format, arguments);
            _said = Marshal.PtrToStringUTF8((nint)text);
        }
    }

    /// <summary>Plays a file and waits until it has ended.</summary>
    /// <param name="driver">What of libsox plays it: pulseaudio, alsa or coreaudio.</param>
    /// <param name="device">What the driver knows the device as, or nothing for the usual one.</param>
    /// <returns>What went wrong before anything was heard, or null.</returns>
    public static string? Play(string file, double strength, string driver, string device, CancellationToken stop)
    {
        if (Problem is { } problem)
        {
            return problem;
        }

        _said = null;
        Format* from = null, to = null;
        try
        {
            from = sox_open_read(file, null, 0, null);
            if (from is null)
            {
                return _said ?? Path.GetFileName(file) + " can't be read";
            }

            var signal = from->Signal;
            signal.Headroom = null;
            to = sox_open_write(device.Length > 0 ? device : "default", &signal, 0, driver, 0, 0);
            return to is null ? _said ?? "It can't be reached" : Flow(from, to, strength, stop);
        }
        finally
        {
            Close(from);
            Close(to);
        }
    }

    private static string? Flow(Format* from, Format* to, double strength, CancellationToken stop)
    {
        var chain = sox_create_effects_chain(&from->Encoding, &to->Encoding);
        var handle = GCHandle.Alloc(stop);
        try
        {
            // Each changes this to what comes out of it.
            var signal = from->Signal;
            var isReady = Add(chain, "input", null, (nint)from, &signal, &signal)
                && Add(chain, "vol", strength.ToString("0.####", CultureInfo.InvariantCulture), 0, &signal, &signal)
                && (signal.Rate == to->Signal.Rate || Add(chain, "rate", null, 0, &signal, &to->Signal))
                && (signal.Channels == to->Signal.Channels || Add(chain, "channels", null, 0, &signal, &to->Signal))
                && Add(chain, "output", null, (nint)to, &signal, &to->Signal);
            if (!isReady)
            {
                return _said ?? "It can't be played as it is";
            }

            // Once it plays, whatever happens is no reason to play it again with something else.
            _ = sox_flow_effects(chain, &GoOn, GCHandle.ToIntPtr(handle));
            return null;
        }
        finally
        {
            handle.Free();
            sox_delete_effects_chain(chain);
        }
    }

    /// <param name="value">What to tell it, if anything.</param>
    /// <param name="format">For the two ends of the chain, what they read from or write to.</param>
    private static bool Add(nint chain, string name, string? value, nint format, Signal* before, Signal* after)
    {
        var effect = sox_create_effect(sox_find_effect(name));
        if (effect == 0)
        {
            return false;
        }

        var text = value is null ? format : Marshal.StringToCoTaskMemUTF8(value);
        try
        {
            // The ends take the format itself where others have a text.
            return sox_effect_options(effect, text == 0 ? 0 : 1, &text) == 0 && sox_add_effect(chain, effect, before, after) == 0;
        }
        finally
        {
            if (value is not null)
            {
                Marshal.FreeCoTaskMem(text);
            }

            free(effect);
        }
    }

    [UnmanagedCallersOnly]
    private static int GoOn(int isDone, nint stop) => ((CancellationToken)GCHandle.FromIntPtr(stop).Target!).IsCancellationRequested ? -1 : 0;

    private static void Close(Format* format)
    {
        if (format is not null)
        {
            _ = sox_close(format);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Signal
    {
        public double Rate;
        public uint Channels;
        public uint Precision;
        public ulong Length;
        public double* Headroom;
    }

    /// <summary>How it begins. The rest is its own.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Format
    {
        public nint File;
        public Signal Signal;
        public nint Encoding;
    }

    [LibraryImport(Library)]
    private static partial int sox_init();

    [LibraryImport(Library)]
    private static partial nint sox_get_globals();

    [LibraryImport(Library)]
    private static partial int sox_format_init();

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial Format* sox_open_read(string path, Signal* signal, nint encoding, string? kind);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial Format* sox_open_write(string path, Signal* signal, nint encoding, string kind, nint comments, nint mayOverwrite);

    [LibraryImport(Library)]
    private static partial int sox_close(Format* format);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sox_find_effect(string name);

    [LibraryImport(Library)]
    private static partial nint sox_create_effect(nint handler);

    [LibraryImport(Library)]
    private static partial int sox_effect_options(nint effect, int count, nint* values);

    [LibraryImport(Library)]
    private static partial nint sox_create_effects_chain(nint* before, nint* after);

    [LibraryImport(Library)]
    private static partial int sox_add_effect(nint chain, nint effect, Signal* before, Signal* after);

    [LibraryImport(Library)]
    private static partial int sox_flow_effects(nint chain, delegate* unmanaged<int, nint, int> goesOn, nint data);

    [LibraryImport(Library)]
    private static partial void sox_delete_effects_chain(nint chain);

    [LibraryImport("libc")]
    private static partial int vsnprintf(byte* text, nuint size, nint format, nint arguments);

    [LibraryImport("libc")]
    private static partial void free(nint pointer);
}
