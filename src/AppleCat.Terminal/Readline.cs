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
using AppleCat.Linux;

namespace AppleCat.Terminal;

/// <summary>
/// The line that is typed in, by GNU Readline: with the keys that people know from their shell, and
/// those they set for themselves in ~/.inputrc. It is always one row high.
/// </summary>
/// <remarks>
/// Readline has only one line, so there is only one of these. All of it runs on one thread. It has the
/// text, the cursor and the keys, always as UTF-8, and <see cref="InputLine"/> puts them on the screen.
/// </remarks>
internal static unsafe partial class Readline
{
    private const string Library = "readline";

    static Readline() => NativeLibrary.SetDllImportResolver(typeof(Readline).Assembly, (name, _, _) => name == Library && (_library != 0 || TryLoad(out _library)) ? _library : 0);

    /// <summary>The library that macOS has under this name is another one, so there it is that of Homebrew.</summary>
    private static readonly string[] _libraries = OperatingSystem.IsMacOS() ? Sox.InHomebrew("readline", "libreadline.8.dylib") : ["libreadline.so.8"];

    public static bool TryLoad(out nint library)
    {
        library = 0;
        foreach (var name in _libraries)
        {
            if (NativeLibrary.TryLoad(name, out library))
            {
                return true;
            }
        }

        return false;
    }

    private static readonly string[] _maps = ["emacs", "vi-insert", "vi-command"];
    private static readonly Dictionary<string, Action> _keys = [];

    /// <summary>What a key did before it was given something of ours to do: a function, or a text that is typed for it.</summary>
    private static readonly Dictionary<(string Map, string Key), (nint Function, string? Macro)> _before = [];
    private static readonly Queue<byte> _bytes = new();
    private static readonly InputLine _line = new();

    /// <summary>What would write on the screen where it likes, or clear it. AppleCat has its own ways for these.</summary>
    private static readonly string[] _unwanted =
    [
        "rl_clear_screen", "rl_clear_display", "rl_complete", "rl_possible_completions", "rl_insert_completions", "rl_menu_complete", "rl_backward_menu_complete",
        "rl_dump_functions", "rl_dump_variables", "rl_dump_macros",

        // These end the line in ways that only a shell has a use for.
        "rl_operate_and_get_next", "rl_insert_comment", "rl_vi_eof_maybe",
    ];

    private static readonly string[] _allMaps = ["emacs", "emacs-meta", "emacs-ctlx", "vi-insert", "vi-command"];
    private static nint _library;
    private static nint _prompt;
    private static int _columns = 80;
    private static string? _accepted;

    /// <summary>Something went wrong in what a key does. It can't go through Readline.</summary>
    public static event Action<Exception>? Failed;

    /// <summary>Finds the library, or throws a <see cref="DllNotFoundException"/>.</summary>
    public static void Load()
    {
        if (_library == 0 && !TryLoad(out _library))
        {
            throw new DllNotFoundException(OperatingSystem.IsMacOS() ? "it needs GNU Readline 8. To install it, type: brew install readline" : "it needs GNU Readline 8. The package is called readline, and libreadline8 or libreadline8t64 on Debian and Ubuntu.");
        }
    }

    /// <summary>Shows codes such as that for bold in two letters, for those who don't see which are in reverse.</summary>
    public static bool HasLongCodes
    {
        get => _line.HasLongCodes;
        set
        {
            if (value != _line.HasLongCodes)
            {
                _line.HasLongCodes = value;
                if (_library != 0 && Text.Any(char.IsControl))
                {
                    Draw();
                }
            }
        }
    }

    private const nuint Searching = 0x80;

    internal static bool UsesEscape
    {
        get
        {
            const nuint Number = 0x400;
            return *(int*)Global("rl_editing_mode") == 0 || IsIn(Searching | Number);
        }
    }

    private static bool IsIn(nuint states) => (*(nuint*)Global("rl_readline_state") & states) != 0;

    /// <summary>The user is searching what they sent before, and the keys go there.</summary>
    public static bool IsSearching
    {
        get
        {
            // The other one is that of vi, which looks for the whole text when Enter is pressed.
            const nuint AtOnce = 0x100;
            return IsIn(Searching | AtOnce);
        }
    }

