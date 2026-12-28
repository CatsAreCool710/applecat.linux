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

/// <summary>The version, who made it, and what it is made with.</summary>
internal static class About
{
    private static readonly MadeWith[] Parts =
    [
        new("Gir.Core", "Copyright © Marcel Tiede and contributors", "MIT"),
        new("GTK", "Copyright © the GTK Team", "LGPL-2.1", IsOfSystem: true),
        new("libotr", "Copyright © Ian Goldberg, David Goulet, Rob Smits, Chris Alexander, Willy Lew, Lisa Du and Nikita Borisov", "LGPL-2.1", IsOfSystem: true),
        new("NAudio", "Copyright © Mark Heath", "MIT"),
        new("Tmds.DBus.Protocol", "Copyright © Tom Deseyn", "MIT"),
    ];

    /// <summary>The same without its buttons, for a window that has nothing for them to work with.</summary>
    public static Pages Make(string folder) => Pages.Reading("About AppleCat", f =>
    {
        f.Reading("_Version", AboutPages.Version);
        f.Note(Field.Escape($"Settings and history: {folder}"));
        f.Add(new ListField("_Made with")).Fill(Parts.Select(p => p.ToString()), 0);
    });

    public static void Open(IDialogs dialogs, ChatApp app, string folder) =>
        dialogs.Open(own => AboutPages.Make(own, app, "Linux", folder, Parts, Path.Combine(AppContext.BaseDirectory, "Licenses")));
}
