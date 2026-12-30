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

using System.ComponentModel;
using System.Diagnostics;
using AppleCat.Core;

namespace AppleCat.Linux;

/// <summary>
/// Lets systemd encrypt the key for this user on this computer, for servers and other places without a
/// keyring. From version 256 on, that needs no administrator.
/// </summary>
internal sealed class SystemCredential : IKeyPlace
{
    private const string Id = "applecat-key";

    public const string Place = "systemd";

    public string Name => Place;

    public string? Keep(byte[] key) =>
        Run("encrypt", Convert.ToBase64String(key)) is { Length: > 0 } made && Find(made) is { } kept && kept.AsSpan().SequenceEqual(key) ? made : null;

    public byte[]? Find(string where)
    {
        try
        {
            return Run("decrypt", where) is { Length: > 0 } key ? Convert.FromBase64String(key) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>It encrypts and decrypts, only not this one.</summary>
    public bool Lacks(string where) => Keep(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)) is not null && Find(where) is null;

    private static string? Run(string what, string input)
    {
        if (Programs.Find("systemd-creds") is not { } program)
        {
            ErrorLog.Write("systemd-creds isn't installed");
            return null;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, ["--user", "--name=" + Id, what, "-", "-"])
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;

            // Both are small, so neither side can wait for the other to read.
            process.StandardInput.Write(input);
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(10)))
            {
                process.Kill();
                ErrorLog.Write("systemd-creds didn't answer");
                return null;
            }

            if (process.ExitCode != 0)
            {
                ErrorLog.Write("systemd-creds: " + errors.Result.Trim());
                return null;
            }

            return output.Result.Trim();
        }
        catch (Exception e) when (e is Win32Exception or IOException or AggregateException)
        {
            ErrorLog.Write(e);
            return null;
        }
    }
}
