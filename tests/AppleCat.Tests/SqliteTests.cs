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
using Microsoft.Data.Sqlite;

namespace AppleCat.Tests;

public sealed class SqliteTests
{
    private delegate nint ReadText();

    [Fact]
    public void History_uses_the_SQLite_of_this_package()
    {
#if SYSTEM_SQLITE
        var library = NativeLibrary.Load("libsqlite3.so.0");
#else
        var library = NativeLibrary.Load("e_sqlite3", typeof(SqliteConnection).Assembly, null);
#endif
        try
        {
            string? From(string name) =>
                Marshal.PtrToStringUTF8(Marshal.GetDelegateForFunctionPointer<ReadText>(NativeLibrary.GetExport(library, name))());

            using var db = new SqliteConnection("Data Source=:memory:");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT sqlite_version(), sqlite_source_id()";
            using var answer = command.ExecuteReader();
            Assert.True(answer.Read());
            Assert.Equal(From("sqlite3_libversion"), answer.GetString(0));
            Assert.Equal(From("sqlite3_sourceid"), answer.GetString(1));
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }
}
