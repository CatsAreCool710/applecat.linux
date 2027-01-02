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

/// <summary>The system's own voice, through Speech Dispatcher. It speaks only when the user turned it on.</summary>
public sealed partial class SystemVoice : IDisposable
{
    private const string Library = "libspeechd.so.2";

    // How it treats what comes while it speaks: a message waits for those before it.
    private const int Message = 2;

    private const int UsualSpeed = 50;
    private const int UsualVolume = 100;
    private const int UsualPitch = 50;

    private readonly IVoice _driver;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Queue<Request> _waiting = [];
    private bool _ended;
    private bool _missing;
    private bool _enabled;
    private int _stalled;
    private long? _failedAt;
    private Thread? _worker;
    private Request? _busy;
    private Choice _wanted = new("", UsualSpeed, UsualVolume, UsualPitch);

    private sealed record Choice(string Name, int Speed, int Volume, int Pitch);
    private sealed record Request(Choice Choice, string? Text = null, bool Interrupts = false, TaskCompletionSource<IReadOnlyList<string>>? Names = null);

    public SystemVoice() : this(OperatingSystem.IsMacOS() ? new MacVoice() : new Dispatcher(), TimeProvider.System)
    {
    }

    internal SystemVoice(IVoice driver, TimeProvider clock)
    {
        (_driver, _clock) = (driver, clock);
    }

    /// <summary>Queues the sentence. Returns false while the service is unavailable.</summary>
    public bool Say(string text, bool interrupts)
    {
        lock (_gate)
        {
            return Offer(new(_wanted, text, interrupts));
        }
    }

    /// <summary>Turning the fallback voice back on is also a reason to try again.</summary>
    public void Enable(bool enabled)
    {
        lock (_gate)
        {
            if (enabled != _enabled)
            {
                _enabled = enabled;
                _failedAt = null;
            }
        }
    }

    /// <summary>Which voice speaks from now on, and how. A preview always tries right away.</summary>
    public void Use(string name, int speed, int volume, int pitch, bool preview = false)
    {
        lock (_gate)
        {
            var next = new Choice(name, speed, volume, pitch);
            if (preview || next != _wanted)
            {
                _failedAt = null;
                _wanted = next;
            }
        }
    }

    /// <summary>The voices there are, by name. A slow service needn't keep Settings waiting.</summary>
    public async Task<IReadOnlyList<string>> NamesAsync()
    {
        var reply = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = reply.Task.WaitAsync(TimeSpan.FromSeconds(3), _clock);
        lock (_gate)
        {
            if (!Offer(new(_wanted, Names: reply)))
            {
                reply.TrySetResult([]);
            }
        }

        try
        {
            return await answer;
        }
        catch (TimeoutException)
        {
            reply.TrySetResult([]);
            return [];
        }
    }

