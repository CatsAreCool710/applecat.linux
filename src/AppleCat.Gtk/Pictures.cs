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


using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>Reads pictures, which can come from anywhere.</summary>
internal static class Pictures
{
    /// <summary>Wider ones are made smaller while they are read.</summary>
    private const int Widest = 2560;

    /// <summary>The picture, or null when the system can't read it.</summary>
    public static Gdk.Texture? Read(ReadOnlyMemory<byte> file) => Load(file, Widest) is { } picture ? Gdk.Texture.NewForPixbuf(picture) : null;

    /// <summary>The middle of a picture, for a small one that is as wide as it is high.</summary>
    public static Gdk.Texture? ReadSquare(ReadOnlyMemory<byte> file)
    {
        // Enough for the largest zoom, also when it is much higher or wider than the other way.
        if (Load(file, widest: 256) is not { } whole)
        {
            return null;
        }

        var side = Math.Min(whole.GetWidth(), whole.GetHeight());
        return side <= 0 ? null : Gdk.Texture.NewForPixbuf(whole.NewSubpixbuf((whole.GetWidth() - side) / 2, (whole.GetHeight() - side) / 2, side, side));
    }

    /// <summary>Nothing but a color.</summary>
    public static Gdk.Texture Of(Rgb color)
    {
        const int Side = 16;
        using var bytes = GLib.Bytes.New([.. Enumerable.Repeat(new[] { color.R, color.G, color.B }, Side * Side).SelectMany(c => c)]);
        return Gdk.MemoryTexture.New(Side, Side, Gdk.MemoryFormat.R8g8b8, bytes, Side * 3);
    }

    private static GdkPixbuf.Pixbuf? Load(ReadOnlyMemory<byte> file, int widest)
    {
        try
        {
            using var loader = GdkPixbuf.PixbufLoader.New();
            var isTooLarge = false;
            loader.OnSizePrepared += (_, e) =>
            {
                isTooLarge = (long)e.Width * e.Height is 0 or > PicturePages.MostPixels;
                if (isTooLarge)
                {
                    loader.SetSize(1, 1);
                }
                else if (e.Width > widest)
                {
                    loader.SetSize(widest, Math.Max(1, (int)((long)e.Height * widest / e.Width)));
                }
            };
            using var bytes = GLib.Bytes.New(file.ToArray());
            loader.WriteBytes(bytes);
            loader.Close();
            return isTooLarge ? null : loader.GetPixbuf();
        }
        catch (GLib.GException e)
        {
            ErrorLog.Write(e);
            return null;
        }
    }
}
