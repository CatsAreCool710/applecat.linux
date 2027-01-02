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

namespace AppleCat.Linux;

/// <summary>
/// The key to the saved passwords is in the keyring of the desktop, or systemd keeps it for the user
/// where there is no desktop. The user can have it in the data folder too.
/// </summary>
public static class LinuxSecrets
{
    public static MovableSecrets Open(string folder) => OperatingSystem.IsMacOS() ? OpenOnMac(folder) : Open(folder, TemporaryData.IsOne(folder) ? [] : [new Keyring(), new SystemCredential()]);

    /// <summary>
    /// The terminal version leaves the keychain alone, as that is usually locked over SSH. So the key is in the data
    /// folder, which only the user can look into, and a password of the user can lock it.
    /// </summary>
    internal static MovableSecrets OpenOnMac(string folder) =>
        new(folder, new("system", "With the system", []) { Usual = PasswordStorage.Folder, IsOnlyInFolder = true });

    internal static MovableSecrets Open(string folder, IReadOnlyList<IKeyPlace> places) => new(folder, new("keyring", "In the keyring, for this computer", places)
    {
        // A folder for this time only leaves nothing behind in the keyring.
        Usual = TemporaryData.IsOne(folder) ? PasswordStorage.Folder : PasswordStorage.System,
        WhyUnreachable = static place => place == SystemCredential.Place ? "systemd didn't give the key to them" : "the keyring that has their key is locked or isn't running",
    });
}
