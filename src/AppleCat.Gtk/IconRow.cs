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

namespace AppleCat.Desktop;

/// <summary>
/// Icons before a text, as large as its letters. What they mean is in the text too, or in what is
/// said about the row, so a screen reader doesn't come across them.
/// </summary>
internal sealed class IconRow
{
    private readonly Gtk.Box _row = Widgets.Row(2);
    private readonly List<Gtk.Image> _images = [];

    public IconRow()
    {
        _row.AccessibleRole = Gtk.AccessibleRole.Presentation;
        _row.Visible = false;
    }

    public Gtk.Widget Widget => _row;

    public void Show(IReadOnlyList<(string Name, Rgb Color)> icons)
    {
        while (_images.Count < icons.Count)
        {
            var image = Gtk.Image.New().Styled("icon");
            image.AccessibleRole = Gtk.AccessibleRole.Presentation;
            _images.Add(image);
            _row.Append(image);
        }

        foreach (var (i, image) in _images.Index())
        {
            image.Visible = i < icons.Count;
            if (i < icons.Count)
            {
                image.SetFromPaintable(Pictures.OfIcon(icons[i].Name, icons[i].Color));
            }
        }

        _row.Visible = icons.Count > 0;
    }
}