    public void Silence()
    {
        lock (_gate)
        {
            if (_worker is not null)
            {
                Offer(new(_wanted, Interrupts: true));
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _ended = true;
            Empty();
            Monitor.PulseAll(_gate);
        }
    }

    private bool Offer(Request request)
    {
        if (_ended || _missing || _stalled >= 2 || (_failedAt is { } at && _clock.GetElapsedTime(at) < TimeSpan.FromSeconds(30)))
        {
            return false;
        }

        if (request.Interrupts)
        {
            for (var left = _waiting.Count; left > 0; left--)
            {
                var pending = _waiting.Dequeue();
                if (pending.Names is not null)
                {
                    _waiting.Enqueue(pending);
                }
            }
        }

        if (_waiting.Count >= 100)
        {
            return false;
        }

        _waiting.Enqueue(request);
        if (_worker is null)
        {
            _worker = new Thread(Run) { IsBackground = true, Name = "Fallback voice" };
            _worker.Start();
        }

        Monitor.PulseAll(_gate);
        return true;
    }

    private void Empty()
    {
        while (_waiting.TryDequeue(out var pending))
        {
            pending.Names?.TrySetResult([]);
        }
    }

    // Never close a connection while the library is still using it. A stuck thread
    // can finish on its own, without taking any more sentences from the queue.
    private void Failed(object? request)
    {
        lock (_gate)
        {
            if (_busy is null || !ReferenceEquals(request, _busy))
            {
                return;
            }

            _failedAt = _clock.GetTimestamp();
            _busy.Names?.TrySetResult([]);
            _busy = null;
            _stalled++;
            _worker = null;
            Empty();
        }
    }

    private bool IsCurrent()
    {
        lock (_gate)
        {
            return !_ended && _worker == Thread.CurrentThread;
        }
    }

    private void Run()
    {
        nint connection = 0;
        Choice? usingVoice = null;
        try
        {
            while (true)
            {
                Request request;
                lock (_gate)
                {
                    while (!_ended && Thread.CurrentThread == _worker && _waiting.Count == 0)
                    {
                        Monitor.Wait(_gate);
                    }

                    if (_ended || Thread.CurrentThread != _worker)
                    {
                        return;
                    }

                    _busy = request = _waiting.Dequeue();
                }

                using var timeout = _clock.CreateTimer(Failed, request, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
                try
                {
                    if (request is { Text: null, Names: null })
                    {
                        if (connection != 0)
                        {
                            _driver.Cancel(connection);
                        }

                        continue;
                    }

                    if (request.Choice != usingVoice)
                    {
                        Close();
                    }

                    usingVoice = request.Choice;

                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        if (!IsCurrent())
                        {
                            return;
                        }

                        if (connection == 0)
                        {
                            connection = _driver.Open(usingVoice.Name, usingVoice.Speed, usingVoice.Volume, usingVoice.Pitch);
                            if (connection == 0)
                            {
                                break;
                            }

                            if (!IsCurrent())
                            {
                                return;
                            }
                        }

                        if (request.Names is { } names)
                        {
                            names.TrySetResult(_driver.Names(connection));
                            break;
                        }

                        if (request.Interrupts)
                        {
                            _driver.Cancel(connection);
                            if (!IsCurrent())
                            {
                                return;
                            }
                        }

                        if (_driver.Say(connection, request.Text!))
                        {
                            break;
                        }

                        // The service may have restarted. Try the same sentence again once.
                        Close();
                    }

                    if (connection == 0)
                    {
                        Failed(request);
                    }
                }
                catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
                {
                    ErrorLog.Write(e);
                    lock (_gate)
                    {
                        _missing = true;
                        Failed(request);
                    }
                }
                finally
                {
                    lock (_gate)
                    {
                        if (Thread.CurrentThread == _worker)
                        {
                            _busy = null;
                        }
                    }
                }
            }
        }
        finally
        {
            Close();
            lock (_gate)
            {
                if (Thread.CurrentThread != _worker)
                {
                    _stalled--;
                }
            }
        }

        void Close()
        {
            if (connection != 0)
            {
                var old = connection;
                connection = 0;
                try
                {
                    _driver.Close(old);
                }
                catch (EntryPointNotFoundException error)
                {
                    ErrorLog.Write(error);
                }
            }
        }
    }

    internal interface IVoice
    {
        nint Open(string name, int speed, int volume, int pitch);
        bool Say(nint connection, string text);
        void Cancel(nint connection);
        IReadOnlyList<string> Names(nint connection);
        void Close(nint connection);
    }

    private sealed class Dispatcher : IVoice
    {
        public nint Open(string name, int speed, int volume, int pitch)
        {
            // It starts the service when that isn't running.
            var connection = spd_open("AppleCat", "main", null, 1);
            if (connection == 0)
            {
                return 0;
            }

            if (name.Length > 0)
            {
                _ = spd_set_synthesis_voice(connection, name);
            }

            // It counts from -100 to 100.
            if (speed != UsualSpeed)
            {
                _ = spd_set_voice_rate(connection, (speed * 2) - 100);
            }

            if (volume != UsualVolume)
            {
                _ = spd_set_volume(connection, (volume * 2) - 100);
            }

            if (pitch != UsualPitch)
            {
                _ = spd_set_voice_pitch(connection, (pitch * 2) - 100);
            }

            return connection;
        }

        public bool Say(nint connection, string text) => spd_say(connection, Message, text) >= 0;
        public void Cancel(nint connection) => _ = spd_cancel(connection);
        public void Close(nint connection) => spd_close(connection);

        public IReadOnlyList<string> Names(nint connection)
        {
            if (spd_list_synthesis_voices(connection) is var list && list == 0)
            {
                return [];
            }

            var names = new List<string>();
            for (var at = 0; Marshal.ReadIntPtr(list, at * nint.Size) is var voice && voice != 0; at++)
            {
                if (Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(voice)) is { Length: > 0 } name)
                {
                    names.Add(name);
                }
            }

            free_spd_voices(list);
            return [.. names.Distinct(StringComparer.OrdinalIgnoreCase)];
        }
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint spd_open(string client, string connection, string? user, int mode);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int spd_say(nint connection, int priority, string text);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int spd_set_synthesis_voice(nint connection, string name);

    [LibraryImport(Library)]
    private static partial int spd_set_voice_rate(nint connection, int rate);

    [LibraryImport(Library)]
    private static partial int spd_set_voice_pitch(nint connection, int pitch);

    [LibraryImport(Library)]
    private static partial int spd_set_volume(nint connection, int volume);

    [LibraryImport(Library)]
    private static partial nint spd_list_synthesis_voices(nint connection);

    [LibraryImport(Library)]
    private static partial void free_spd_voices(nint voices);

    [LibraryImport(Library)]
    private static partial int spd_cancel(nint connection);

    [LibraryImport(Library)]
    private static partial void spd_close(nint connection);
}
