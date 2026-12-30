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

using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using AppleCat.Core;

namespace AppleCat.Linux;

/// <summary>What plays the sounds.</summary>
public enum SoundSystem
{
    /// <summary>The first of them that works.</summary>
    Auto,
    PipeWire,
    PulseAudio,
    Alsa,
}

/// <summary>
/// Plays sounds with libsox, through the sound server that runs, or ALSA where there is none. They can
/// overlap, and nothing waits for them.
/// </summary>
public sealed class SoundPlayer : IDisposable
{
    /// <summary>So many at once are enough. The newest can go.</summary>
    private const int Most = 6;

    /// <summary>The user's own file can be a whole song. This much of it is enough.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(15);

    /// <summary>How long the last sounds may go on when AppleCat closes.</summary>
    private static readonly TimeSpan Ending = TimeSpan.FromSeconds(2);

    private static readonly SoundSystem[] _all = [SoundSystem.PulseAudio, SoundSystem.PipeWire, SoundSystem.Alsa];
    private readonly HashSet<CancellationTokenSource> _playing = [];
    private readonly Lock _lock = new();
    private volatile Known? _devices;

    /// <summary>The one that played the last sound. The next one is tried there first.</summary>
    private volatile SoundSystem _works;

    /// <summary>What went wrong with the last sound, if it did.</summary>
    private volatile string? _failure;
    private bool _isEnded;

    /// <summary>What plays the sounds, by name. Empty for what the system plays everything on.</summary>
    public string Device { get; set; } = "";

    /// <summary>What to play them with.</summary>
    public SoundSystem Through
    {
        get;
        set
        {
            if (field != value)
            {
                (field, _works, _failure, _devices) = (value, SoundSystem.Auto, null, null);
            }
        }
    }

