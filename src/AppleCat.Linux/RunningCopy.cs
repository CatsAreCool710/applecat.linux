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
using System.Text;
using System.Text.Json;

namespace AppleCat.Linux;

/// <summary>The AppleCat that has a data folder open, as another one that starts finds it. Nothing here ever ends it by force.</summary>
public sealed class RunningCopy
{
    private readonly string _folder;
    private readonly string? _id;

    private RunningCopy(string folder, AppKind kind, string? id) => (_folder, Kind, _id) = (folder, kind, id);

    public AppKind Kind { get; }

    /// <summary>It is from before it could be asked to close.</summary>
    public bool IsOlder => _id is null;

    /// <summary>That it is running, and where.</summary>
    public string Text => "AppleCat is " + Kind switch
    {
        AppKind.Desktop => "running on the desktop",
        AppKind.Terminal => "running in a terminal",
        _ => "already running",
    };

    /// <summary>What the user has to do themselves about an older one.</summary>
    public static string OlderText => $"It is {(OperatingSystem.IsMacOS() ? "the AppleCat app, or an older version" : "an older version")}, which can't be asked to close. Close it there, and then start this one again.";

    /// <summary>Asks who has the folder. Null when nobody answers.</summary>
    internal static RunningCopy? Find(string folder) => Ask(folder, new(Calls.Who)) switch
    {
        (true, null) => new(folder, AppKind.Unknown, null),
        (_, { Id: { } id } answer) => new(folder, Calls.KindOf(answer.Program), id),
        _ => null,
    };

    /// <summary>Has it open a link or a package, or with an empty text only come to the front. False when it doesn't answer.</summary>
    /// <param name="token">What the desktop gave this start to come to the front with.</param>
    public bool Open(string text, string? token = null)
    {
        if (!IsOlder)
        {
            return Ask(_folder, new(Calls.Open, Text: text, Token: token)).Answer is { IsDone: true };
        }

        // An older one came to the front when it was asked who it is.
        return text.Length == 0 || AskOlder(text);
    }

    /// <summary>Has it turn Do not disturb on or off. False when it doesn't answer, or is too old for that.</summary>
    public bool SwitchQuiet() => !IsOlder && Ask(_folder, new(Calls.Quiet)).Answer is { IsDone: true };

    /// <summary>Has it save, disconnect and close, and takes its place. Only for when the user wants that.</summary>
    /// <param name="program">Which one goes on.</param>
    /// <param name="patience">How long it may take to answer, and then once more to close.</param>
    /// <exception cref="IOException">It didn't close. It was left as it is.</exception>
    public SingleInstance TakeOver(AppKind program, TimeSpan? patience = null)
    {
        if (IsOlder)
        {
            throw new IOException($"{Text} with this data folder. {OlderText}");
        }

        var limit = patience ?? TimeSpan.FromSeconds(20);
        var started = Stopwatch.GetTimestamp();
        var isClosing = false;
        IReadOnlyList<string> networks = [];
        while (true)
        {
            // It can also have ended by itself.
            if (SingleInstance.Take(_folder) is { } ours)
            {
                ours.Networks = networks;
                return ours;
            }

            if (!isClosing && Ask(_folder, new(Calls.Close, Id: _id, Program: Calls.NameOf(program))).Answer is { } answer)
            {
                if (!answer.IsDone)
                {
                    // Nobody has agreed to closing this one.
                    throw new IOException("Another AppleCat has been started with this data folder in the meantime. It was left as it is.");
                }

                (isClosing, started, networks) = (true, Stopwatch.GetTimestamp(), answer.Networks ?? []);
            }

            if (Stopwatch.GetElapsedTime(started) > limit)
            {
                throw new IOException(isClosing
                    ? $"{Text}. It was asked to close, but is still there. Two at once would spoil each other's files, so this one doesn't start. Close the other one, and then try again."
                    : $"{Text}, but doesn't answer. It was left as it is.");
            }

            Thread.Sleep(100);
        }
    }

    /// <summary>Asks something. An older one only says yes.</summary>
    private static (bool IsOlder, Answer? Answer) Ask(string folder, Call call)
    {
        try
        {
            using var socket = Connect(folder);
            if (socket is null)
            {
                return default;
            }

            using var stream = new NetworkStream(socket);
            stream.Write(Calls.Frame(call, Calls.Json.Default.Call));
            var head = new byte[8];
            stream.ReadExactly(head, 0, 1);
            if (head[0] == Calls.OldYes)
            {
                return (true, null);
            }

            stream.ReadExactly(head, 1, 7);
            var length = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
            if (BinaryPrimitives.ReadInt32LittleEndian(head) != Calls.Mark || length is <= 0 or > Calls.Most)
            {
                return default;
            }

            var bytes = new byte[length];
            stream.ReadExactly(bytes);
            var answer = JsonSerializer.Deserialize(bytes, Calls.Json.Default.Answer);
            if (call.Ask == Calls.Close && answer is { IsDone: true })
            {
                stream.WriteByte(Calls.GoOn);
            }

            return (false, answer);
        }
        catch (Exception e) when (e is IOException or SocketException or JsonException)
        {
            return default;
        }
    }

    private bool AskOlder(string text)
    {
        try
        {
            using var socket = Connect(_folder);
            if (socket is null)
            {
                return false;
            }

            using var stream = new NetworkStream(socket);
            var bytes = Encoding.UTF8.GetBytes(text);
            stream.Write([.. BitConverter.GetBytes(bytes.Length), .. bytes]);
            return stream.ReadByte() == Calls.OldYes;
        }
        catch (Exception e) when (e is IOException or SocketException)
        {
            return false;
        }
    }

    private static Socket? Connect(string folder)
    {
        foreach (var path in SingleInstance.SocketsFor(folder).Where(File.Exists))
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 3000, SendTimeout = 3000 };
            try
            {
                socket.Connect(new UnixDomainSocketEndPoint(path));
                return socket;
            }
            catch (Exception e) when (e is SocketException or ArgumentException)
            {
                // Left by one that crashed, or its path is too long.
                socket.Dispose();
            }
        }

        return null;
    }
}
