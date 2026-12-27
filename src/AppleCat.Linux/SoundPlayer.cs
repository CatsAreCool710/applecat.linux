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

    /// <summary>The file of AppleCat's own sound for something.</summary>
    public static string FileOf(SoundEvent sound) => Path.Combine(AppContext.BaseDirectory, "Sounds", Sounds.Of(sound).File + ".wav");

    /// <summary>What to tell someone who hears nothing, or null.</summary>
    public string? Problem => Player() is null ? "Sounds need pw-play, which comes with PipeWire, or paplay, which comes with PulseAudio" : null;

    /// <summary>Plays the user's file for something if there is one, and AppleCat's if not.</summary>
    public void Play(SoundEvent sound, IReadOnlyDictionary<SoundEvent, string> files, int volume)
    {
        ArgumentNullException.ThrowIfNull(files);
        var file = files.GetValueOrDefault(sound) is { } own && File.Exists(own) ? own : FileOf(sound);
        if (Player() is not { } player || !File.Exists(file))
        {
            return;
        }

        // Ears hear steps of loudness, not of strength.
        var strength = Math.Pow(Math.Clamp(volume, 0, 100) / 100.0, 2);
        var loudness = Path.GetFileName(player) == "paplay" ? $"--volume={(int)(strength * 65536)}" : FormattableString.Invariant($"--volume={strength:0.###}");
        lock (_lock)
        {
            if (_playing.Count >= Most)
            {
                return;
            }

            _ = PlayAsync(player, loudness, file);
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

    private async Task PlayAsync(string player, string loudness, string file)
    {
        Process? process = null;
        try
        {
            process = Process.Start(new ProcessStartInfo(player, [loudness, file]) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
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
