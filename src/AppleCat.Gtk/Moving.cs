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

using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>Pictures with several frames, where they are on the screen.</summary>
internal static class Moving
{
    public static MovingPictures<Gdk.Texture> All { get; } = new(
        static file => Pictures.ReadPoints(file, int.MaxValue, PicturePages.MostPixels),
        Pictures.Of,
        static (time, action) => GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, (uint)Math.Max(1, time.TotalMilliseconds), () =>
        {
            action();
            return false;
        }),
        static () => IsStill);

    /// <summary>The desktop is set to show no animations.</summary>
    public static bool IsStill => Gtk.Settings.GetDefault() is { } settings
        && (!settings.GtkEnableAnimations || (Gtk.Functions.GetMinorVersion() >= 22 && settings.GtkInterfaceReducedMotion == Gtk.ReducedMotion.Reduce));
}

/// <summary>A widget whose picture can move while it is on the screen. It can have another one later.</summary>
internal sealed class MovingPlace
{
    private readonly Gtk.Widget _widget;
    private MovingPictures<Gdk.Texture>.Viewer? _viewer;
    private bool _isPointedAt;

    public MovingPlace(Gtk.Widget widget)
    {
        _widget = widget;
        widget.OnMap += (_, _) => _viewer?.IsSeen = true;
        widget.OnUnmap += (_, _) => _viewer?.IsSeen = false;
        var mouse = Gtk.EventControllerMotion.New();
        mouse.OnEnter += (_, _) => Point(true);
        mouse.OnLeave += (_, _) => Point(false);
        widget.AddController(mouse);
    }

    /// <summary>The message that it is in is selected.</summary>
    public bool IsSelected
    {
        get;
        set
        {
            field = value;
            _viewer?.IsSelected = value;
        }
    }

    /// <summary>The switch beside it is on.</summary>
    public void Switch(bool isOn) => _viewer?.IsSwitchedOn = isOn;

    /// <summary>Has nothing that moves any more. This comes before its next picture.</summary>
    public void Stop()
    {
        _viewer?.IsSeen = false;
        _viewer = null;
    }

    /// <param name="show">Shows a frame, or for null the picture that was there at first.</param>
    /// <param name="hasSwitch">A switch beside it decides when it moves.</param>
    public void Show(ReadOnlyMemory<byte> file, Action<Gdk.Texture?> show, bool hasSwitch = false)
    {
        Stop();
        if (Moving.All.Let(file, show, hasSwitch) is { } viewer)
        {
            (viewer.IsPointedAt, viewer.IsSelected) = (_isPointedAt, IsSelected);
            _viewer = viewer;
            viewer.IsSeen = _widget.GetMapped();
        }
    }

    private void Point(bool isIn)
    {
        _isPointedAt = isIn;
        _viewer?.IsPointedAt = isIn;
    }
}
