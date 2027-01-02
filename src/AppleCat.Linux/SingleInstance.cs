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

using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AppleCat.Core;

namespace AppleCat.Linux;

/// <summary>
/// One AppleCat for each data folder, in a window or in a terminal. A second one can hand over what it was
/// asked to open, or go on in place of the first. The lock goes away by itself, however the program ends.
/// </summary>
public sealed partial class SingleInstance : IDisposable
{
    private readonly FileStream _lock;
    private readonly IReadOnlyList<string> _sockets;
    private readonly string _cache;
    private readonly string _id = Guid.NewGuid().ToString("N");
    private readonly CancellationTokenSource _end = new();
    private readonly Lock _closing = new();
    private Socket? _listener;
    private bool _isDisposed;

    private SingleInstance(FileStream file, IReadOnlyList<string> sockets, string cache) => (_lock, _sockets, _cache) = (file, sockets, cache);

    /// <summary>The ids of the networks that the one before us was using, when we go on in its place.</summary>
    public IReadOnlyList<string> Networks { get; internal set; } = [];

    /// <summary>
    /// Takes the data folder, or finds the one that has it. One that is just ending doesn't answer, so
    /// that is waited for: two at once would spoil each other's files.
    /// </summary>
    /// <param name="other">The one that is running, when this gives null.</param>
    /// <param name="waits">Called once when it takes a while.</param>
    /// <exception cref="IOException">Another one has the folder and doesn't answer.</exception>
    public static SingleInstance? Start(string folder, out RunningCopy? other, TimeSpan? patience = null, Action? waits = null)
    {
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            other = null;
            if (Take(folder) is { } ours)
            {
                return ours;
            }

            if ((other = RunningCopy.Find(folder)) is not null)
            {
                return null;
            }

            // The lock is exclusive, but its length tells us if every socket failed.
            if (new FileInfo(Path.Combine(folder, "lock")) is { Exists: true, Length: 1 })
            {
                throw new IOException("AppleCat is already running, but couldn't open a socket for another copy. Close it before starting again.");
            }

            if (Stopwatch.GetElapsedTime(started) > (patience ?? TimeSpan.FromSeconds(20)))
            {
                throw new IOException("AppleCat is already running with this data folder, but doesn't answer. It was left as it is. If it is suspended in a terminal, type fg there.");
            }

            waits?.Invoke();
            waits = null;
            Thread.Sleep(200);
        }
    }

    /// <summary>Takes the data folder, or gives null when another one has it.</summary>
    internal static SingleInstance? Take(string folder, IReadOnlyList<string>? candidates = null, string? cache = null)
    {
        var file = Path.Combine(folder, "lock");
        FileStream held;
        try
        {
            held = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) when (File.Exists(file))
        {
            return null;
        }

        try
        {
            held.SetLength(0);
            cache ??= Cache;
            return new(held, candidates ?? SocketsFor(folder, cache), cache);
        }
        catch
        {
            held.Dispose();
            throw;
        }
    }

    /// <summary>Lets the next one wait for us to end, instead of asking us.</summary>
    public void StopListening() => _end.Cancel();

    /// <summary>Takes calls from others that start, for as long as this one runs.</summary>
    /// <param name="program">Which of the programs this is.</param>
    public async Task ListenAsync(AppKind program, ICalled called)
    {
        ArgumentNullException.ThrowIfNull(called);
        try
        {
            if (Listen() is not { } listener)
            {
                return;
            }

            while (true)
            {
                using var other = await listener.AcceptAsync(_end.Token);
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
                    limit.CancelAfter(TimeSpan.FromSeconds(3));
                    using var stream = new NetworkStream(other);
                    await AnswerAsync(stream, program, called, limit.Token);
                }
                catch (Exception e) when (e is IOException or SocketException or JsonException || (e is OperationCanceledException && !_end.IsCancellationRequested))
                {
                    // Whoever called said nothing, or nothing that makes sense, or went away.
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException || (e is SocketException && _end.IsCancellationRequested))
        {
            // Closing.
        }
        catch (Exception e) when (e is IOException or SocketException or UnauthorizedAccessException or ArgumentException)
        {
            // It runs well without. Only a second start can't ask anything.
            ErrorLog.Write(e);
        }
        finally
        {
            CloseListener();
        }
    }

    private Socket? Listen()
    {
        lock (_closing)
        {
            if (_isDisposed)
            {
                return null;
            }

            var paths = _sockets.Where(p => Encoding.UTF8.GetByteCount(p) <= LongestSocket).ToList();
            foreach (var path in paths)
            {
                try
                {
                    if (Path.GetDirectoryName(path) == _cache)
                    {
                        Linux.Start.Make(_cache);
                    }

                    // One left by a crash. We have the lock, so it is nobody's.
                    File.Delete(path);
                    _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    _listener.Bind(new UnixDomainSocketEndPoint(path));
                    File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    _listener.Listen(4);
                    return _listener;
                }
                catch (Exception e) when (e is IOException or SocketException or UnauthorizedAccessException or ArgumentException)
                {
                    CloseListener();
                    if (path == paths[^1])
                    {
                        ErrorLog.Write(e);
                    }
                }
            }

            _lock.SetLength(1);
            return null;
        }
    }

    /// <summary>
    /// .NET deletes the file of a socket along with it. That has to be over before the next one can have its
    /// own there, also when the listening ends on another thread at the same time.
    /// </summary>
    private void CloseListener()
    {
        lock (_closing)
        {
            _listener?.Dispose();
            _listener = null;
        }
    }

    /// <summary>
    /// Does what one call asks. The answer always goes first: when it can't be given, whoever asked has
    /// gone, such as while this program was suspended, and then nothing happens.
    /// </summary>
    private async Task AnswerAsync(NetworkStream stream, AppKind program, ICalled called, CancellationToken cancel)
    {
        var head = new byte[4];
        await stream.ReadExactlyAsync(head, cancel);
        var length = BinaryPrimitives.ReadInt32LittleEndian(head);
        if (called.IsLeaving)
        {
            // Without an answer, it waits until we are gone.
            return;
        }

        if (length >= 0)
        {
            // From an older one, which only knows texts.
            var text = new byte[Math.Min(length, Calls.Most)];
            await stream.ReadExactlyAsync(text, cancel);
            await stream.WriteAsync(new[] { Calls.OldYes }, cancel);
            called.Called(Encoding.UTF8.GetString(text), null);
            return;
        }

        if (length != Calls.Mark)
        {
            return;
        }

        await stream.ReadExactlyAsync(head, cancel);
        length = BinaryPrimitives.ReadInt32LittleEndian(head);
        if (length is <= 0 or > Calls.Most)
        {
            return;
        }

        var bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, cancel);
        var call = JsonSerializer.Deserialize(bytes, Calls.Json.Default.Call);
        Task Answer(bool isDone, IReadOnlyList<string>? networks = null) => stream.WriteAsync(Calls.Frame(new Answer(isDone, _id, Calls.NameOf(program), networks), Calls.Json.Default.Answer), cancel).AsTask();
        switch (call)
        {
            case { Ask: Calls.Who }:
                await Answer(true);
                break;
            case { Ask: Calls.Open, Text: { } text, Token: var token }:
                await Answer(true);
                called.Called(text, token);
                break;
            case { Ask: Calls.Quiet }:
                await Answer(true);
                called.SwitchQuiet();
                break;
            case { Ask: Calls.Close, Id: { } id } when id == _id:
                await Answer(true, called.Networks);

                // It says once more that it goes on. Until then it could have given up.
                await stream.ReadExactlyAsync(head.AsMemory(0, 1), cancel);
                if (head[0] == Calls.GoOn)
                {
                    called.GoOnIn(Calls.KindOf(call.Program));
                }

                break;
            default:
                await Answer(false);
                break;
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            // By now the socket can be another's.
            return;
        }

        _isDisposed = true;
        _end.Cancel();
        CloseListener();

        _lock.Dispose();
        _end.Dispose();
    }

    /// <summary>The path of a socket needs a zero at its end, in 108 bytes on Linux and 104 on a Mac.</summary>
    private static readonly int LongestSocket = OperatingSystem.IsMacOS() ? 103 : 107;

    private static string Cache => OperatingSystem.IsMacOS() ? MacSystem.Cache : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");

    /// <summary>
    /// Where the socket is, and after that where else one can be: over SSH or after su, a program may not
    /// be told the folder for what lasts as long as the session. Paths of sockets have to be short, so the
    /// data folder is only in it as a number. That is made from where the folder really is, as it can be
    /// reached through a symbolic link too. An older version made it from the path that it was given.
    /// The app for the Mac makes the same name of the folder, and has its socket in the folder for temporary files.
    /// </summary>
    internal static IReadOnlyList<string> SocketsFor(string folder, string? cache = null, bool? isMac = null)
    {
        static string NameFor(string path) => "applecat-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)), 0, 8);

        string[] names = [NameFor(RealPath(folder)), NameFor(Path.GetFullPath(folder))];
        string?[] places = [Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"), folder, SessionBus.UsualFolder];
        // A shorter link to the same folder has to find the socket in the cache too. Keep the longer
        // paths last so we can still reach an earlier version there. A Mac has no folder for the session, so the
        // cache is first there: through a link, the way to the data folder can be too long.
        cache ??= Cache;
        var folders = (isMac ?? OperatingSystem.IsMacOS() ? places.Append(Path.GetTempPath()).Where(Directory.Exists).Prepend(cache) : places.Where(Directory.Exists).Append(cache)).Where(p => Path.IsPathFullyQualified(p!));
        return [.. names.SelectMany(name => folders.Select(p => Path.Combine(p!, name))).Distinct()
            .OrderBy(path => Encoding.UTF8.GetByteCount(path) > 100)];
    }

    /// <summary>The path without symbolic links in any part of it, or as it was given when that can't be told.</summary>
    private static string RealPath(string folder)
    {
        var found = realpath(folder, 0);
        var path = Marshal.PtrToStringUTF8(found);
        unsafe
        {
            NativeMemory.Free((void*)found);
        }

        return path ?? Path.GetFullPath(folder);
    }

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint realpath(string path, nint into);
}
