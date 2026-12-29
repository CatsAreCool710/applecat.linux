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

namespace AppleCat.Desktop;

/// <summary>
/// Emoji in the color of the text. Pango draws a letter as its font has it, and has no way to ask
/// for another color. So the fonts with colors of their own are left out, and one that has emoji as
/// plain shapes takes their place. Where there is none, they stay as they are.
/// </summary>
internal static partial class EmojiFont
{
    private const string Fontconfig = "libfontconfig.so.1";

    /// <summary>A face that every font for emoji has.</summary>
    private const uint Face = 0x1F600;

    private const string WithoutColors = """
        <?xml version="1.0"?>
        <!DOCTYPE fontconfig SYSTEM "urn:fontconfig:fonts.dtd">
        <fontconfig><selectfont><rejectfont><pattern><patelt name="color"><bool>true</bool></patelt></pattern></rejectfont></selectfont></fontconfig>
        """;

    /// <summary>The fonts without colors, 0 when none of them has emoji, and null as long as nobody asked.</summary>
    private static nint? _plain;
    private static bool _isPlain;

    /// <summary>Why emoji stay in color, or null when they don't have to.</summary>
    public static string? Problem => Plain == 0 ? "None of your fonts has emoji in one color, so they stay in color. Noto Emoji is such a font." : null;

    private static nint Plain => _plain ??= Load();

    /// <summary>Has all windows show emoji in color, or in the color of the text. True when that changed something.</summary>
    public static bool Use(bool isInColor)
    {
        if (_isPlain == !isInColor || (!isInColor && Plain == 0))
        {
            return false;
        }

        _isPlain = !isInColor;
        pango_fc_font_map_set_config(pango_cairo_font_map_get_default(), _isPlain ? Plain : 0);

        // Text that was measured with the other font has to be measured again.
        var windows = Gtk.Window.GetToplevels();
        for (var i = 0u; i < windows.GetNItems(); i++)
        {
            if (windows.GetObject(i) is Gtk.Widget window)
            {
                Measure(window);
            }
        }

        return true;
    }

    private static void Measure(Gtk.Widget widget)
    {
        widget.QueueResize();
        for (var inner = widget.GetFirstChild(); inner is not null; inner = inner.GetNextSibling())
        {
            Measure(inner);
        }
    }

    private static nint Load()
    {
        try
        {
            var config = FcInitLoadConfig();
            if (config == 0)
            {
                return 0;
            }

            if (FcConfigParseAndLoadFromMemory(config, WithoutColors, 1) != 0 && FcConfigBuildFonts(config) != 0 && HasEmoji(config))
            {
                FontLoader.AddTo(config);
                return config;
            }

            FcConfigDestroy(config);
            return 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            ErrorLog.Write(e);
            return 0;
        }
    }

    private static bool HasEmoji(nint config)
    {
        var (letters, wanted, about) = (FcCharSetCreate(), FcPatternCreate(), FcObjectSetCreate());
        var isAsked = FcCharSetAddChar(letters, Face) != 0 && FcPatternAddCharSet(wanted, "charset", letters) != 0 && FcObjectSetAdd(about, "family") != 0;
        var found = isAsked ? FcFontList(config, wanted, about) : 0;

        // How many there are is the first thing in it.
        var isAny = found != 0 && Marshal.ReadInt32(found) > 0;
        if (found != 0)
        {
            FcFontSetDestroy(found);
        }

        FcObjectSetDestroy(about);
        FcPatternDestroy(wanted);
        FcCharSetDestroy(letters);
        return isAny;
    }

    [LibraryImport("libpangocairo-1.0.so.0")]
    private static partial nint pango_cairo_font_map_get_default();

    [LibraryImport("libpangoft2-1.0.so.0")]
    private static partial void pango_fc_font_map_set_config(nint map, nint config);

    [LibraryImport(Fontconfig)]
    private static partial nint FcInitLoadConfig();

    [LibraryImport(Fontconfig, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int FcConfigParseAndLoadFromMemory(nint config, string text, int complains);

    [LibraryImport(Fontconfig)]
    private static partial int FcConfigBuildFonts(nint config);

    [LibraryImport(Fontconfig)]
    private static partial void FcConfigDestroy(nint config);

    [LibraryImport(Fontconfig)]
    private static partial nint FcCharSetCreate();

    [LibraryImport(Fontconfig)]
    private static partial int FcCharSetAddChar(nint letters, uint letter);

    [LibraryImport(Fontconfig)]
    private static partial void FcCharSetDestroy(nint letters);

    [LibraryImport(Fontconfig)]
    private static partial nint FcPatternCreate();

    [LibraryImport(Fontconfig, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int FcPatternAddCharSet(nint pattern, string name, nint letters);

    [LibraryImport(Fontconfig)]
    private static partial void FcPatternDestroy(nint pattern);

    [LibraryImport(Fontconfig)]
    private static partial nint FcObjectSetCreate();

    [LibraryImport(Fontconfig, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int FcObjectSetAdd(nint about, string name);

    [LibraryImport(Fontconfig)]
    private static partial void FcObjectSetDestroy(nint about);

    [LibraryImport(Fontconfig)]
    private static partial nint FcFontList(nint config, nint pattern, nint about);

    [LibraryImport(Fontconfig)]
    private static partial void FcFontSetDestroy(nint found);
}
