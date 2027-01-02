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
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AppleCat.Core;

namespace AppleCat.Linux;

/// <summary>The fallback voice on a Mac, which speaks with the say command. Each text is a program of its own, one after the other.</summary>
internal sealed partial class MacVoice : SystemVoice.IVoice
{
    private const string Say = "/usr/bin/say";
    private const int Middle = 50;

    private readonly Lock _gate = new();
    private readonly Queue<string> _waiting = [];
    private List<string> _arguments = [];
    private string _before = "";
    private Process? _speaking;
    private bool _isBusy;

    public nint Open(string name, int speed, int volume, int pitch)
    {
        if (!File.Exists(Say))
        {
            return 0;
        }

        lock (_gate)
        {
            (_arguments, _before) = ([.. name.Length > 0 ? new[] { "-v", name } : [], .. speed != Middle ? new[] { "-r", WordsPerMinute(speed).ToString(CultureInfo.InvariantCulture) } : []], Commands(volume, pitch));
        }

        return 1;
    }

    bool SystemVoice.IVoice.Say(nint connection, string text)
    {
        lock (_gate)
        {
            _waiting.Enqueue(_before + Plain(text));
            if (!_isBusy)
            {
                _isBusy = true;
                _ = Task.Run(SpeakAsync);
            }
        }

        return true;
    }

    public void Cancel(nint connection)
    {
        lock (_gate)
        {
            _waiting.Clear();
            try
            {
                _speaking?.Kill();
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                // It has just ended by itself.
            }
        }
    }

    /// <summary>What is still waiting is spoken to its end, as another voice takes its turn after it.</summary>
    public void Close(nint connection)
    {
    }

    public IReadOnlyList<string> Names(nint connection) =>
        NamesIn(SystemPrograms.AskAsync(Say, 3, "-v", "?").GetAwaiter().GetResult() ?? "");

    /// <summary>The names in a list with lines such as "Samantha   en_US   # Hello!". Some are there twice.</summary>
    internal static IReadOnlyList<string> NamesIn(string list) =>
        [.. list.Split('\n').Select(l => Voice().Match(l)).Where(m => m.Success && !m.Groups[1].Value.StartsWith("(null)", StringComparison.Ordinal)).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal)];

    [GeneratedRegex(@"^(\S.*?)\s+[a-z]{2,3}[_-]\S+\s+#")]
    private static partial Regex Voice();

    /// <summary>From 0 to 100, with the usual speed in the middle.</summary>
    internal static int WordsPerMinute(int speed)
    {
        const int Slowest = 90, Usual = 175, Fastest = 500;
        return speed <= Middle ? Slowest + ((Usual - Slowest) * speed / Middle) : Usual + ((Fastest - Usual) * (speed - Middle) / Middle);
    }

    /// <summary>How loud and high it is can only be said within the text.</summary>
    private static string Commands(int volume, int pitch) =>
        (volume < 100 ? string.Create(CultureInfo.InvariantCulture, $"[[volm {volume / 100.0:0.##}]] ") : "")
        + (pitch != Middle ? string.Create(CultureInfo.InvariantCulture, $"[[pbas {(pitch - Middle) / 5.0:+0.#;-0.#}]] ") : "");

    /// <summary>What others write must not be taken for such a command, as one can make it silent for hours.</summary>
    internal static string Plain(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var letter in text)
        {
            plain.Append(letter == '[' && plain.Length > 0 && plain[^1] == '[' ? " [" : char.IsControl(letter) ? " " : letter.ToString());
        }

        return plain.ToString();
    }

    private async Task SpeakAsync()
    {
        while (true)
        {
            Process speaking;
            string text;
            lock (_gate)
            {
                if (!_waiting.TryDequeue(out var next))
                {
                    _isBusy = false;
                    return;
                }

                text = next;
                try
                {
                    speaking = _speaking = Process.Start(new ProcessStartInfo(Say, [.. _arguments, "-f", "-"])
                    {
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardInputEncoding = new UTF8Encoding(false),
                    })!;
                }
                catch (Win32Exception e)
                {
                    ErrorLog.Write(e);
                    _waiting.Clear();
                    _isBusy = false;
                    return;
                }
            }

            using (speaking)
            {
                try
                {
                    var rest = Task.WhenAll(speaking.StandardOutput.BaseStream.CopyToAsync(Stream.Null), speaking.StandardError.BaseStream.CopyToAsync(Stream.Null));
                    await speaking.StandardInput.WriteAsync(text).ConfigureAwait(false);
                    speaking.StandardInput.Close();
                    await speaking.WaitForExitAsync().ConfigureAwait(false);
                    await rest.ConfigureAwait(false);
                }
                catch (IOException)
                {
                    // It was stopped while it still got its text.
                }

                lock (_gate)
                {
                    _speaking = null;
                }
            }
        }
    }
}
