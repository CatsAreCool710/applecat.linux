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

    /// <summary>What a Mac has, and nothing else.</summary>
    CoreAudio,
}

/// <summary>
/// Plays sounds with libsox, through the sound server that runs, or ALSA where there is none. They can
/// overlap, and nothing waits for them.
/// </summary>
public sealed class SoundPlayer : IDisposable
{
    /// <summary>The highest number that sound_flood_together takes. The core holds back what the user doesn't want.</summary>
    private const int Most = 20;

    /// <summary>The user's own file can be a whole song. This much of it is enough.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(15);

    /// <summary>How long the last sounds may go on when AppleCat closes.</summary>
    private static readonly TimeSpan Ending = TimeSpan.FromSeconds(2);

    private static readonly SoundSystem[] _all = OperatingSystem.IsMacOS() ? [SoundSystem.CoreAudio] : [SoundSystem.PulseAudio, SoundSystem.PipeWire, SoundSystem.Alsa];

    /// <summary>The oldest first.</summary>
    private readonly List<CancellationTokenSource> _playing = [];

    /// <summary>The files that the log has a problem with already.</summary>
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();
    private volatile Known? _devices;
    private readonly Lock _asking = new();
    private readonly Dictionary<SoundSystem, long> _askedAt = [];
    private readonly Dictionary<SoundSystem, Known> _known = [];
    private string? _missing;
    private bool _told;
    internal TimeProvider Clock { get; init; } = TimeProvider.System;
    internal Func<SoundSystem, (string Name, string Id)[]>? List { get; init; }
    internal Func<string, string, CancellationToken, string?>? PlayOn { get; init; }

    /// <summary>The one that played the last sound. The next one is tried there first.</summary>
    private volatile SoundSystem _works;

    /// <summary>What went wrong with the last sound, if it did.</summary>
    private volatile string? _failure;
    private bool _isEnded;

    /// <summary>Is told which sounds couldn't be played, and why.</summary>
    public Hearing? Hearing { get; set; }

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

    /// <summary>Only what was known the last time. Asking the desktop may take a while.</summary>
    public IReadOnlyList<string> KnownDevices => _devices is { } list ? Names(list.All) : [];

