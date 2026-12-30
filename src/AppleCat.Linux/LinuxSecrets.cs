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

using System.Security.Cryptography;
using System.Text.Json;
using AppleCat.Core;

namespace AppleCat.Linux;

/// <summary>A place of the system for one key.</summary>
internal interface IKeyPlace
{
    /// <summary>What it is called in the file that says where the key is.</summary>
    string Name { get; }

    /// <summary>Puts a key there. Gives what to remember in order to find it again, or null when this place isn't there.</summary>
    string? Keep(byte[] key);

    /// <summary>The key, or null when it can't be had now.</summary>
    byte[]? Find(string where);

    /// <summary>It works, and surely doesn't have this key. False when that can't be told, as when it is locked.</summary>
    bool Lacks(string where);
}

/// <summary>
/// Keeps passwords in a file, encrypted with a key that the system keeps: the keyring of the desktop,
/// or systemd for the user where there is no desktop. Without either they are kept in memory only,
/// and the user is told.
/// </summary>
public sealed class LinuxSecrets : SecretFile
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    private LinuxSecrets(string folder, byte[] key)
        : base(folder) => _key = key;

    /// <summary>Opens the passwords of a data folder.</summary>
    public static ISecretStore Open(string folder) => Open(folder, [new Keyring(), new SystemCredential()]);

    internal static ISecretStore Open(string folder, IReadOnlyList<IKeyPlace> places)
    {
        var file = Path.Combine(folder, "secrets.key");
        try
        {
            if (File.Exists(file))
            {
                var note = JsonSerializer.Deserialize<KeyNote>(File.ReadAllText(file));
                var its = places.FirstOrDefault(p => p.Name == note?.Place);
                return its?.Find(note!.Where) is { Length: 32 } known ? new LinuxSecrets(folder, known)
                    : its?.Lacks(note!.Where) == true ? new ForgetfulSecrets("Your saved passwords can't be read, because the key to them isn't on this computer. The folder with AppleCat's data seems to come from another one. "
                        + $"New passwords are forgotten when AppleCat closes. To save them again, close AppleCat, take secrets.key and secrets.json out of {folder}, and type your passwords again. "
                        + "/backup create -password on the other computer takes passwords along")
                    : new ForgetfulSecrets($"Your saved passwords can't be reached, because {(note?.Place == SystemCredential.Place
                        ? "systemd didn't give the key to them" : "the keyring that has their key is locked or isn't running")}. Until it is there, new ones are forgotten when AppleCat closes");
            }

            var key = RandomNumberGenerator.GetBytes(32);
            foreach (var place in places)
            {
                if (place.Keep(key) is { } where)
                {
                    using (var stream = new FileStream(file, new FileStreamOptions
                    {
                        Mode = FileMode.CreateNew,
                        Access = FileAccess.Write,
                        UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                    }))
                    {
                        JsonSerializer.Serialize(stream, new KeyNote(place.Name, where));
                    }

                    return new LinuxSecrets(folder, key);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            ErrorLog.Write(e);
            return new ForgetfulSecrets("Your saved passwords couldn't be read: " + e.Message);
        }

        return new ForgetfulSecrets("This system has no keyring that AppleCat can use, so passwords are forgotten when it closes", mayHaveOlder: false);
    }

    protected override byte[] Protect(byte[] secret, byte[] name)
    {
        ArgumentNullException.ThrowIfNull(secret);
        var whole = new byte[NonceSize + TagSize + secret.Length];
        RandomNumberGenerator.Fill(whole.AsSpan(0, NonceSize));
        using var cipher = new AesGcm(_key, TagSize);
        cipher.Encrypt(whole.AsSpan(0, NonceSize), secret, whole.AsSpan(NonceSize + TagSize), whole.AsSpan(NonceSize, TagSize), name);
        return whole;
    }

    protected override byte[] Unprotect(byte[] secret, byte[] name)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (secret.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("It is too short");
        }

        var plain = new byte[secret.Length - NonceSize - TagSize];
        using var cipher = new AesGcm(_key, TagSize);
        cipher.Decrypt(secret.AsSpan(0, NonceSize), secret.AsSpan(NonceSize + TagSize), secret.AsSpan(NonceSize, TagSize), plain, name);
        return plain;
    }

    private sealed record KeyNote(string Place, string Where);

    /// <summary>For a system without a safe place, or one that can't be reached now. Nothing is written anywhere.</summary>
    /// <param name="mayHaveOlder">There are some from before that can't be read now, so nobody can tell which there are.</param>
    private sealed class ForgetfulSecrets(string problem, bool mayHaveOlder = true) : ISecretStore
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _secrets = new();

        public string? Problem => problem;

        public IReadOnlyCollection<string> Names => [.. _secrets.Keys];

        public string? Find(string name) => _secrets.GetValueOrDefault(name);

        public bool MayHave(string name) => mayHaveOlder || _secrets.ContainsKey(name);

        public bool IsKept(string name) => false;

        public void Keep(string name, string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                _secrets.TryRemove(name, out _);
            }
            else
            {
                _secrets[name] = value;
            }
        }
    }
}
