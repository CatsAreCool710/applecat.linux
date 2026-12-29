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

namespace AppleCat.Linux;

/// <summary>The keyring of the desktop, through libsecret. It can ask the user to unlock it.</summary>
internal sealed unsafe partial class Keyring : IKeyPlace
{
    private const string Library = "libsecret-1.so.0";
    private const string Glib = "libglib-2.0.so.0";
    private const string Attribute = "key";

    public string Name => "keyring";

    public string? Keep(byte[] key)
    {
        var where = Guid.NewGuid().ToString("N");
        return Try(schema =>
        {
            nint error = 0;
            using var attributes = new Attributes(where);
            var isKept = secret_password_storev_sync(schema, attributes.Table, null, "AppleCat", Convert.ToBase64String(key), 0, ref error) != 0;
            Tell(error);
            return isKept;
        }) && Find(where) is { } kept && kept.AsSpan().SequenceEqual(key) ? where : null;
    }

    public byte[]? Find(string where)
    {
        byte[]? found = null;
        Try(schema =>
        {
            nint error = 0;
            using var attributes = new Attributes(where);
            var password = secret_password_lookupv_sync(schema, attributes.Table, 0, ref error);
            Tell(error);
            if (password == 0)
            {
                return false;
            }

            found = Convert.FromBase64String(Marshal.PtrToStringUTF8(password)!);
            secret_password_free(password);
            return true;
        });
        return found;
    }

    public bool Lacks(string where) => KeyringLook.Lacks(Attribute, where, SessionBus.Address);

    private static bool Try(Func<nint, bool> action)
    {
        // The name of a schema, its flags, up to 32 attributes with their types, and room for later.
        var words = stackalloc nint[80];
        new Span<nint>(words, 80).Clear();
        var name = Marshal.StringToCoTaskMemUTF8("fail.terrible.AppleCat");
        var attribute = Marshal.StringToCoTaskMemUTF8(Attribute);
        try
        {
            words[0] = name;
            words[2] = attribute;
            return action((nint)words);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or FormatException)
        {
            ErrorLog.Write(e);
            return false;
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
            Marshal.FreeCoTaskMem(attribute);
        }
    }

    private static void Tell(nint error)
    {
        if (error != 0)
        {
            // A number for the kind, one for the code, and then the text.
            ErrorLog.Write("The keyring can't be used: " + Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(error, 8)));
            g_error_free(error);
        }
    }

    private sealed class Attributes : IDisposable
    {
        private readonly nint _name = Marshal.StringToCoTaskMemUTF8(Attribute);
        private readonly nint _value;

        public Attributes(string value)
        {
            _value = Marshal.StringToCoTaskMemUTF8(value);
            var glib = NativeLibrary.Load(Glib);
            Table = g_hash_table_new(NativeLibrary.GetExport(glib, "g_str_hash"), NativeLibrary.GetExport(glib, "g_str_equal"));
            _ = g_hash_table_insert(Table, _name, _value);
        }

        public nint Table { get; }

        public void Dispose()
        {
            g_hash_table_unref(Table);
            Marshal.FreeCoTaskMem(_name);
            Marshal.FreeCoTaskMem(_value);
        }
    }

    [LibraryImport(Glib)]
    private static partial nint g_hash_table_new(nint hash, nint equal);

    [LibraryImport(Glib)]
    private static partial int g_hash_table_insert(nint table, nint key, nint value);

    [LibraryImport(Glib)]
    private static partial void g_hash_table_unref(nint table);

    [LibraryImport(Glib)]
    private static partial void g_error_free(nint error);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int secret_password_storev_sync(nint schema, nint attributes, string? collection, string label, string password, nint cancellable, ref nint error);

    [LibraryImport(Library)]
    private static partial nint secret_password_lookupv_sync(nint schema, nint attributes, nint cancellable, ref nint error);

    [LibraryImport(Library)]
    private static partial void secret_password_free(nint password);
}