    /// <summary>Ends a search, with what was in the line before it. False when there is none.</summary>
    public static bool EndSearch()
    {
        if (!IsSearching)
        {
            return false;
        }

        // Ctrl+G, which always means this there.
        Take("\a"u8);
        return true;
    }

    public static void Start(string prompt)
    {
        Load();
        Set("rl_readline_name", Marshal.StringToCoTaskMemUTF8("AppleCat"));
        Set("rl_getc_function", (nint)(delegate* unmanaged[Cdecl]<nint, int>)&NextByte);
        Set("rl_input_available_hook", (nint)(delegate* unmanaged[Cdecl]<int>)&HasByte);
        Set("rl_redisplay_function", (nint)(delegate* unmanaged[Cdecl]<void>)&Redraw);

        // Signals, pasting and the size are ours to see to.
        *(int*)Global("rl_catch_signals") = 0;
        *(int*)Global("rl_catch_sigwinch") = 0;
        *(int*)Global("rl_change_environment") = 0;
        _prompt = Marshal.StringToCoTaskMemUTF8(prompt);
        Native.InUtf8(Install);
        TakeUtf8();
    }

    // Every terminal's input has already been turned into UTF-8.
    private static void TakeUtf8()
    {
        _ = rl_variable_bind("convert-meta", "off");
        _ = rl_variable_bind("input-meta", "on");
        _ = rl_variable_bind("output-meta", "on");
    }

    private static void Install()
    {
        _ = rl_initialize();
        _ = rl_variable_bind("horizontal-scroll-mode", "on");
        _ = rl_variable_bind("enable-bracketed-paste", "off");
        foreach (var name in _allMaps)
        {
            var map = rl_get_keymap_by_name(name);
            foreach (var unwanted in _unwanted)
            {
                // Older versions don't have all of them.
                if (NativeLibrary.TryGetExport(_library, unwanted, out var function))
                {
                    _ = rl_unbind_function_in_map(function, map);
                }
            }

            // Older versions don't know these by themselves.
            if (name is "emacs" or "vi-insert" or "vi-command")
            {
                _ = rl_bind_keyseq_if_unbound_in_map("\\e[1;5C", Global("rl_forward_word"), map);
                _ = rl_bind_keyseq_if_unbound_in_map("\\e[1;5D", Global("rl_backward_word"), map);
                _ = rl_bind_keyseq_if_unbound_in_map("\\e[3;5~", Global("rl_kill_word"), map);
                _ = rl_bind_keyseq_if_unbound_in_map("\\e[H", Global("rl_beg_of_line"), map);
                _ = rl_bind_keyseq_if_unbound_in_map("\\e[F", Global("rl_end_of_line"), map);
                _ = rl_bind_keyseq_if_unbound_in_map("\\e[3~", Global("rl_delete"), map);
                BindEditing(map, "\e[D");
                BindEditing(map, "\e[C");
                BindEditing(map, "\u007f");
                BindEditing(map, "\b");
                BindEditing(map, "\e[3~");
            }
        }

        rl_callback_handler_install(_prompt, &Accepted);
    }

