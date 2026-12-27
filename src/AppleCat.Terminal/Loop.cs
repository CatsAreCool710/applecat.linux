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

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using AppleCat.Core;

namespace AppleCat.Terminal;

/// <summary>Runs everything on one thread: what is typed, what comes from servers, and the clock.</summary>
internal sealed unsafe class Loop : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback Action, object? State)> _work = new();
    private readonly int _wakeRead;
    private readonly int _wakeWrite;
    private int _isAwake;
    private bool _isEnding;

    public Loop()
    {
        var ends = stackalloc int[2];
        if (Native.pipe(ends) != 0)
        {
            throw new IOException("The system has no more files to give");
        }

        (_wakeRead, _wakeWrite) = (ends[0], ends[1]);
    }

    /// <summary>Something was typed. Null when the terminal is gone.</summary>
    public event Action<byte[]?>? Typed;

    /// <summary>About once a second.</summary>
    public event Action? Ticked;

    /// <summary>Before waiting, when all that came is done.</summary>
    public event Action? Idle;

    /// <summary>A mistake that the program gets over.</summary>
    public event Action<Exception>? Failed;

    /// <summary>When to call <see cref="Waited"/> if nothing is typed before, as a timestamp, or null.</summary>
    public long? WaitsUntil { get; set; }

    public event Action? Waited;

    /// <summary>Lets others have their turn before going on.</summary>
    public Task YieldAsync()
    {
        var done = new TaskCompletionSource();
        Post(static s => ((TaskCompletionSource)s!).SetResult(), done);
        return done.Task;
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        _work.Enqueue((d, state));
        if (Interlocked.Exchange(ref _isAwake, 1) == 0)
        {
            Native.Write(_wakeWrite, [1]);
        }
    }

    public void Post(Action action) => Post(static a => ((Action)a!)(), action);

    public void End() => Post(() => _isEnding = true);

    public void Run()
    {
        SetSynchronizationContext(this);
        var tick = Stopwatch.GetTimestamp();
        var files = stackalloc Native.Watched[2];
        files[0] = new() { File = 0, Wanted = Native.CanRead };
        files[1] = new() { File = _wakeRead, Wanted = Native.CanRead };
        while (!_isEnding)
        {
            Try(() => Idle?.Invoke());
            var wait = 1000 - (int)Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
            if (WaitsUntil is { } until)
            {
                wait = Math.Min(wait, (int)Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), until).TotalMilliseconds + 1);
            }

            files[0].Got = files[1].Got = 0;
            _ = Native.poll(files, 2, Math.Max(0, wait));
            if (files[1].Got != 0)
            {
                _ = Native.Read(_wakeRead);
                Interlocked.Exchange(ref _isAwake, 0);
            }

            // Keys go first, so that a busy channel doesn't hold them up.
            if (files[0].Got != 0)
            {
                WaitsUntil = null;
                var typed = Native.Read(0);
                Try(() => Typed?.Invoke(typed));
                if (typed is null)
                {
                    files[0].File = -1;
                }
            }
            else if (WaitsUntil is { } due && Stopwatch.GetTimestamp() >= due)
            {
                WaitsUntil = null;
                Try(() => Waited?.Invoke());
            }

            for (var count = _work.Count; count > 0 && _work.TryDequeue(out var next); count--)
            {
                Try(() => next.Action(next.State));
            }

            if (!_work.IsEmpty && Interlocked.Exchange(ref _isAwake, 1) == 0)
            {
                Native.Write(_wakeWrite, [1]);
            }

            if (Stopwatch.GetElapsedTime(tick) >= TimeSpan.FromSeconds(1))
            {
                tick = Stopwatch.GetTimestamp();
                Try(() => Ticked?.Invoke());
            }
        }
    }

    private void Try(Action action)
    {
        try
        {
            action();
        }
#pragma warning disable CA1031 // Something small going wrong shouldn't cost the user their conversations.
        catch (Exception e)
#pragma warning restore CA1031
        {
            ErrorLog.Write(e);
            Failed?.Invoke(e);
        }
    }
}
