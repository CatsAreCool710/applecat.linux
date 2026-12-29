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

using System.Text;
using Tmds.DBus.Protocol;

namespace AppleCat.Linux;

/// <summary>What the desktop asks about the icon, and tells when it is clicked. Calls come on any thread.</summary>
internal sealed class TrayItem : IPathMethodHandler
{
    public const string Item = "org.kde.StatusNotifierItem";
    public const string ItemPath = "/StatusNotifierItem";

    private static readonly ReadOnlyMemory<byte> Description = Encoding.UTF8.GetBytes(
        $"""
        <interface name="{Item}">
          <property name="Category" type="s" access="read"/>
          <property name="Id" type="s" access="read"/>
          <property name="Title" type="s" access="read"/>
          <property name="Status" type="s" access="read"/>
          <property name="WindowId" type="i" access="read"/>
          <property name="IconName" type="s" access="read"/>
          <property name="IconPixmap" type="a(iiay)" access="read"/>
          <property name="OverlayIconName" type="s" access="read"/>
          <property name="OverlayIconPixmap" type="a(iiay)" access="read"/>
          <property name="AttentionIconName" type="s" access="read"/>
          <property name="AttentionIconPixmap" type="a(iiay)" access="read"/>
          <property name="AttentionMovieName" type="s" access="read"/>
          <property name="ToolTip" type="(sa(iiay)ss)" access="read"/>
          <property name="ItemIsMenu" type="b" access="read"/>
          <property name="Menu" type="o" access="read"/>
          <method name="Activate"><arg name="x" type="i" direction="in"/><arg name="y" type="i" direction="in"/></method>
          <method name="SecondaryActivate"><arg name="x" type="i" direction="in"/><arg name="y" type="i" direction="in"/></method>
          <method name="ContextMenu"><arg name="x" type="i" direction="in"/><arg name="y" type="i" direction="in"/></method>
          <method name="Scroll"><arg name="delta" type="i" direction="in"/><arg name="orientation" type="s" direction="in"/></method>
          <method name="ProvideXdgActivationToken"><arg name="token" type="s" direction="in"/></method>
          <signal name="NewStatus"><arg name="status" type="s"/></signal>
        </interface>
        """);

    private readonly string _name;
    private readonly string _icon;
    private readonly TrayPicture? _picture;
    private volatile bool _isAlert;
    private string? _token;

    /// <param name="icon">Its name in the icon theme, or empty when the picture is needed.</param>
    public TrayItem(string name, string icon, TrayPicture? picture) => (_name, _icon, _picture) = (name, icon, picture);

    /// <summary>The icon was clicked.</summary>
    public event Action? Clicked;

    public string Path => ItemPath;

    public bool HandlesChildPaths => false;

    public string Status => _isAlert ? "NeedsAttention" : "Active";

    /// <summary>Gives whether that is news.</summary>
    public bool Alert(bool isOn)
    {
        var isNew = isOn != _isAlert;
        _isAlert = isOn;
        return isNew;
    }

    public string? TakeToken() => Interlocked.Exchange(ref _token, null);

    /// <summary>All that the desktop can ask about it.</summary>
    internal Dictionary<string, VariantValue> Properties()
    {
        Array<Struct<int, int, Array<byte>>> none = [], pictures = [];
        if (_picture is { } p)
        {
            pictures.Add(Struct.Create(p.Width, p.Height, new Array<byte>(p.Colors)));
        }

        return new()
        {
            ["Category"] = "Communications",
            ["Id"] = "applecat",
            ["Title"] = _name,
            ["Status"] = Status,
            ["WindowId"] = 0,
            ["IconName"] = _icon,
            ["IconPixmap"] = pictures,
            ["OverlayIconName"] = "",
            ["OverlayIconPixmap"] = none,
            ["AttentionIconName"] = _icon,
            ["AttentionIconPixmap"] = pictures,
            ["AttentionMovieName"] = "",
            ["ToolTip"] = Struct.Create(_icon, none, _name, ""),
            ["ItemIsMenu"] = false,
            ["Menu"] = new ObjectPath(IconMenu.MenuPath),
        };
    }

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        var request = context.Request;
        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml([Description]);
        }
        else if (context.IsPropertiesInterfaceRequest)
        {
            DesktopCalls.AnswerProperty(context, Properties());
        }
        else if (request.InterfaceAsString is null or Item)
        {
            switch (request.MemberAsString)
            {
                case "Activate":
                    Clicked?.Invoke();
                    DesktopCalls.Done(context);
                    break;
                case "ProvideXdgActivationToken":
                    Interlocked.Exchange(ref _token, request.GetBodyReader().ReadString());
                    DesktopCalls.Done(context);
                    break;
                case "SecondaryActivate" or "ContextMenu" or "Scroll":
                    // The desktop shows the menu itself, and the rest has no use here.
                    DesktopCalls.Done(context);
                    break;
            }
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>What all that the desktop calls answers in the same way.</summary>
internal static class DesktopCalls
{
    public static void Done(MethodContext context)
    {
        if (!context.NoReplyExpected)
        {
            using var writer = context.CreateReplyWriter(null!);
            context.Reply(writer.CreateMessage());
        }
    }

    /// <summary>Gives one property, or all of them. None can be set.</summary>
    public static void AnswerProperty(MethodContext context, Dictionary<string, VariantValue> all)
    {
        var reader = context.Request.GetBodyReader();
        reader.ReadString();
        switch (context.Request.MemberAsString)
        {
            case "Get" when all.TryGetValue(reader.ReadString(), out var value):
                using (var writer = context.CreateReplyWriter("v"))
                {
                    writer.WriteVariant(value);
                    context.Reply(writer.CreateMessage());
                }

                break;
            case "GetAll":
                using (var writer = context.CreateReplyWriter("a{sv}"))
                {
                    writer.WriteDictionary(all);
                    context.Reply(writer.CreateMessage());
                }

                break;
            default:
                context.ReplyError("org.freedesktop.DBus.Error.InvalidArgs", "There is no such property that can be used so");
                break;
        }
    }
}
