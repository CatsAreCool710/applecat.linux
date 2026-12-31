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
    internal static string FileIn(string name) => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SavedNamesTests.List)!, "../..", name));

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

    [Fact]
    public void Software_centers_can_find_the_desktop_entry()
    {
        var component = System.Xml.Linq.XElement.Load(FileIn($"packaging/{Registration.Id}.metainfo.xml"));
        Assert.Equal(Registration.Id, component.Element("id")?.Value);
        Assert.Equal(Registration.Id + ".desktop", component.Element("launchable")?.Value);
        Assert.Equal("desktop-application", component.Attribute("type")?.Value);
    }

    [Fact]
    public void The_desktop_has_a_large_icon_and_a_symbolic_one()
    {
        foreach (var file in new[] { "applecat.svg", "applecat-symbolic.svg" })
        {
            var icon = System.Xml.Linq.XElement.Load(FileIn("packaging/icons/" + file));
            Assert.Equal("svg", icon.Name.LocalName);
            Assert.NotNull(icon.Attribute("viewBox"));
        }

        using var image = File.OpenRead(FileIn("packaging/icons/128.png"));
        Span<byte> head = stackalloc byte[24];
        image.ReadExactly(head);
        Assert.Equal(128, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[16..]));
        Assert.Equal(128, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(head[20..]));
    }

    [Theory]
    [InlineData("applecat", "Gtk")]
    [InlineData("applecat-cli", "Terminal")]
    public void The_manual_and_the_shells_know_the_options_in_help(string name, string project)
    {
        var source = File.ReadAllText(FileIn($"src/AppleCat.{project}/Program.cs"));
        var help = source.Split("\"\"\"")[1] + AppleCat.Core.StartOptions.Usage;
        var options = System.Text.RegularExpressions.Regex.Matches(help, @"--[a-z-]+").Select(m => m.Value).Distinct().ToList();
        Assert.Contains("--data", options);
        Assert.Contains("--version", options);
        foreach (var file in new[] { name + ".1", name + ".bash", name + ".fish", "_" + name })
        {
            var text = File.ReadAllText(FileIn("packaging/" + file)).Replace(@"\-", "-", StringComparison.Ordinal);
            Assert.All(options, option =>
            {
                var flag = file.EndsWith(".fish", StringComparison.Ordinal) ? $" -l {option[2..]} " : option;
                Assert.Contains(flag, text, StringComparison.Ordinal);
            });
        }
    }
}
