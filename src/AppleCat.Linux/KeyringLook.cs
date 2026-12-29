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
using Tmds.DBus.Protocol;

namespace AppleCat.Linux;

/// <summary>Looks into the keyrings without asking the user for anything and without changing them.</summary>
internal static class KeyringLook
{
    /// <summary>Whether all of them are open, and none has this.</summary>
    /// <remarks>
    /// Looking for it through libsecret gives nothing both when it isn't there and when the user doesn't unlock
    /// the keyring, and some keyrings don't say what they have while they are locked.
    /// </remarks>
    public static bool Lacks(string attribute, string value, string? address)
    {
        if (address is null)
        {
            return false;
        }

        try
        {
            return Task.Run(() => LacksAsync(attribute, value, address)).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException or TimeoutException)
        {
            ErrorLog.Write(e);
            return false;
        }
    }

    private static async Task<bool> LacksAsync(string attribute, string value, string address)
    {
        const string Service = "org.freedesktop.secrets";
        const string Place = "/org/freedesktop/secrets";
        using var bus = new DBusConnection(address);
        await bus.ConnectAsync().ConfigureAwait(false);

        // The usual keyring is the one that the key would be in.
        if (await bus.CallMethodAsync(Alias(), static (m, _) => m.GetBodyReader().ReadObjectPathAsString(), null).ConfigureAwait(false) is "/")
        {
            return false;
        }

        var keyrings = await PropertyAsync(Place, "org.freedesktop.Secret.Service", "Collections").ConfigureAwait(false);
        for (var i = 0; i < keyrings.Count; i++)
        {
            if ((await PropertyAsync(keyrings.GetItem(i).GetObjectPathAsString(), "org.freedesktop.Secret.Collection", "Locked").ConfigureAwait(false)).GetBool())
            {
                return false;
            }
        }

        return await bus.CallMethodAsync(Search(), static (m, _) =>
        {
            var reader = m.GetBodyReader();
            return reader.ReadArrayOfObjectPath().Length + reader.ReadArrayOfObjectPath().Length;
        }, null).ConfigureAwait(false) == 0;

        MessageBuffer Alias()
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Service, Place, "org.freedesktop.Secret.Service", "ReadAlias", "s");
            writer.WriteString("default");
            return writer.CreateMessage();
        }

        MessageBuffer Search()
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Service, Place, "org.freedesktop.Secret.Service", "SearchItems", "a{ss}");
            var all = writer.WriteDictionaryStart();
            writer.WriteDictionaryEntryStart();
            writer.WriteString(attribute);
            writer.WriteString(value);
            writer.WriteDictionaryEnd(all);
            return writer.CreateMessage();
        }

        MessageBuffer Property(string path, string of, string name)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Service, path, "org.freedesktop.DBus.Properties", "Get", "ss");
            writer.WriteString(of);
            writer.WriteString(name);
            return writer.CreateMessage();
        }

        Task<VariantValue> PropertyAsync(string path, string of, string name) =>
            bus.CallMethodAsync(Property(path, of, name), static (m, _) => m.GetBodyReader().ReadVariantValue(), null);
    }
}
