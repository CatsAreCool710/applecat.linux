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

using System.Buffers;
using System.Text;

namespace AppleCat.Terminal;

/// <summary>What a key does to what a screen reader says next.</summary>
internal enum KeyKind
{
    /// <summary>A letter or another sign.</summary>
    Typing,

    /// <summary>Enter, Tab or the space bar.</summary>
    Enter,

    /// <summary>An arrow, Backspace, or a key with Ctrl or Alt.</summary>
    Other,
}

/// <summary>
/// Cuts what the terminal sends into keys, pasted text and answers. A key can be several bytes, which
/// don't always come together.
/// </summary>
internal sealed class Input
{
    private const byte Escape = 0x1B;
    private const byte Bell = 0x07;
    private static readonly byte[] _pasteStart = "\e[200~"u8.ToArray();
    private static readonly byte[] _pasteEnd = "\e[201~"u8.ToArray();
    private static readonly SearchValues<byte> _inNumbers = SearchValues.Create("0123456789;"u8);
    private static readonly TimeSpan _together = TimeSpan.FromMilliseconds(50);
    private readonly List<byte> _waiting = [];
    private readonly string _term = Environment.GetEnvironmentVariable("TERM") ?? "";
    private (Charset Of, Decoder? Reader) _reading = (Charset.Utf8, null);
    private bool _marksPastes;
    private long? _pastedAt;
    private long _addedAt;
    private EscapeUse _escape;

    private enum EscapeUse
    {
        Prefix,
        Question,
        Editing,
    }

    private EscapeUse EscapeFor() => Asking?.Invoke() == true ? EscapeUse.Question
        : UsesEscape?.Invoke() == false ? EscapeUse.Prefix : EscapeUse.Editing;

    public long? WaitsUntil { get; private set; }

    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    internal Func<bool>? Asking { get; set; }

    internal Func<bool>? UsesEscape { get; set; }

    /// <summary>One key.</summary>
    public event Action<byte[], KeyKind>? Key;

    public event Action<string>? Pasted;

    /// <summary>The terminal came to the front, or went to the back.</summary>
    public event Action<bool>? Focused;

    /// <summary>The terminal answered a question, such as which background it has.</summary>
    public event Action<string>? Answered;

    /// <summary>Only the beginning of a key has come. More of it can follow at once.</summary>
    public bool IsWaiting => _waiting.Count > 0;

    public void Add(ReadOnlySpan<byte> bytes)
    {
        // A key and the end of the wait can come to the loop together.
        if (UsesEscape is not null)
        {
            Finish();
        }

        WaitsUntil = null;
        if (bytes is [Escape, (byte)'[' or (byte)'O', _, ..] && !bytes.SequenceEqual(_pasteEnd) && LengthOf(bytes) == bytes.Length)
        {
            EndPaste();
        }

        _addedAt = Clock.GetTimestamp();
        _waiting.AddRange(ToUtf8(bytes));
        if (_waiting.Count == 0)
        {
            return;
        }

        if (_marksPastes || !TakeUnmarked())
        {
            Work();
        }
    }

    /// <summary>A terminal that doesn't use UTF-8 sends other bytes. A letter can be more than one of them, which may not come together.</summary>
    private ReadOnlySpan<byte> ToUtf8(ReadOnlySpan<byte> bytes)
    {
        if (_reading.Of != Charset.Now)
        {
            _reading = (Charset.Now, Charset.Now.Reader());
        }

        if (_reading.Reader is not { } reader)
        {
            return bytes;
        }

        var letters = new char[reader.GetCharCount(bytes, flush: false)];
        var count = reader.GetChars(bytes, letters, flush: false);

        // Old terminals can send the two signs that begin a key as one.
        return Encoding.UTF8.GetBytes(new string(letters, 0, count).Replace("\u009B", "\e[", StringComparison.Ordinal).Replace("\u008F", "\eO", StringComparison.Ordinal));
    }

