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
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>Reads pictures, which can come from anywhere.</summary>
internal static class Pictures
{
    /// <summary>Wider ones are made smaller while they are read.</summary>
    private const int Widest = 2560;

    private static readonly Dictionary<(string Name, Rgb Color), Gdk.Paintable?> _icons = [];

    /// <summary>What was read of each, and for which width. They come again and again as the list scrolls.</summary>
    private static readonly ConditionalWeakTable<LinkPreview, StrongBox<(int Most, Gdk.Texture? Picture)>> _below = [];

    /// <summary>The pictures behind the messages of all windows.</summary>
    public static Backdrops<Gdk.Texture> Backdrops { get; } = new(static file => ReadPoints(file, Backdrops<Gdk.Texture>.Widest, Backdrops<Gdk.Texture>.MostPixels), Of);

    /// <summary>Each point of a picture: blue, green, red and alpha. Null when the system can't read it.</summary>
    public static (byte[] Points, int Width, int Height)? ReadPoints(ReadOnlyMemory<byte> file, int widest, long most)
    {
        if (Load(file, widest, most) is not { } picture)
        {
            return null;
        }

        var (width, height, parts, along) = (picture.GetWidth(), picture.GetHeight(), picture.GetNChannels(), picture.GetRowstride());
        using var held = picture.ReadPixelBytes();
        var from = held.GetRegionSpan<byte>(0, held.GetSize());
        var points = new byte[width * height * 4];
        for (var (y, to) = (0, 0); y < height; y++)
        {
            for (var at = y * along; to < (y + 1) * width * 4; at += parts, to += 4)
            {
                (points[to], points[to + 1], points[to + 2], points[to + 3]) = (from[at + 2], from[at + 1], from[at], parts == 4 ? from[at + 3] : (byte)255);
            }
        }

        return (points, width, height);
    }

    /// <summary>A picture of such points.</summary>
    public static Gdk.Texture Of(byte[] points, int width, int height)
    {
        using var bytes = GLib.Bytes.New(points);
        return Gdk.MemoryTexture.New(width, height, Gdk.MemoryFormat.B8g8r8a8, bytes, (nuint)width * 4);
    }

    /// <summary>The middle of a picture, as wide as it is high.</summary>
    public static Gdk.Paintable? Middle(Gdk.Texture picture)
    {
        var (width, height) = (picture.GetWidth(), picture.GetHeight());
        var side = Math.Min(width, height);
        using var draw = Gtk.Snapshot.New();
        using var whole = Graphene.Rect.Alloc();
        using var seen = Graphene.Rect.Alloc();
        using var size = Graphene.Size.Alloc();
        whole.Init((side - width) / 2, (side - height) / 2, width, height);
        seen.Init(0, 0, side, side);
        size.Init(side, side);
        draw.PushClip(seen);
        draw.AppendTexture(picture, whole);
        draw.Pop();
        return draw.ToPaintable(size);
    }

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

    /// <summary>The picture of a link as large as it is in the list, or null when there is none that the system can read.</summary>
    public static Gdk.Texture? ReadBelow(LinkPreview link, int most)
    {
        // Twice as many points as are shown, for screens with a high resolution.
        var known = _below.GetValue(link, l => new((most, Load(l.Image, most * 2) is { } picture ? Gdk.Texture.NewForPixbuf(picture) : null)));
        if (known.Value.Most != most)
        {
            known.Value = (most, Load(link.Image, most * 2) is { } picture ? Gdk.Texture.NewForPixbuf(picture) : null);
        }

        return known.Value.Picture;
    }

    /// <summary>A picture as a smaller one, which is still as sharp as the screen can show it.</summary>
    public static Gdk.Paintable? Smaller(Gdk.Texture picture, int width, int height)
    {
        using var draw = Gtk.Snapshot.New();
        using var place = Graphene.Rect.Alloc();
        using var size = Graphene.Size.Alloc();
        place.Init(0, 0, width, height);
        size.Init(width, height);
        draw.AppendTexture(picture, place);
        return draw.ToPaintable(size);
    }

    /// <summary>One of <see cref="Icons"/>, drawn sharply at any size.</summary>
    public static Gdk.Paintable? OfIcon(string name, Rgb color)
    {
        if (!_icons.TryGetValue((name, color), out var icon))
        {
            using var draw = Gtk.Snapshot.New();
            using var path = Gsk.Path.Parse(Icons.PathOf(name));
            using var ink = new Gdk.RGBA { Red = color.R / 255f, Green = color.G / 255f, Blue = color.B / 255f, Alpha = 1 };
            using var size = Graphene.Size.Alloc();
            size.Init(Icons.Side, Icons.Side);
            if (path is not null)
            {
                draw.AppendFill(path, Gsk.FillRule.EvenOdd, ink);
            }

            _icons[(name, color)] = icon = draw.ToPaintable(size);
        }

        return icon;
    }

    /// <summary>Nothing but a color.</summary>
    public static Gdk.Texture Of(Rgb color, int width = 16, int height = 16)
    {
        using var bytes = GLib.Bytes.New([.. Enumerable.Repeat(new[] { color.R, color.G, color.B }, width * height).SelectMany(c => c)]);
        return Gdk.MemoryTexture.New(width, height, Gdk.MemoryFormat.R8g8b8, bytes, (nuint)(width * 3));
    }

    private static GdkPixbuf.Pixbuf? Load(ReadOnlyMemory<byte> file, int widest, long most = PicturePages.MostPixels)
    {
        // Reading each of a hundred thousand frames would take minutes.
        file = MovingPicture.FirstOnly(file);
        if (!LinkPreviews.IsUsualPicture(file.Span))
        {
            return null;
        }

        try
        {
            using var loader = GdkPixbuf.PixbufLoader.New();
            var isTooLarge = false;
            loader.OnSizePrepared += (_, e) =>
            {
                isTooLarge = (long)e.Width * e.Height is var all && (all == 0 || all > most);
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