    /// <summary>What there is to play sounds on, by name. Null when the system can't say.</summary>
    public IReadOnlyList<string>? Devices()
    {
        var names = Ways().Select(DevicesOf).FirstOrDefault(d => d.Length > 0)?.Select(d => d.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _devices = null;
        return names;
    }

    /// <summary>What pactl says there is: what each is called, and what the players know it as.</summary>
    public static (string Name, string Id)[] ReadDevices(string json)
    {
        using var all = JsonDocument.Parse(json);
        return [.. all.RootElement.EnumerateArray().Select(d => (Name: d.GetProperty("description").GetString() ?? "", Id: d.GetProperty("name").GetString() ?? "")).Where(d => d.Name.Length > 0 && d.Id.Length > 0)];
    }

    /// <summary>The file of AppleCat's own sound for something.</summary>
    public static string FileOf(SoundEvent sound) => Path.Combine(AppContext.BaseDirectory, "Sounds", Sounds.Of(sound).File + ".wav");

    /// <summary>What to tell someone about a file that they choose, or null.</summary>
    public static string? WhyNot(string file) => !File.Exists(file) ? "There is no such file" : Sox.Problem == Sox.NotThere ? "Sounds need libsox, which comes with SoX" : Sox.WhyNot(file);

    /// <summary>Plays the user's file for something if there is one, and AppleCat's if not.</summary>
    public void Play(SoundEvent sound, IReadOnlyDictionary<SoundEvent, string> files, int volume)
    {
        ArgumentNullException.ThrowIfNull(files);
        var file = files.GetValueOrDefault(sound) is { } own && File.Exists(own) ? own : FileOf(sound);
        Play(file, volume);
    }

    /// <summary>Plays a file.</summary>
    public void Play(string file, int volume)
    {
        if (!File.Exists(file))
        {
            return;
        }

        // Ears hear steps of loudness, not of strength.
        var strength = Math.Pow(Math.Clamp(volume, 0, 100) / 100.0, 2);
        var stop = new CancellationTokenSource(Longest);
        lock (_lock)
        {
            if (_isEnded || _playing.Count >= Most)
            {
                stop.Dispose();
                return;
            }

            _playing.Add(stop);
        }

        // It takes a thread as long as it plays.
        _ = Task.Run(() =>
        {
            try
            {
                Play(file, strength, stop.Token);
            }
            finally
            {
                lock (_lock)
                {
                    _playing.Remove(stop);
                    stop.Dispose();
                }
            }
        });
    }

    private bool IsPlaying
    {
        get
        {
            lock (_lock)
            {
                return _playing.Count > 0;
            }
        }
    }

    /// <summary>Waits until what was asked for last, such as the sound of disconnecting, is heard to its end, but not for long.</summary>
    public async Task FinishAsync()
    {
        for (var since = Stopwatch.GetTimestamp(); IsPlaying && Stopwatch.GetElapsedTime(since) < Ending;)
        {
            await Task.Delay(20).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isEnded = true;
            foreach (var stop in _playing)
            {
                stop.Cancel();
            }
        }
    }

    /// <summary>What to try, one after the other.</summary>
    private IEnumerable<SoundSystem> Ways() => Through != SoundSystem.Auto ? [Through] : _works == SoundSystem.Auto ? _all : _all.OrderBy(s => s != _works);

    /// <summary>Plays it through the first that can.</summary>
    private void Play(string file, double strength, CancellationToken stop)
    {
        Alsa.BeQuiet();
        var problems = new List<string>();
        foreach (var system in Ways())
        {
            var device = Device.Length == 0 ? "" : Array.Find(DevicesOf(system), d => d.Name.Equals(Device, StringComparison.OrdinalIgnoreCase)).Id ?? "";
            string? problem = null;
            foreach (var (driver, at) in DriversOf(system, device))
            {
                problem = Sox.Play(file, strength, driver, at, stop);
                if (problem is null || stop.IsCancellationRequested)
                {
                    (_works, _failure) = (system, null);
                    return;
                }
            }

            problems.Add($"{system}: {problem}");
        }

        // Without any of them it would be the same for every sound.
        var all = Sox.Problem ?? Sox.WithHint(string.Join(". ", problems));
        if (_failure is null)
        {
            ErrorLog.Write($"{file} couldn't be played. {all}");
        }

        _failure = all;
    }

    /// <summary>What of libsox to use. PipeWire answers for PulseAudio, and where it doesn't, ALSA can reach it.</summary>
    private static (string Driver, string Device)[] DriversOf(SoundSystem system, string device) => system switch
    {
        SoundSystem.Alsa => [("alsa", device)],
        SoundSystem.PipeWire => [("pulseaudio", device), ("alsa", "pipewire")],
        _ => [("pulseaudio", device)],
    };

    private (string Name, string Id)[] DevicesOf(SoundSystem system)
    {
        // The two servers say the same, as PipeWire answers for PulseAudio too.
        var asked = system == SoundSystem.PipeWire ? SoundSystem.PulseAudio : system;
        if (_devices is { } known && known.System == asked)
        {
            return known.All;
        }

        var found = asked == SoundSystem.Alsa ? Alsa.ReadDevices() : ReadDevices() ?? [];
        _devices = new(asked, found);
        return found;
    }

    private static void Stop(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (InvalidOperationException)
        {
            // It has just ended.
        }
    }

    private static (string Name, string Id)[]? ReadDevices()
    {
        if (Programs.Find("pactl") is not { } pactl)
        {
            return null;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(pactl, ["--format=json", "list", "sinks"]) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            var said = process.StandardOutput.ReadToEndAsync();
            if (process.WaitForExit(TimeSpan.FromSeconds(2)) && process.ExitCode == 0)
            {
                return ReadDevices(said.GetAwaiter().GetResult());
            }

            Stop(process);
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or JsonException or KeyNotFoundException)
        {
            ErrorLog.Write(e);
        }

        return null;
    }

    private sealed record Known(SoundSystem System, (string Name, string Id)[] All);
}
