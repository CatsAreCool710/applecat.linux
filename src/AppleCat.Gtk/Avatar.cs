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

namespace AppleCat.Desktop;

/// <summary>
/// The round picture of someone or of a network, as large as the text beside it. That text says who
/// it is, so a screen reader doesn't come across the picture.
/// </summary>
internal sealed class Avatar
{
    /// <summary>What was read of each picture, or null when it couldn't be. They come again and again as lists scroll.</summary>
    private static readonly ConditionalWeakTable<byte[], StrongBox<Gdk.Texture?>> _known = [];

    private readonly Gtk.Image _image = Gtk.Image.New().Styled("avatar");

    private readonly MovingPlace _moving;

    public Avatar()
    {
        _moving = new MovingPlace(_image);
        _image.Overflow = Gtk.Overflow.Hidden;
        _image.Visible = false;
        _image.AccessibleRole = Gtk.AccessibleRole.Presentation;
    }

    public Gtk.Widget Widget => _image;

    /// <summary>The message that it is in is selected.</summary>
    public void Select(bool isSelected) => _moving.IsSelected = isSelected;

    /// <summary>Shows a picture, or nothing at all when there is none.</summary>
    public void Show(ReadOnlyMemory<byte> file)
    {
        _moving.Stop();
        var picture = file.IsEmpty ? null
            : MemoryMarshal.TryGetArray(file, out var held) && held.Array is { } array ? _known.GetValue(array, _ => new(Pictures.ReadSquare(file))).Value
            : Pictures.ReadSquare(file);
        if (picture is null)
        {
            _image.Clear();
        }
        else
        {
            _image.SetFromPaintable(picture);
            _moving.Show(file, frame => _image.SetFromPaintable(frame is null ? picture : Pictures.Middle(frame)));
        }

        _image.Visible = picture is not null;
    }
}
