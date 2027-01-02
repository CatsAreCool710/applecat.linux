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
using System.Text;
using AppleCat.Terminal;
using Microsoft.Win32.SafeHandles;

namespace AppleCat.Tests;

/// <summary>Both ends belong to the test. Nothing runs in this terminal.</summary>
public sealed class OutputTests
{
    private delegate int OpenPair(out int master, out int slave, nint name, nint settings, nint size);

    private static (SafeFileHandle Master, SafeFileHandle Slave) Pair()
    {
        var library = NativeLibrary.Load(OperatingSystem.IsMacOS() ? "libSystem.dylib" : "libc.so.6");
        try
        {
            var open = Marshal.GetDelegateForFunctionPointer<OpenPair>(NativeLibrary.GetExport(library, "openpty"));
            Assert.Equal(0, open(out var master, out var slave, 0, 0, 0));
            return (new(master, true), new(slave, true));
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }

    [Fact]
    public async Task A_terminal_that_starts_reading_again_gets_the_rest_in_order()
    {
        var (read, write) = Pair();
        using var master = read;
        using var slave = write;
        using var output = new TerminalOutput((int)slave.DangerousGetHandle());
        using var loop = new Loop(-1, output);
        var sent = Encoding.UTF8.GetBytes(string.Join(" ", Enumerable.Range(1, 100_000)));
        var ending = Encoding.UTF8.GetBytes(" the end");
        output.Send(sent);
        output.Send(ending);
        Assert.True(output.Waiting >= 0);

        var token = TestContext.Current.CancellationToken;
        loop.Idle += loop.End;
        var run = Task.Factory.StartNew(loop.Run, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var received = Task.Factory.StartNew(() =>
        {
            var all = new List<byte>();
            while (all.Count < sent.Length + ending.Length && Native.Read((int)master.DangerousGetHandle()) is { } bytes)
            {
                all.AddRange(bytes);
            }

            return all;
        }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        try
        {
            await Task.WhenAll(run, received).WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally
        {
            loop.End();
            await run.WaitAsync(TimeSpan.FromSeconds(5), token);
            output.Dispose();
            slave.Dispose();
            await received.WaitAsync(TimeSpan.FromSeconds(5), token);
        }

        Assert.Equal(sent.Concat(ending), await received);
    }

    [Fact]
    public async Task A_terminal_that_takes_nothing_still_gets_its_tick_and_can_end()
    {
        var (read, write) = Pair();
        using var master = read;
        using var slave = write;
        using var output = new TerminalOutput((int)slave.DangerousGetHandle());
        using var loop = new Loop(-1, output);
        var ticks = 0;
        var draws = 0;
        var row = Encoding.UTF8.GetBytes(new string('a', 80) + "\n");
        loop.Idle += () => draws++;
        loop.Post(() =>
        {
            for (var i = 0; i < 2000; i++)
            {
                output.Send(row);
            }
        });
        loop.Ticked += () =>
        {
            ticks++;
            loop.End();
        };

        var run = Task.Factory.StartNew(() =>
        {
            loop.Run();
            output.Finish();
        }, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        try
        {
            await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal(1, ticks);
            Assert.Equal(1, draws);
        }
        finally
        {
            master.Dispose();
            loop.End();
            await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
    }
}
