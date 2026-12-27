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

/// <summary>
/// Plays sounds with the player of the system's sound server: pw-play of PipeWire, or paplay of
/// PulseAudio. They can overlap, and nothing waits for them.
/// </summary>
public sealed class SoundPlayer : IDisposable
{
    /// <summary>So many at once are enough. The newest can go.</summary>
    private const int Most = 6;

    /// <summary>The user's own file can be a whole song. This much of it is enough.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(15);

    private static readonly string[] _players = ["pw-play", "paplay"];
    private readonly HashSet<Process> _playing = [];
    private readonly Lock _lock = new();
    private string? _player;
    private bool _hasLooked;
    private volatile bool _hasFailed;

    private (string Name, string Id)[]? _devices;

    /// <summary>What plays the sounds, by name. Empty for what the system plays everything on.</summary>
    public string Device { get; set; } = "";

    /// <summary>What there is to play sounds on, by name. Null when the system can't say.</summary>
    public IReadOnlyList<string>? Devices()
    {
        _devices = ReadDevices();
        return _devices?.Select(d => d.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>What pactl says there is: what each is called, and what the players know it as.</summary>
    public static (string Name, string Id)[] ReadDevices(string json)
    {
        using var all = JsonDocument.Parse(json);
        return [.. all.RootElement.EnumerateArray().Select(d => (Name: d.GetProperty("description").GetString() ?? "", Id: d.GetProperty("name").GetString() ?? "")).Where(d => d.Name.Length > 0 && d.Id.Length > 0)];
    }

    /// <summary>The file of AppleCat's own sound for something.</summary>
    public static string FileOf(SoundEvent sound) => Path.Combine(AppContext.BaseDirectory, "Sounds", Sounds.Of(sound).File + ".wav");

    /// <summary>What to tell someone who hears nothing, or null.</summary>
    public string? Problem => Player() is null ? "Sounds need pw-play, which comes with PipeWire, or paplay, which comes with PulseAudio" : null;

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
        if (Player() is not { } player || !File.Exists(file))
        {
            return;
        }

        // Ears hear steps of loudness, not of strength.
        var strength = Math.Pow(Math.Clamp(volume, 0, 100) / 100.0, 2);
        var isOld = Path.GetFileName(player) == "paplay";
        List<string> arguments = [isOld ? $"--volume={(int)(strength * 65536)}" : FormattableString.Invariant($"--volume={strength:0.###}")];
        if (Device.Length > 0 && Array.Find(_devices ??= ReadDevices() ?? [], d => d.Name.Equals(Device, StringComparison.OrdinalIgnoreCase)) is { Id.Length: > 0 } device)
        {
            arguments.Add((isOld ? "--device=" : "--target=") + device.Id);
        }

        arguments.Add(file);
        lock (_lock)
        {
            if (_playing.Count >= Most)
            {
                return;
            }

            _ = PlayAsync(player, arguments, file);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var process in _playing)
            {
                Stop(process);
            }
        }
    }

    private async Task PlayAsync(string player, List<string> arguments, string file)
    {
        Process? process = null;
        try
        {
            process = Process.Start(new ProcessStartInfo(player, arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            _playing.Add(process);
            var errors = process.StandardError.ReadToEndAsync();
            using var limit = new CancellationTokenSource(Longest);
            try
            {
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                if (process.ExitCode != 0 && !_hasFailed)
                {
                    // Without a sound server it would be the same for every sound.
                    _hasFailed = true;
                    ErrorLog.Write($"{file} couldn't be played: {(await errors.ConfigureAwait(false)).Trim()}");
                }
            }
            catch (OperationCanceledException)
            {
                Stop(process);
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            ErrorLog.Write(e);
        }
        finally
        {
            if (process is not null)
            {
                lock (_lock)
                {
                    _playing.Remove(process);
                    process.Dispose();
                }
            }
        }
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

    private string? Player()
    {
        if (!_hasLooked)
        {
            _hasLooked = true;
            _player = _players.Select(Programs.Find).FirstOrDefault(p => p is not null);
        }

        return _player;
    }
}
