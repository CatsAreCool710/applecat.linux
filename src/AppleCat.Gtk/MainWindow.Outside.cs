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
using AppleCat.Forms;
using AppleCat.Linux;

namespace AppleCat.Desktop;

/// <summary>
/// What is seen of AppleCat while its window isn't in front, or isn't there at all: the icon in the tray,
/// the one in a dock or panel, and going on after the window was closed.
/// </summary>
internal sealed partial class MainWindow
{
    private readonly Tray? _tray;
    private readonly LauncherIcon? _icon;

    /// <summary>An alert came that the user hasn't been here for since.</summary>
    private bool _isWanted;

    /// <summary>Started with the session. What takes the screen or asks something waits until the user comes.</summary>
    private TaskCompletionSource? _comes;
    private bool _isSettling;

    private Tray MakeTray() => new(
        "AppleCat", Gtk.IconTheme.GetForDisplay(_window.GetDisplay()).HasIcon(Registration.Id), Icon(),
        () => ComeForward(_tray?.TakeToken()));

    /// <summary>Has the menus of the icons as things are now.</summary>
    private void ShowIconMenus()
    {
        IconEntry[] own = [.. _actions.IconMenu(() => ComeForward(_tray?.TakeToken())).Select(e => new IconEntry(e.Key, e.Entry.Title, e.Entry.Run, e.Entry.IsOn))];
        _icon!.Show(own);
        _tray!.Show(
        [
            new("open", "_Open AppleCat", () => ComeForward(_tray?.TakeToken())), new("line", ""), .. own,
            QuitInTray(() => _ = RunAsync(ExitAsync())),
        ]);
    }

    internal static IconEntry QuitInTray(Action quit) => new("exit", "_Quit", quit);

    /// <summary>The picture of AppleCat, for desktops where it isn't installed.</summary>
    private static TrayPicture? Icon()
    {
        using var file = typeof(MainWindow).Assembly.GetManifestResourceStream("icon.png");
        if (file is null)
        {
            return null;
        }

        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        using var texture = Gdk.Texture.NewFromBytes(GLib.Bytes.New(bytes));
        using var pixels = Gdk.TextureDownloader.New(texture);
        pixels.SetFormat(Gdk.MemoryFormat.A8r8g8b8);
        using var all = pixels.DownloadBytes(out var stride);
        var (width, height) = (texture.GetWidth(), texture.GetHeight());
        return (int)stride == width * 4 ? new(width, height, all.GetRegionSpan<byte>(0, (nuint)(width * 4 * height)).ToArray()) : null;
    }

    /// <summary>Brings the main window to the front, also when it was closed.</summary>
    /// <param name="token">What the desktop gave for that. Without it, some only say that AppleCat is ready.</param>
    private void ComeForward(string? token)
    {
        if (_leaving is null)
        {
            Present(_window, token);
        }
    }

    private static void Present(Gtk.Window window, string? token)
    {
        if (token is { Length: > 0 })
        {
            window.SetStartupId(token);
        }

        window.Present();
    }

    /// <summary>Has the icons show what waits.</summary>
    private void ShowWaiting()
    {
        if (_app.IsActive)
        {
            Want(false);
        }

        var p = _app.Preferences;
        _ = _icon!.ShowAsync(p.ShowsWaitingOnTaskbar ? MorePages.WaitingIn(_app.AllConversations) : 0, _isWanted);
        _tray!.IsWanted = p.KeepsRunning;
        _tray.Alert(_isWanted);
        ShowIconMenus();
    }

    private void Want(bool isOn)
    {
        if (isOn == _isWanted)
        {
            return;
        }

        _isWanted = isOn;
        if (Widgets.IsX(_window.GetDisplay()) && _window.GetSurface() is { } surface)
        {
            gdk_x11_surface_set_urgency_hint(surface.Handle.DangerousGetHandle(), isOn);
        }
    }

    /// <summary>The main window goes, and AppleCat stays. Windows of conversations stay too.</summary>
    private void CloseMain()
    {
        if (_leaving is not null || !_window.Visible)
        {
            return;
        }

        KeepPlace();
        _app.SaveSoon();
        var all = Gtk.Window.GetToplevels();
        foreach (var dialog in Enumerable.Range(0, (int)all.GetNItems()).Select(i => all.GetObject((uint)i)).OfType<Gtk.Window>().Where(w => w.TransientFor == _window).ToList())
        {
            dialog.Close();
        }

        // While the window is still there: some screen readers take it only from one.
        if (_own.Count > 0)
        {
            Say("Main window closed");
        }
        else if (_tray!.IsThere)
        {
            Say("AppleCat is still running, in the system tray");
        }
        else
        {
            // Nothing on the screen would tell that it is there, or how to come back to it.
            const string how = "Start it again to come back to it";
            Say("AppleCat is still running. " + how);
            _outside.Tell("AppleCat is still running", how + ". Quit in the AppleCat menu ends it.");
        }

        _window.Visible = false;
        Activity.Look();
    }

    /// <summary>Shows the window for the first time. Quietly, it is only in the dock or panel, or not at all when AppleCat can go on without it.</summary>
    private void ShowFirst(bool isQuiet)
    {
        if (!isQuiet)
        {
            if (_place.IsFullScreen)
            {
                _window.Fullscreen();
            }

            _window.Present();
            return;
        }

        _comes = new();
        if (_app.Preferences.KeepsRunning)
        {
            return;
        }

        // The desktop only takes it from a window that is there, and may give that the keyboard for a moment.
        _isSettling = true;
        _window.Visible = true;
        _window.Minimize();
        GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, Settling, () =>
        {
            _isSettling = false;
            if (_window.GetIsActive())
            {
                // It didn't minimize it.
                OnFront();
            }

            return false;
        });
    }

    /// <summary>The user came for the first time after a quiet start.</summary>
    private void Welcome()
    {
        if (_comes is { } waiting && !_isSettling)
        {
            _comes = null;
            if (_place.IsFullScreen)
            {
                _window.Fullscreen();
            }

            OpenAgain();
            waiting.SetResult();
        }
    }

    [LibraryImport("libgtk-4.so.1")]
    private static partial void gdk_x11_surface_set_urgency_hint(nint surface, [MarshalAs(UnmanagedType.Bool)] bool isUrgent);
}