    // Bind the ordinary editing keys beneath /bind, leaving a different choice in .inputrc alone.
    private static void BindEditing(nint map, string sequence)
    {
        var type = 0;
        var before = rl_function_of_keyseq(sequence, map, &type);
        var usual = sequence switch
        {
            "\e[D" => before == Global("rl_backward_char"),
            "\e[C" => before == Global("rl_forward_char"),
            "\e[3~" => before == Global("rl_delete") || before == Global("rl_vi_delete"),
            _ => before == Global("rl_rubout") || before == Global("rl_vi_rubout"),
        };
        if (before == 0 || (type == 0 && usual))
        {
            _ = rl_bind_keyseq_in_map(Escaped(sequence), &Edit, map);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Edit(int count, int key)
    {
        Try(() =>
        {
            var deletes = key is 8 or 127 or '~';
            var back = key is 8 or 127 or 'D';
            var text = Text;
            var caret = Caret;
            var ends = new List<int> { 0 };
            foreach (var letter in Letters.Of(text))
            {
                ends.Add(ends[^1] + letter.Length);
            }

            var from = ends.BinarySearch(caret);
            if (from < 0)
            {
                from = ~from - (back ? 0 : 1);
            }

            var to = (int)Math.Clamp(from + (back ? -(long)count : count), 0, ends.Count - 1);
            int Point(int index) => Encoding.UTF8.GetByteCount(text.AsSpan(0, ends[index]));
            if (deletes)
            {
                _ = rl_delete_text(Point(Math.Min(from, to)), Point(Math.Max(from, to)));
                to = Math.Min(from, to);
            }

            *(int*)Global("rl_point") = Point(to);
        });
        return 0;
    }

    public static void End() => rl_callback_handler_remove();

    /// <summary>Gives the terminal back to the shell for a while.</summary>
    public static void Leave() => rl_deprep_terminal();

    public static void ComeBack() => rl_prep_terminal(1);

    /// <summary>Makes a key do something of ours, in every way of editing.</summary>
    public static void Bind(string sequence, Action action)
    {
        var isNew = !_keys.ContainsKey(sequence);
        _keys[sequence] = action;
        foreach (var name in _maps)
        {
            var map = rl_get_keymap_by_name(name);
            if (isNew)
            {
                const int Function = 0;
                const int Macro = 2;
                var type = 0;
                var before = rl_function_of_keyseq(sequence, map, &type);
                _before[(name, sequence)] = before == 0 ? default : type switch
                {
                    Function => (before, null),
                    Macro => (0, Marshal.PtrToStringUTF8(before)),
                    _ => default,
                };
            }

            _ = rl_bind_keyseq_in_map(Escaped(sequence), &Pressed, map);
        }
    }

    /// <summary>Has a key do again what it did before <see cref="Bind"/>.</summary>
    public static void Unbind(string sequence)
    {
        if (_keys.Remove(sequence))
        {
            foreach (var name in _maps)
            {
                var map = rl_get_keymap_by_name(name);
                if (!_before.Remove((name, sequence), out var before) || before.Macro is null)
                {
                    _ = rl_bind_keyseq_in_map(Escaped(sequence), (delegate* unmanaged[Cdecl]<int, int, int>)before.Function, map);
                }
                else
                {
                    _ = rl_macro_bind(Escaped(sequence), Escaped(before.Macro), map);
                }
            }
        }
    }

    /// <summary>Whether a key does anything, whether in Readline or here.</summary>
    public static bool IsBound(string sequence)
    {
        const int KeyMap = 1;
        var type = 0;
        return rl_function_of_keyseq(sequence, rl_get_keymap(), &type) != 0 && type != KeyMap;
    }

    /// <summary>Lets Readline take a key.</summary>
    public static void Take(ReadOnlySpan<byte> key)
    {
        // For Readline, Ctrl+X only begins something, and it would wait for the next key.
        if (key.Length == 1 && _keys.TryGetValue(((char)key[0]).ToString(), out var own) && IsBeginning(key[0]))
        {
            Try(own);
            return;
        }

        // Of a key that means nothing, Readline would take the first part and type the rest.
        if (key is [0x1B, (byte)'[' or (byte)'O', _, ..] && !IsBound(Encoding.UTF8.GetString(key)))
        {
            return;
        }

        foreach (var one in key)
        {
            _bytes.Enqueue(one);
        }

        while (_bytes.Count > 0)
        {
            rl_callback_read_char();
            if (_accepted is { } text)
            {
                // Readline consults the locale again as it starts the next line, after Accepted.
                _accepted = null;
                Native.UseUtf8();
                TakeUtf8();

                // A key of ~/.inputrc ended the line. That is Enter here, and nothing of the text may get lost.
                if (_keys.TryGetValue("\r", out var enter))
                {
                    Put(text);
                    Try(enter);
                }
            }
        }

        if (*(nint*)Global("rl_last_func") == Global("rl_refresh_line"))
        {
            // The key for drawing the line anew. Readline takes it for empty, and so it is taken away first.
            *(nint*)Global("rl_last_func") = 0;
            DrawAgain();
        }
    }

    public static string Text => Marshal.PtrToStringUTF8(*(nint*)Global("rl_line_buffer")) ?? "";

    /// <summary>Where the cursor is, counted in the letters of <see cref="Text"/>.</summary>
    public static int Caret => Encoding.UTF8.GetCharCount((byte*)*(nint*)Global("rl_line_buffer"), *(int*)Global("rl_point"));

    /// <summary>Puts another text in the line. Undo doesn't bring the old one back.</summary>
    public static void Put(string text, int? caret = null)
    {
        // Otherwise the next letters would go on with the search, and put something else there.
        EndSearch();
        rl_replace_line(text.Replace("\0", "", StringComparison.Ordinal), 1);
        *(int*)Global("rl_point") = Encoding.UTF8.GetByteCount(text.AsSpan(0, Math.Clamp(caret ?? text.Length, 0, text.Length)));
    }

    /// <summary>Types a text where the cursor is.</summary>
    public static void Insert(string text)
    {
        EndSearch();
        _ = rl_insert_text(text);
    }

    /// <summary>Shows what changed.</summary>
    public static void Draw() => Native.Write(1, _line.Show(Prompt(), Text, Caret, _columns, Abilities.Now));

    /// <summary>Takes the line off the screen. What is in it stays.</summary>
    public static void Clear() => Native.Write(1, _line.Clear());

    /// <summary>Draws the line anew, with another prompt if one is given.</summary>
    public static void DrawAgain(string? prompt = null)
    {
        Clear();
        if (prompt is not null)
        {
            _ = rl_set_prompt(prompt);
        }

        Draw();
    }

    /// <summary>What is before the text: what was set, what Readline asks for while it searches, and the way of editing where ~/.inputrc says to show it.</summary>
    private static string Prompt()
    {
        var shown = Seen(Marshal.PtrToStringUTF8(*(nint*)Global("rl_display_prompt")) ?? "");
        if (Variable("show-mode-in-prompt") != "on")
        {
            return shown;
        }

        var way = *(int*)Global("rl_editing_mode") == 1 ? "emacs-mode-string"
            : rl_get_keymap() == rl_get_keymap_by_name("vi-insert") ? "vi-ins-mode-string" : "vi-cmd-mode-string";
        return Seen(Variable(way)) + shown;
    }

    /// <summary>What isn't seen is between two signs in a prompt, such as colors.</summary>
    private static string Seen(string prompt)
    {
        while (prompt.IndexOf('\u0001', StringComparison.Ordinal) is >= 0 and var from)
        {
            var to = prompt.IndexOf('\u0002', from);
            prompt = prompt.Remove(from, to < 0 ? 1 : to - from + 1);
        }

        return prompt;
    }

    private static string Variable(string name) => Marshal.PtrToStringUTF8(rl_variable_value(name)) ?? "";

    /// <summary>Asks the terminal for its size.</summary>
    public static (int Rows, int Columns) Size()
    {
        int rows;
        int columns;
        rl_reset_screen_size();
        rl_get_screen_size(&rows, &columns);
        var size = Dimensions(rows, columns);
        _columns = size.Columns;
        return size;
    }

    internal static (int Rows, int Columns) Dimensions(int rows, int columns) => (Math.Max(1, rows), Math.Max(1, columns));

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
    private static void Redraw() => Try(Draw);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Accepted(byte* line)
    {
        _accepted = Marshal.PtrToStringUTF8((nint)line) ?? "";
        NativeMemory.Free(line);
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
        _ = rl_function_of_keyseq(((char)key).ToString(), rl_get_keymap(), &type);
        return type == KeyMap;
    }

    [LibraryImport(Library)]
    private static partial int rl_initialize();

    [LibraryImport(Library)]
    private static partial int rl_delete_text(int start, int end);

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
    private static partial int rl_macro_bind(string keys, string typed, nint map);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint rl_get_keymap_by_name(string name);

    [LibraryImport(Library)]
    private static partial nint rl_get_keymap();

    [LibraryImport(Library)]
    private static partial int rl_unbind_function_in_map(nint function, nint map);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int rl_bind_keyseq_if_unbound_in_map(string keys, nint function, nint map);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint rl_variable_value(string name);

    /// <summary>Takes the keys as they are, not in the form that binding them needs.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint rl_function_of_keyseq(string keys, nint map, int* type);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void rl_replace_line(string text, int clearsUndo);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int rl_insert_text(string text);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int rl_set_prompt(string prompt);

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
