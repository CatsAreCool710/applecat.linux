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

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace AppleCat.Terminal;

/// <summary>
/// The line that is typed in, by GNU Readline: with the keys that people know from their shell, and
/// those they set for themselves in ~/.inputrc. It is always one row high.
/// </summary>
/// <remarks>Readline has only one line, so there is only one of these. All of it runs on one thread.</remarks>
internal static unsafe partial class Readline
{
    private const string Library = "libreadline.so.8";
    private static readonly string[] _maps = ["emacs", "vi-insert", "vi-command"];
    private static readonly Dictionary<string, Action> _keys = [];
    private static readonly Queue<byte> _bytes = new();
    private static nint _library;
    private static nint _prompt;

    /// <summary>Something went wrong in what a key does. It can't go through Readline.</summary>
    public static event Action<Exception>? Failed;

    /// <summary>Finds the library, or throws a <see cref="DllNotFoundException"/>.</summary>
    public static void Load()
    {
        if (_library == 0 && !NativeLibrary.TryLoad(Library, out _library))
        {
            throw new DllNotFoundException("it needs GNU Readline 8. The package is called readline, and libreadline8 or libreadline8t64 on Debian and Ubuntu.");
        }
    }

    public static void Start(string prompt)
    {
        Native.UseUtf8();
        Load();
        Set("rl_readline_name", Marshal.StringToCoTaskMemUTF8("AppleCat"));
        Set("rl_getc_function", (nint)(delegate* unmanaged[Cdecl]<nint, int>)&NextByte);
        Set("rl_input_available_hook", (nint)(delegate* unmanaged[Cdecl]<int>)&HasByte);

        // Signals, pasting and the size are ours to see to.
        *(int*)Global("rl_catch_signals") = 0;
        *(int*)Global("rl_catch_sigwinch") = 0;
        *(int*)Global("rl_change_environment") = 0;
        _ = rl_initialize();
        _ = rl_variable_bind("horizontal-scroll-mode", "on");
        _ = rl_variable_bind("enable-bracketed-paste", "off");
        _prompt = Marshal.StringToCoTaskMemUTF8(prompt);
        rl_callback_handler_install(_prompt, &Accepted);
    }

    public static void End() => rl_callback_handler_remove();

    /// <summary>Gives the terminal back to the shell for a while.</summary>
    public static void Leave() => rl_deprep_terminal();

    public static void ComeBack() => rl_prep_terminal(1);

    /// <summary>Makes a key do something of ours, in every way of editing.</summary>
    public static void Bind(string sequence, Action action)
    {
        _keys[sequence] = action;
        foreach (var name in _maps)
        {
            _ = rl_bind_keyseq_in_map(Escaped(sequence), &Pressed, rl_get_keymap_by_name(name));
        }
    }

    public static void Unbind(string sequence)
    {
        if (_keys.Remove(sequence))
        {
            foreach (var name in _maps)
            {
                _ = rl_bind_keyseq_in_map(Escaped(sequence), null, rl_get_keymap_by_name(name));
            }
        }
    }

    /// <summary>Whether a key does anything, whether in Readline or here.</summary>
    public static bool IsBound(string sequence) => rl_function_of_keyseq(Escaped(sequence), rl_get_keymap(), null) != 0;

    /// <summary>Lets Readline take a key.</summary>
    public static void Take(ReadOnlySpan<byte> key)
    {
        // For Readline, Ctrl+X only begins something, and it would wait for the next key.
        if (key.Length == 1 && _keys.TryGetValue(((char)key[0]).ToString(), out var own) && IsBeginning(key[0]))
        {
            Try(own);
            return;
        }

        foreach (var one in key)
        {
            _bytes.Enqueue(one);
        }

        while (_bytes.Count > 0)
        {
            rl_callback_read_char();
        }
    }

    public static string Text => Marshal.PtrToStringUTF8(*(nint*)Global("rl_line_buffer")) ?? "";

    /// <summary>Where the cursor is, counted in the letters of <see cref="Text"/>.</summary>
    public static int Caret => Encoding.UTF8.GetCharCount((byte*)*(nint*)Global("rl_line_buffer"), *(int*)Global("rl_point"));

    /// <summary>Puts another text in the line. Undo doesn't bring the old one back.</summary>
    public static void Put(string text, int? caret = null)
    {
        rl_replace_line(text.Replace("\0", "", StringComparison.Ordinal), 1);
        *(int*)Global("rl_point") = Encoding.UTF8.GetByteCount(text.AsSpan(0, Math.Clamp(caret ?? text.Length, 0, text.Length)));
    }

