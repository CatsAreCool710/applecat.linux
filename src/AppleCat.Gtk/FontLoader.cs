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
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>Has Fontconfig, where GTK gets its fonts, know those that come with AppleCat. Only this program sees them.</summary>
internal static partial class FontLoader
{
    /// <param name="config">Some fonts, or 0 for those that everything goes by. These have to get them before GTK looks at any.</param>
    public static void AddTo(nint config = 0)
    {
        try
        {
            if (Directory.Exists(FontFiles.Folder) && FcConfigAppFontAddDir(config, FontFiles.Folder) == 0)
            {
                ErrorLog.Write($"The fonts in {FontFiles.Folder} couldn't be loaded.");
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            ErrorLog.Write(e);
        }
    }

    [LibraryImport("libfontconfig.so.1", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int FcConfigAppFontAddDir(nint config, string folder);
}