    /// <summary>
    /// Some terminals don't say what was pasted. But nobody types several lines at once, so these
    /// don't count as keys either, or each would be sent by itself.
    /// </summary>
    private bool TakeUnmarked()
    {
        var bytes = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_waiting);
        foreach (var one in bytes)
        {
            if (one is < 0x20 and not ((byte)'\r' or (byte)'\n' or (byte)'\t') or 0x7F)
            {
                return false;
            }
        }

        // A long text comes in parts, of which the last can be one line.
        var isMore = _pastedAt is { } last && Clock.GetElapsedTime(last) < _together;
        if (!isMore && bytes.TrimEnd("\r\n"u8).IndexOfAny((byte)'\r', (byte)'\n') < 0)
        {
            return false;
        }

        // The last letter may not be all there.
        var end = bytes.Length;
        for (var at = end - 1; at >= Math.Max(0, end - 4); at--)
        {
            if (bytes[at] is < 0x80 or >= 0xC0)
            {
                end = LengthOf(bytes[at..]) == 0 ? at : end;
                break;
            }
        }

        var text = Encoding.UTF8.GetString(bytes[..end]);
        _waiting.RemoveRange(0, end);
        _pastedAt = Clock.GetTimestamp();
        if (text.Length > 0)
        {
            Pasted?.Invoke(text.ReplaceLineEndings("\n"));
        }