    public Task<IReadOnlyList<string>?> DevicesAsync() => Task.Run<IReadOnlyList<string>?>(() =>
    {
        var wanted = Device;
        var all = Ways().Select(s => DevicesOf(s, refresh: true)).FirstOrDefault(d => d.Length > 0);
        Missing(wanted, all is null || !Array.Exists(all, d => d.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)));
        return all is null ? null : Names(all);
    });

    private static string[] Names((string Name, string Id)[] devices) =>
        [.. devices.Select(d => d.Name).Distinct(StringComparer.OrdinalIgnoreCase)];

    private void Missing(string wanted, bool missing)
    {
        lock (_lock)
        {
            var name = missing && wanted.Length > 0 ? wanted : null;
            if (wanted == Device && name != _missing)
            {
                (_missing, _told) = (name, false);
            }
        }
    }

    public string? TakeMissingDevice()
    {
        lock (_lock)
        {
            if (_missing is null || _missing != Device || _told)
            {
                return null;
            }

            _told = true;
            return $"{_missing} is not connected";
        }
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

    /// <summary>Plays the user's file for something if there is one that can be played, and AppleCat's if not.</summary>
    public void Play(SoundEvent sound, IReadOnlyDictionary<SoundEvent, string> files, int volume)
    {
        ArgumentNullException.ThrowIfNull(files);
        Start(files.GetValueOrDefault(sound), FileOf(sound), volume, sound is SoundEvent.Mention or SoundEvent.HighlightWord or SoundEvent.Private);
    }

    /// <summary>Plays a file.</summary>
    public void Play(string file, int volume) => Start(null, file, volume, isPersonal: false);

    /// <param name="isPersonal">Someone wants the user, so it ends the oldest sound when there is no room for it.</param>
    private void Start(string? own, string usual, int volume, bool isPersonal)
    {
        var name = Path.GetFileNameWithoutExtension(usual);
        string[] files = [.. new[] { own, usual }.OfType<string>().Where(File.Exists)];
        if (files.Length == 0)
        {
            Hearing?.NotPlayed(name, "its file is missing");
            return;
        }

        // Ears hear steps of loudness, not of strength.
        var strength = Math.Pow(Math.Clamp(volume, 0, 100) / 100.0, 2);
        var stop = new CancellationTokenSource(Longest);
        lock (_lock)
        {
            if (_isEnded || (_playing.Count >= Most && !isPersonal))
            {
                if (!_isEnded)
                {
                    Hearing?.NotPlayed(name, $"{Most} sounds play already");
                }

                stop.Dispose();
                return;
            }

            if (_playing.Count >= Most)
            {
                _playing[0].Cancel();
                _playing.RemoveAt(0);
            }

            _playing.Add(stop);
        }

        // It takes a thread as long as it plays. The shared ones are as many as the processor has cores,
        // and everything else would wait for them.
        _ = Task.Factory.StartNew(() =>
        {
            try
            {
                if (!Array.Exists(files, f => Play(f, strength, stop.Token)))
                {
                    Hearing?.NotPlayed(name, $"it couldn't be played. {_failure}".TrimEnd('.', ' '));
                }
            }
            finally
            {
                lock (_lock)
                {
                    _playing.Remove(stop);
                    stop.Dispose();
                }
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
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

    /// <summary>Plays it through the first that can, and says whether one did.</summary>
    private bool Play(string file, double strength, CancellationToken stop)
    {
        if (PlayOn is null)
        {
            Alsa.BeQuiet();
        }
        var problems = new List<string>();
        foreach (var system in Ways())
        {
            var wanted = Device;
            var device = wanted.Length == 0 ? "" : Array.Find(DevicesOf(system), d => d.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase)).Id ?? "";
            Missing(wanted, device.Length == 0);
            string? problem = null;
            foreach (var (driver, at) in DriversOf(system, device))
            {
                problem = PlayOn is { } play ? play(file, at, stop) : Sox.Play(file, strength, driver, at, stop);
                if (problem is null || stop.IsCancellationRequested)
                {
                    (_works, _failure) = (system, null);
                    return true;
                }
            }

            problems.Add($"{system}: {problem}");
        }

        // Without any of them it would be the same for every sound.
        var all = Sox.Problem ?? Sox.WithHint(string.Join(". ", problems));
        bool isNew;
        lock (_lock)
        {
            isNew = _failure is null && _reported.Add(file);
        }

        if (isNew)
        {
            ErrorLog.Write($"{file} couldn't be played. {all}");
        }

        _failure = all;
        return false;
    }

    /// <summary>What of libsox to use. PipeWire answers for PulseAudio, and where it doesn't, ALSA can reach it.</summary>
    private static (string Driver, string Device)[] DriversOf(SoundSystem system, string device) => system switch
    {
        SoundSystem.CoreAudio => [("coreaudio", device)],
        SoundSystem.Alsa => [("alsa", device)],
        SoundSystem.PipeWire => [("pulseaudio", device), ("alsa", "pipewire")],
        _ => [("pulseaudio", device)],
    };

    private (string Name, string Id)[] DevicesOf(SoundSystem system, bool refresh = false)
    {
        // PipeWire answers for PulseAudio too. Only the threads doing the asking wait here.
        var asked = system == SoundSystem.PipeWire ? SoundSystem.PulseAudio : system;
        lock (_asking)
        {
            var last = _known.GetValueOrDefault(asked);
            var known = last?.All ?? [];
            if (!refresh && (Array.Exists(known, d => d.Name.Equals(Device, StringComparison.OrdinalIgnoreCase))
                || (_askedAt.TryGetValue(asked, out var at) && Clock.GetElapsedTime(at) < TimeSpan.FromSeconds(5))))
            {
                _devices = last;
                return known;
            }

            _askedAt[asked] = Clock.GetTimestamp();
            var found = List?.Invoke(asked) ?? (asked == SoundSystem.Alsa ? Alsa.ReadDevices()
                : asked == SoundSystem.CoreAudio ? AskMacAsync().GetAwaiter().GetResult() ?? []
                : Programs.Find("pactl") is { } pactl ? AskAsync(pactl).GetAwaiter().GetResult() ?? [] : []);
            if (found.Length == 0)
            {
                _known.Remove(asked);
                _devices = null;
            }
            else
            {
                _devices = _known[asked] = new(found);
            }

            return found;
        }
    }

    private static async Task<(string Name, string Id)[]?> AskMacAsync()
    {
        try
        {
            return await SystemPrograms.AskAsync("/usr/sbin/system_profiler", 10, "SPAudioDataType", "-json").ConfigureAwait(false) is { } text ? ReadMacDevices(text) : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            ErrorLog.Write(e);
            return null;
        }
    }

    /// <summary>What a Mac says there is. Those for recording alone have no outputs.</summary>
    internal static (string Name, string Id)[] ReadMacDevices(string json)
    {
        using var all = JsonDocument.Parse(json);
        return [.. all.RootElement.GetProperty("SPAudioDataType").EnumerateArray()
            .SelectMany(g => g.TryGetProperty("_items", out var items) ? items.EnumerateArray().ToArray() : [])
            .Where(d => d.TryGetProperty("coreaudio_device_output", out _))
            .Select(d => d.GetProperty("_name").GetString() ?? "").Where(n => n.Length > 0).Select(n => (n, n))];
    }

    internal static async Task<(string Name, string Id)[]?> AskAsync(string pactl)
    {
        try
        {
            return await SystemPrograms.AskAsync(pactl, 2, "--format=json", "list", "sinks").ConfigureAwait(false) is { } text ? ReadDevices(text) : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            ErrorLog.Write(e);
            return null;
        }
    }

    private sealed record Known((string Name, string Id)[] All);
}
