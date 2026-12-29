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

namespace AppleCat.Desktop;

/// <summary>
/// Shows a <see cref="WebField"/> with WebKitGTK, which screen readers read as they do a page in a browser.
/// It is made when it is first seen, since each page has a process of its own.
/// </summary>
internal sealed class WebPage
{
    private const string Library = "libwebkitgtk-6.0.so.4";

    /// <summary>For all pages. Nothing of them is kept.</summary>
    private static WebKit.NetworkSession? _session;

    private readonly WebField _field;
    private readonly Gtk.Box _box = Widgets.Column(0);
    private WebKit.WebView? _view;
    private Gtk.Widget? _shown;
    private PageLook? _look;
    private bool _isLoaded;

    public WebPage(WebField field)
    {
        _field = field;
        (_box.Hexpand, _box.Vexpand, _box.HeightRequest) = (true, true, 330);
        field.Going += Go;
        _box.OnMap += (_, _) =>
        {
            Make();
            Theme.Now?.PageChanged += Repaint;
            Speaker.Now?.ReaderChanged += UseCaret;
            Repaint();
            UseCaret();
        };
        _box.OnUnmap += (_, _) =>
        {
            Theme.Now?.PageChanged -= Repaint;
            Speaker.Now?.ReaderChanged -= UseCaret;
        };

        // The window is gone, and its process would stay until the memory of this is needed.
        _box.OnUnrealize += (_, _) => End();
    }

    /// <summary>WebKitGTK is installed. Without it, the same is shown as text.</summary>
    public static bool IsThere { get; private set; } = NativeLibrary.TryLoad(Library, out _);

    public Gtk.Widget Widget => _box;

    private static PageLook Look => Theme.Now?.Page ?? new(WindowColors.Light, "", 1);

    public void Focus()
    {
        Make();
        _shown?.GrabFocus();
    }

    private void Make()
    {
        if (_shown is not null)
        {
            return;
        }

        try
        {
            _view = MakeView();
            Show(_view);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or TypeInitializationException or GLib.GException)
        {
            Fail(e.Message);
        }
    }

    private void Show(Gtk.Widget widget)
    {
        (widget.Hexpand, widget.Vexpand) = (true, true);
        _shown = widget.Named(_field.Name);
        _box.Append(widget);
    }

    private WebKit.WebView MakeView()
    {
        WebKit.Module.Initialize();
        _session ??= WebKit.NetworkSession.NewEphemeral();
        var view = WebKit.WebView.NewWithProperties([new("network-session", new GObject.Value(_session))]);
        if (view.GetSettings() is { } settings)
        {
            // A script in a page doesn't run. Those of this class do.
            (settings.EnableJavascriptMarkup, settings.EnablePageCache) = (false, false);

            // It is only text, and drawing it with the graphics card goes wrong with some drivers.
            settings.HardwareAccelerationPolicy = WebKit.HardwareAccelerationPolicy.Never;
        }

        view.OnDecidePolicy += (_, e) => Decide(e.Decision, e.DecisionType);
        view.OnContextMenu += (_, e) =>
        {
            // The usual one also reloads, and saves files.
            e.ContextMenu.RemoveAll();
            WebKit.ContextMenuAction[] all = e.HitTestResult.ContextIsLink()
                ? [WebKit.ContextMenuAction.OpenLink, WebKit.ContextMenuAction.CopyLinkToClipboard, WebKit.ContextMenuAction.Copy, WebKit.ContextMenuAction.SelectAll]
                : [WebKit.ContextMenuAction.Copy, WebKit.ContextMenuAction.SelectAll];
            foreach (var action in all)
            {
                e.ContextMenu.Append(WebKit.ContextMenuItem.NewFromStockAction(action));
            }

            return false;
        };
        view.OnLoadChanged += (_, e) =>
        {
            if (e.LoadEvent == WebKit.LoadEvent.Finished && !_isLoaded)
            {
                _isLoaded = true;
                if (_field.Place.Length > 0)
                {
                    Go();
                }
            }
        };
        view.OnWebProcessTerminated += (_, e) =>
        {
            if (e.Reason != WebKit.WebProcessTerminationReason.TerminatedByApi)
            {
                Fail($"The process of a page ended: {e.Reason}");
            }
        };
        _look = Look;
        Paint(view, _look);
        _isLoaded = false;
        view.LoadHtml(_field.Html(_look), null);
        return view;
    }

    /// <summary>Only the page itself is loaded here. True when it was decided.</summary>
    private bool Decide(WebKit.PolicyDecision decision, WebKit.PolicyDecisionType type)
    {
        if (type == WebKit.PolicyDecisionType.Response || (type == WebKit.PolicyDecisionType.NavigationAction && !_isLoaded))
        {
            return false;
        }

        decision.Ignore();
        if (decision is WebKit.NavigationPolicyDecision navigation && navigation.GetNavigationAction() is { } action
            && action.GetNavigationType() is WebKit.NavigationType.LinkClicked or WebKit.NavigationType.Other)
        {
            var address = action.GetRequest().GetUri();
            Widgets.Later(() => _field.Follow(address));
        }

        return true;
    }

    private void Go()
    {
        if (_isLoaded)
        {
            _ = RunAsync(_field.GoingScript);
        }
    }

    /// <summary>With a screen reader the arrow keys go through the text, letter by letter and line by line. Without one they scroll.</summary>
    private void UseCaret() => _view?.GetSettings()?.EnableCaretBrowsing = Speaker.Now?.HasReader == true;

    private void Repaint()
    {
        if (_view is { } view && Look is var look && look != _look)
        {
            _look = look;
            Paint(view, look);
            _ = RunAsync(WebField.StyleScript(look));
        }
    }

    /// <summary>What is seen before the page is there, and beside it.</summary>
    private static void Paint(WebKit.WebView view, PageLook look)
    {
        var back = look.Colors.Back;
        view.SetBackgroundColor(new Gdk.RGBA { Red = back.R / 255f, Green = back.G / 255f, Blue = back.B / 255f, Alpha = 1 });
    }

    private async Task RunAsync(string script)
    {
        try
        {
            if (_view is { } view)
            {
                await view.EvaluateJavascriptAsync(script);
            }
        }
        catch (GLib.GException e)
        {
            // The page is as it was, and can be read.
            ErrorLog.Write(e);
        }
    }

    /// <summary>It is there, but doesn't work. This page and those after it are text.</summary>
    private void Fail(string reason)
    {
        ErrorLog.Write(new InvalidOperationException("WebKitGTK can't show pages. " + reason));
        IsThere = false;
        var hadFocus = _box.HasFocusWithin();
        End();
        var text = Gtk.TextView.New();
        text.GetBuffer().SetText(_field.Text, -1);
        (text.Editable, text.AcceptsTab, text.WrapMode) = (false, false, Gtk.WrapMode.WordChar);
        text.GetBuffer().GetStartIter(out var start);
        text.GetBuffer().PlaceCursor(start);
        Show(text.Margin(12));
        if (hadFocus)
        {
            text.GrabFocus();
        }
    }

    private void End()
    {
        if (_shown is null)
        {
            return;
        }

        var (view, shown) = (_view, _shown);
        (_view, _shown, _isLoaded) = (null, null, false);
        _box.Remove(shown);
        view?.TerminateWebProcess();
    }
}
