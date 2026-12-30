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

using AppleCat.Linux;

namespace AppleCat.Tests;

/// <summary>What the packages tell the desktop and the shell about the two programs.</summary>
public sealed class PackageTests
{
    private static string FileIn(string name) => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SavedNamesTests.List)!, "../..", name));

    [Theory]
    [InlineData("SingleMainWindow=true")]
    [InlineData("X-GNOME-UsesNotifications=true")]
    public void The_desktop_knows_about_the_window_and_notifications(string line)
    {
        Assert.Contains(line, File.ReadLines(FileIn($"packaging/{Registration.Id}.desktop")));
        Assert.Contains(line, Registration.LinksEntry("/tmp/cats").Split('\n'));
    }

    [Fact]
    public void A_download_recognizes_its_earlier_desktop_entry()
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            var login = Path.Combine(folder.FullName, "login.desktop");
            var links = Path.Combine(folder.FullName, "open.desktop");
            var old = Registration.Entry(" %u", "/old/applecat")
                .Replace("SingleMainWindow=true\n", "", StringComparison.Ordinal)
                .Replace("X-GNOME-UsesNotifications=true\n", "", StringComparison.Ordinal);
            File.WriteAllText(links, old);
            Registration.Renew(null, login, links, false, "/new/applecat");
            Assert.Equal(Registration.Entry(" %u", "/new/applecat"), File.ReadAllText(links));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