        return true;
    }

    /// <summary>
    /// Something was pasted and its end never came, so everything that is typed since counts as part of it.
    /// Hands over what there is. False when nothing like that is going on.
    /// </summary>
    public bool EndPaste()
    {
        // Signs in a text that is just coming in can look like a key for this.
        if (!System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_waiting).StartsWith(_pasteStart) || Clock.GetElapsedTime(_addedAt) < Stalled)
        {
            return false;
        }

        var text = Encoding.UTF8.GetString(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_waiting)[_pasteStart.Length..]);
        _waiting.Clear();
        Pasted?.Invoke(text.ReplaceLineEndings("\n"));
        return true;
    }

    /// <summary>After this long without more of it, a paste can be ended by hand.</summary>
    internal TimeSpan Stalled { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Only an Escape that has a meaning of its own can be used without the rest.</summary>
    public void Finish()
    {
        if (WaitsUntil is { } due && (UsesEscape is null || Clock.GetTimestamp() >= due))
        {
            WaitsUntil = null;
            _waiting.Clear();
            if (_escape != EscapeUse.Prefix && _escape == EscapeFor())
            {
                Key?.Invoke([Escape], KeyKind.Other);
            }
        }
    }

    private void Work()
    {
        while (_waiting.Count > 0)
        {
            var bytes = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_waiting);
            if (bytes.StartsWith(_pasteStart))
            {
                _marksPastes = true;
                var end = bytes.IndexOf(_pasteEnd);
                if (end < 0)
                {
                    // The rest is still on its way, even when only the mark has come.
                    return;
                }

                var text = Encoding.UTF8.GetString(bytes[_pasteStart.Length..end]);
                _waiting.RemoveRange(0, end + _pasteEnd.Length);
                Pasted?.Invoke(text.ReplaceLineEndings("\n"));
                continue;
            }

            var length = LengthOf(bytes);
            if (length == 0)
            {
                // Wait less when Escape does something on its own. With no editor, Finish
                // marks the end of input at the caller's request.
                _escape = bytes is [Escape] ? EscapeFor() : EscapeUse.Prefix;
                var delay = _escape switch { EscapeUse.Question => 200, EscapeUse.Editing => 50, _ => 1000 };
                WaitsUntil = _addedAt + (Clock.TimestampFrequency * delay / 1000);
                return;
            }

            if (bytes[..length].StartsWith("\e[?2004;"u8) && bytes[length - 1] == 'y')
            {
                // The answer to whether it says what is pasted. 0 and 4 mean that it doesn't.
                _marksPastes |= bytes["\e[?2004;"u8.Length] is (byte)'1' or (byte)'2' or (byte)'3';
                _waiting.RemoveRange(0, length);
                continue;
            }

            var key = KeyForms.Usual(bytes[..length].ToArray(), _term);
            _waiting.RemoveRange(0, length);
            switch (key)
            {
                case [Escape, (byte)'[', (byte)'I']:
                    Focused?.Invoke(true);
                    break;
                case [Escape, (byte)'[', (byte)'O']:
                    Focused?.Invoke(false);
                    break;
                case [Escape, (byte)'[', (byte)'1' or (byte)'2', (byte)'t']:
                    Answered?.Invoke(Encoding.UTF8.GetString(key)[2..]);
                    break;
                case [Escape, (byte)']' or (byte)'P', _, ..]:
                    Answered?.Invoke(Encoding.UTF8.GetString(key).TrimEnd('\a', '\\', '\e')[2..]);
                    break;
                default:
                    Key?.Invoke(key, KindOf(key));
                    break;
            }
        }
    }

    /// <summary>How many bytes the first key has, or 0 when it isn't all there.</summary>
    internal static int LengthOf(ReadOnlySpan<byte> bytes)
    {
        if (bytes[0] != Escape)
        {
            var length = bytes[0] switch { < 0xC0 => 1, < 0xE0 => 2, < 0xF0 => 3, _ => 4 };
            return bytes.Length >= length ? length : 0;
        }

        if (bytes.Length == 1)
        {
            return 0;
        }

        switch (bytes[1])
        {
            case (byte)'[':
                if (bytes.SequenceEqual("\e[M"u8))
                {
                    return 0;
                }

                if (IsMouseInScreen(bytes))
                {
                    var end = bytes[3..].IndexOfAnyExcept(_inNumbers);
                    return end < 0 ? 0 : end + 4;
                }

                for (var i = 2; i < bytes.Length; i++)
                {
                    // The function keys of the Linux console have a second bracket.
                    if (i == 2 && bytes[i] == '[')
                    {
                        return bytes.Length > 3 ? 4 : 0;
                    }

                    // Some end keys with Shift in a dollar sign. Elsewhere it comes right before the end.
                    if (bytes[i] is >= 0x40 and <= 0x7E || (bytes[i] == '$' && i > 2 && char.IsAsciiDigit((char)bytes[2]) && (i + 1 == bytes.Length || bytes[i + 1] is < 0x40 or > 0x7E)))
                    {
                        return i + 1;
                    }
                }

                return 0;
            case (byte)'O':
                // Old forms have numbers here, for what is held down.
                for (var i = 2; i < bytes.Length; i++)
                {
                    if (bytes[i] is not (>= (byte)'0' and <= (byte)'9' or (byte)';'))
                    {
                        return i + 1;
                    }
                }

                return 0;
            case (byte)']' or (byte)'P':
                for (var i = 2; i < bytes.Length; i++)
                {
                    if (bytes[i] == Bell)
                    {
                        return i + 1;
                    }

                    if (bytes[i] == Escape && i + 1 < bytes.Length)
                    {
                        return i + 2;
                    }
                }

                return 0;
            case Escape:
                // Alt with an arrow is sent as two of them by some.
                var rest = bytes.Length > 2 ? LengthOf(bytes[1..]) : 0;
                return rest == 0 ? 0 : rest + 1;
            default:
                var letter = LengthOf(bytes[1..]);
                return letter == 0 ? 0 : letter + 1;
        }
    }

    /// <summary>GNU Screen gives what the mouse does as ESC [ M 0 ; 12 ; 5 M, with an M where the terminal wrote &lt;.</summary>
    internal static bool IsMouseInScreen(ReadOnlySpan<byte> bytes) => bytes.Length > 3 && bytes.StartsWith("\e[M"u8) && char.IsAsciiDigit((char)bytes[3]);

    private static KeyKind KindOf(byte[] key) => key[0] switch
    {
        (byte)'\r' or (byte)'\n' or (byte)'\t' or (byte)' ' => KeyKind.Enter,
        < 0x20 or 0x7F => KeyKind.Other,
        _ => KeyKind.Typing,
    };
}
