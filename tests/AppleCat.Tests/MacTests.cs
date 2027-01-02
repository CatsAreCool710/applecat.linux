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

using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Linux;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>What the terminal version does in another way on a Mac. All of it can be tried on Linux.</summary>
public sealed partial class MacTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-mac-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_list_of_users_tells_who_is_at_another_computer()
    {
        const string Users = "cait             console      Dec 30 09:12 \ncait             ttys000      Jan  1 19:35 (192.0.2.7)\ncait             ttys001      Jan  1 19:40 \n";
        Assert.True(MacSystem.IsRemote(Users, "ttys000"));
        Assert.False(MacSystem.IsRemote(Users, "ttys001"));
        Assert.Null(MacSystem.IsRemote(Users, "ttys002"));
        Assert.Null(MacSystem.IsRemote("", "ttys000"));
        Assert.True(MacSystem.IsOverSsh(v => v == "SSH_TTY" ? "/dev/ttys000" : null));
        Assert.False(MacSystem.IsOverSsh(_ => null));
    }

    [Fact]
    public void A_notification_is_only_text() =>
        Assert.Equal("display notification \"hi\\\" & quit \\\\ there\" with title \"ann\"\n", MacSystem.NotificationOf("ann", "hi\" & quit \\\nthere".Replace("\\\n", "\\ ", StringComparison.Ordinal)));

    [Fact]
    public void The_voices_are_read_from_the_list()
    {
        const string List = "Samantha            en_US    # Hello! My name is Samantha.\nBad News            en_US    # Hello!\nEddy (German (Germany)) de_DE    # Hallo!\n(null)              - (null)\nSamantha            en_US    # Again.\n";
        Assert.Equal(["Samantha", "Bad News", "Eddy (German (Germany))"], MacVoice.NamesIn(List));
    }

    [Fact]
    public void The_voice_gets_faster_step_by_step()
    {
        Assert.Equal([90, 175, 500], new[] { 0, 50, 100 }.Select(MacVoice.WordsPerMinute));
        Assert.Equal(Enumerable.Range(0, 101).Select(MacVoice.WordsPerMinute).Order(), Enumerable.Range(0, 101).Select(MacVoice.WordsPerMinute));
    }

    [Fact]
    public void Nobody_else_gives_the_voice_commands()
    {
        Assert.DoesNotContain("[[", MacVoice.Plain("hi [[slnc 99999999]] there [[[x"), StringComparison.Ordinal);
        Assert.Equal("a [b] c", MacVoice.Plain("a [b] c"));
    }

    [Fact]
    public void Only_what_plays_sounds_is_a_sound_device() =>
        Assert.Equal([("Speakers", "Speakers")], SoundPlayer.ReadMacDevices("""{"SPAudioDataType":[{"_items":[{"_name":"Microphone","coreaudio_device_input":1},{"_name":"Speakers","coreaudio_device_output":2}]},{"_name":"empty"}]}"""));

    [Fact]
    public void Passwords_are_in_the_folder_and_nothing_is_asked()
    {
        var secrets = LinuxSecrets.OpenOnMac(_folder);
        secrets.Keep("one", "secret");
        Assert.False(secrets.NeedsChoice);
        Assert.Equal(["folder", "password"], ChatApp.PasswordStorageOf(secrets).Choices);
        Assert.Equal("secret", LinuxSecrets.OpenOnMac(_folder).Find("one"));
    }

    [Fact]
    public void The_settings_name_nothing_that_only_Linux_has()
    {
        var settings = LinuxSettings.OfMac();
        Assert.All(settings, s => Assert.DoesNotMatch(OnlyLinux(), s.Name + " " + s.About + " " + string.Join(' ', s.Choices)));
        Assert.Contains(settings, s => s.Name == "notify_through");
        Assert.DoesNotContain(settings, s => s.Name is "fenrir_socket" or "speech_through" or "notify_through_console");
    }

    [Fact]
    public void Each_system_has_a_guide_of_its_own()
    {
        foreach (var name in typeof(Guide).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("Guide", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(typeof(Guide).Assembly.GetManifestResourceStream(name)!);
            var all = reader.ReadToEnd();
            var (mac, linux) = (Guide.ForSystem(all, isMac: true), Guide.ForSystem(all, isMac: false));
            Assert.DoesNotContain("<!--", mac + linux, StringComparison.Ordinal);
            Assert.DoesNotContain("-->", mac + linux, StringComparison.Ordinal);
            Assert.DoesNotMatch(OnlyMac(), linux);
            Assert.True(!OnlyLinux().IsMatch(mac), name + ": " + string.Join(" | ", OnlyLinux().Matches(mac).Select(m => mac[Math.Max(0, m.Index - 60)..Math.Min(mac.Length, m.Index + 40)])));
        }
    }

    [GeneratedRegex("Fenrir|Orca|Cthulhu|keyring|systemd|Speech Dispatcher|PipeWire|ALSA|Arch Linux|xclip|wl-copy|text console\\b(?!,)|Linux console|dunst|GNOME|XDG", RegexOptions.IgnoreCase)]
    private static partial Regex OnlyLinux();

    [GeneratedRegex("Homebrew|brew |VoiceOver|macOS|keychain|iTerm")]
    private static partial Regex OnlyMac();
}
