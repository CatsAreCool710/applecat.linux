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

using System.Runtime.InteropServices;
using AppleCat.Core;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace AppleCat.Linux;

/// <summary>
/// Plays sounds with ALSA itself, through its own library. It is on every Linux with sound, also where
/// no sound server runs, such as on a console. No other program is needed for it.
/// </summary>
public static partial class Alsa
{
    private const string Library = "libasound.so.2";
    private const string Usual = "default";
    private const int Playback = 0;
    private const int SignedSixteenBit = 2;
    private const int Interleaved = 3;

    /// <summary>How much is given to it at once, in microseconds. More only makes stopping later.</summary>
    private const uint Latency = 100_000;

    static unsafe Alsa()
    {
        try
        {
            // It writes problems on the terminal by itself, in the middle of what is there. They are told from here.
            _ = snd_lib_error_set_handler(&Ignore);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // Playing says so.
        }
    }

    /// <summary>
    /// Plays a WAV or AIFF file and waits until it has ended. Gives what went wrong, or null.
    /// </summary>
    /// <param name="device">The name of a device as ALSA has it, or nothing for the usual one.</param>
    public static string? Play(string file, float strength, string device, CancellationToken stop)
    {
        try
        {
            using WaveStream wave = Path.GetExtension(file).ToUpperInvariant() is ".AIF" or ".AIFF" ? new AiffFileReader(file) : new WaveFileReader(file);
            var sound = new SampleToWaveProvider16(new VolumeSampleProvider(wave.ToSampleProvider()) { Volume = strength });
            var opened = snd_pcm_open(out var pcm, device.Length > 0 ? device : Usual, Playback, 0);
            if (opened < 0)
            {
                return Said(opened);
            }

            try
            {
                return Write(pcm, sound, stop) is < 0 and var problem ? Said(problem) : null;
            }
            finally
            {
                _ = snd_pcm_close(pcm);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or NotSupportedException or ArgumentException or InvalidOperationException
            or DllNotFoundException or EntryPointNotFoundException)
        {
            return e.Message;
        }
    }

    /// <summary>What there is to play sounds on: what each is called, and what ALSA knows it as. Empty when it can't say.</summary>
    public static (string Name, string Id)[] ReadDevices()
    {
        var found = new List<(string, string)>();
        try
        {
            if (snd_device_name_hint(-1, "pcm", out var hints) < 0)
            {
                return [];
            }

            for (var at = 0; Marshal.ReadIntPtr(hints, at * nint.Size) is var hint && hint != 0; at++)
            {
                // Those that only record say so. The others say nothing, or that they play.
                if (Take(hint, "IOID") is not "Input" && Take(hint, "NAME") is { Length: > 0 } id && id != "null")
                {
                    // A description has two lines: the card, and what of it.
                    found.Add((Take(hint, "DESC") is { Length: > 0 } about ? about.ReplaceLineEndings(", ") : id, id));
                }
            }

            _ = snd_device_name_free_hint(hints);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // There is no ALSA.
        }

        return [.. found];
    }

    /// <summary>What it says can have more arguments, which are left alone.</summary>
    [UnmanagedCallersOnly]
    private static void Ignore(nint file, int line, nint function, int error, nint format)
    {
    }

    private static int Write(nint pcm, SampleToWaveProvider16 sound, CancellationToken stop)
    {
        var format = sound.WaveFormat;
        var problem = snd_pcm_set_params(pcm, SignedSixteenBit, Interleaved, (uint)format.Channels, (uint)format.SampleRate, 1, Latency);
        var buffer = new byte[format.BlockAlign * 2048];
        while (problem >= 0 && !stop.IsCancellationRequested && Read(sound, buffer) is > 0 and var count)
        {
            for (var at = 0; at < count && problem >= 0 && !stop.IsCancellationRequested;)
            {
                var written = snd_pcm_writei(pcm, buffer.AsSpan(at, count - at), (nuint)((count - at) / format.BlockAlign));

                // It ran dry, or the computer slept. That can be put right, and it goes on.
                problem = written < 0 ? snd_pcm_recover(pcm, (int)written, 1) : 0;
                at += (int)Math.Max(0, written) * format.BlockAlign;
            }
        }

        if (problem >= 0)
        {
            _ = stop.IsCancellationRequested ? snd_pcm_drop(pcm) : snd_pcm_drain(pcm);
        }

        return problem;
    }

    private static int Read(SampleToWaveProvider16 sound, byte[] buffer)
    {
        var count = sound.Read(buffer);
        return count - (count % sound.WaveFormat.BlockAlign);
    }

    private static string Said(int problem) => Marshal.PtrToStringUTF8(snd_strerror(problem)) ?? $"ALSA error {-problem}";

    private static string? Take(nint hint, string what)
    {
        var text = snd_device_name_get_hint(hint, what);
        try
        {
            return Marshal.PtrToStringUTF8(text);
        }
        finally
        {
            free(text);
        }
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int snd_pcm_open(out nint pcm, string name, int stream, int mode);

    [LibraryImport(Library)]
    private static partial int snd_pcm_set_params(nint pcm, int format, int access, uint channels, uint rate, int resamples, uint latency);

    [LibraryImport(Library)]
    private static partial nint snd_pcm_writei(nint pcm, ReadOnlySpan<byte> buffer, nuint frames);

    [LibraryImport(Library)]
    private static partial int snd_pcm_recover(nint pcm, int error, int isSilent);

    [LibraryImport(Library)]
    private static partial int snd_pcm_drain(nint pcm);

    [LibraryImport(Library)]
    private static partial int snd_pcm_drop(nint pcm);

    [LibraryImport(Library)]
    private static partial int snd_pcm_close(nint pcm);

    [LibraryImport(Library)]
    private static partial nint snd_strerror(int error);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int snd_device_name_hint(int card, string what, out nint hints);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint snd_device_name_get_hint(nint hint, string what);

    [LibraryImport(Library)]
    private static partial int snd_device_name_free_hint(nint hints);

    [LibraryImport(Library)]
    private static unsafe partial int snd_lib_error_set_handler(delegate* unmanaged<nint, int, nint, int, nint, void> handler);

    [LibraryImport("libc")]
    private static partial void free(nint pointer);
}
