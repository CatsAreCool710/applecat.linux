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
using Tmds.DBus.Protocol;

namespace AppleCat.Tests;

/// <summary>A bus with no desktop and no programs other than those of one test.</summary>
internal sealed class PrivateBus(string folder) : IDisposable
{
    private readonly string _socket = Path.Combine(folder, "bus");
    private Process? _daemon;

    public string Address => "unix:path=" + _socket;

    public async Task StartAsync()
    {
        const string daemon = "/usr/bin/dbus-daemon";
        Assert.SkipUnless(File.Exists(daemon), "No dbus-daemon");
        var config = Path.Combine(folder, "bus.conf");
        File.WriteAllText(config, $"""
            <busconfig>
                <type>session</type>
                <listen>{Address}</listen>
                <policy context="default">
                    <allow own="*"/>
                    <allow send_destination="*"/>
                    <allow receive_sender="*"/>
                </policy>
            </busconfig>
            """);
        _daemon = Process.Start(new ProcessStartInfo(daemon)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            ArgumentList = { "--config-file=" + config, "--nofork", "--print-address=1", "--nopidfile" },
        })!;
        var line = await _daemon.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.StartsWith(Address, line, StringComparison.Ordinal);
    }

    public void Stop()
    {
        if (_daemon is { } daemon)
        {
            _daemon = null;
            using (daemon)
            {
                if (!daemon.HasExited)
                {
                    daemon.Kill();
                    Assert.True(daemon.WaitForExit(5000));
                }
            }

            File.Delete(_socket);
        }
    }

    public void Dispose() => Stop();

    public static async Task WaitAsync(Func<bool> ready)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        while (!ready())
        {
            await Task.Delay(10, limit.Token);
        }
    }

    /// <summary>A pretend screen reader or desktop notification service on this bus alone.</summary>
    public sealed class Service(PrivateBus bus, string name, string title = "Desktop") : IPathMethodHandler, IDisposable
    {
        private readonly DBusConnection _connection = new(bus.Address);

        public string Path => "/" + name.Replace('.', '/');

        public bool HandlesChildPaths => name == "org.freedesktop.login1";

        public string Display { get; set; } = "";

        private uint _next;

        public ConcurrentQueue<string> Heard { get; } = [];
        public ConcurrentQueue<string?> Categories { get; } = [];
        public ConcurrentQueue<uint> Replaced { get; } = [];
        public ConcurrentQueue<uint> Closed { get; } = [];
        public Task? Delay { get; set; }

        public async Task StartAsync()
        {
            await _connection.ConnectAsync();
            _connection.AddMethodHandlers([this]);
            await _connection.RequestNameAsync(name, RequestNameOptions.None);
        }

        public void Dispose() => _connection.Dispose();

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var read = context.Request.GetBodyReader();
            switch (context.Request.MemberAsString)
            {
                case "Get" when HandlesChildPaths:
                    AppleCat.Linux.DesktopCalls.AnswerProperty(context, new()
                    {
                        ["ActiveSession"] = Struct.Create("one", new ObjectPath(Path + "/session/one")),
                        ["Type"] = "tty",
                        ["Display"] = Display,
                    });
                    break;
                case "PresentMessage":
                    Heard.Enqueue(read.ReadString());
                    break;
                case "GetCapabilities":
                    using (var writer = context.CreateReplyWriter("as"))
                    {
                        writer.WriteArray(Array.Empty<string>());
                        context.Reply(writer.CreateMessage());
                    }
                    break;
                case "GetServerInformation":
                    using (var writer = context.CreateReplyWriter("ssss"))
                    {
                        foreach (var part in new[] { title, "applecat", "1", "1" })
                        {
                            writer.WriteString(part);
                        }

                        context.Reply(writer.CreateMessage());
                    }
                    break;
                case "Notify":
                    read.ReadString();
                    var waiting = Delay;
                    Replaced.Enqueue(read.ReadUInt32());
                    read.ReadString();
                    read.ReadString();
                    read.ReadString();
                    read.ReadArrayOfString();
                    var hints = read.ReadDictionaryOfStringToVariantValue();
                    Categories.Enqueue(hints.TryGetValue("category", out var category) ? category.GetString() : null);
                    if (waiting is { } delay)
                    {
                        return new(delay);
                    }

                    using (var writer = context.CreateReplyWriter("u"))
                    {
                        writer.WriteUInt32(++_next);
                        context.Reply(writer.CreateMessage());
                    }
                    break;
                case "CloseNotification":
                    Closed.Enqueue(read.ReadUInt32());
                    break;
            }

            return ValueTask.CompletedTask;
        }

        public void Choose(uint id)
        {
            using var writer = _connection.GetMessageWriter();
            writer.WriteSignalHeader(null, Path, name, "ActionInvoked", "us");
            writer.WriteUInt32(id);
            writer.WriteString("default");
            _connection.TrySendMessage(writer.CreateMessage());
        }

        public void Dismiss()
        {
            using var writer = _connection.GetMessageWriter();
            writer.WriteSignalHeader(null, Path, name, "NotificationClosed", "uu");
            writer.WriteUInt32(1);
            writer.WriteUInt32(2);
            _connection.TrySendMessage(writer.CreateMessage());
        }
    }
}