    /// <summary>Types a text where the cursor is.</summary>
    public static void Insert(string text) => _ = rl_insert_text(text);

    public static void Draw() => rl_redisplay();

    /// <summary>Takes the line off the screen. What is in it stays.</summary>
    public static void Clear()
    {
        _ = rl_clear_visible_line();
        _ = rl_reset_line_state();
    }

    /// <summary>Draws the line anew, with another prompt if one is given.</summary>
    public static void DrawAgain(string? prompt = null)
    {
        Clear();
        if (prompt is not null)
        {
            _ = rl_set_prompt(prompt);
        }

        rl_redisplay();
    }

    /// <summary>Asks the terminal for its size.</summary>
    public static (int Rows, int Columns) Size()
    {
        int rows;
        int columns;
        rl_reset_screen_size();
        rl_get_screen_size(&rows, &columns);
        return (Math.Max(2, rows), Math.Max(10, columns));
    }

    /// <summary>What the Up key and searching go through, oldest first.</summary>
    public static void SetHistory(IEnumerable<string> lines)
    {
        clear_history();
        foreach (var line in lines)
        {
            add_history(line);
        }

        // After the newest.
        using_history();
    }

    /// <summary>In the form in which Readline takes keys, with nothing in it that means something else.</summary>
    private static string Escaped(string sequence) => string.Concat(Encoding.UTF8.GetBytes(sequence).Select(b => "\\" + Convert.ToString(b, 8).PadLeft(3, '0')));

    private static nint Global(string name) => NativeLibrary.GetExport(_library, name);

    private static void Set(string name, nint value) => *(nint*)Global(name) = value;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int NextByte(nint stream) => _bytes.TryDequeue(out var next) ? next : -1;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int HasByte() => _bytes.Count > 0 ? 1 : 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Accepted(byte* line)
    {
        // Enter is a key of ours, so Readline never ends a line.
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Pressed(int count, int key)
    {
        if (_keys.TryGetValue(Marshal.PtrToStringUTF8(*(nint*)Global("rl_executing_keyseq")) ?? "", out var action))
        {
            Try(action);
        }

        return 0;
    }

    private static void Try(Action action)
    {
        try
        {
            action();
        }
#pragma warning disable CA1031 // Nothing can go through native code.
        catch (Exception e)
#pragma warning restore CA1031
        {
            Failed?.Invoke(e);
        }
    }

    /// <summary>Whether a key by itself has others after it.</summary>
    private static bool IsBeginning(byte key)
    {
        const int KeyMap = 1;
        var type = 0;
        _ = rl_function_of_keyseq(Escaped(((char)key).ToString()), rl_get_keymap(), &type);
        return type == KeyMap;
    }

    [LibraryImport(Library)]
    private static partial int rl_initialize();

    [LibraryImport(Library)]
    private static partial void rl_callback_handler_install(nint prompt, delegate* unmanaged[Cdecl]<byte*, void> accepted);

    [LibraryImport(Library)]
    private static partial void rl_callback_handler_remove();

    [LibraryImport(Library)]
    private static partial void rl_callback_read_char();

    [LibraryImport(Library)]
    private static partial void rl_prep_terminal(int meta);

    [LibraryImport(Library)]
    private static partial void rl_deprep_terminal();

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int rl_variable_bind(string name, string value);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int rl_bind_keyseq_in_map(string keys, delegate* unmanaged[Cdecl]<int, int, int> pressed, nint map);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint rl_get_keymap_by_name(string name);

    [LibraryImport(Library)]
    private static partial nint rl_get_keymap();

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint rl_function_of_keyseq(string keys, nint map, int* type);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void rl_replace_line(string text, int clearsUndo);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int rl_insert_text(string text);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int rl_set_prompt(string prompt);

    [LibraryImport(Library)]
    private static partial void rl_redisplay();

    [LibraryImport(Library)]
    private static partial int rl_clear_visible_line();

    [LibraryImport(Library)]
    private static partial int rl_reset_line_state();

    [LibraryImport(Library)]
    private static partial void rl_reset_screen_size();

    [LibraryImport(Library)]
    private static partial void rl_get_screen_size(int* rows, int* columns);

    [LibraryImport(Library)]
    private static partial void clear_history();

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void add_history(string line);

    [LibraryImport(Library)]
    private static partial void using_history();
}
