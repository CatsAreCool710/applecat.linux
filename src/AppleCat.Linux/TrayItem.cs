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
    public TrayItem(string name, string icon, TrayPicture? picture, IReadOnlyList<string> menu)
    {
        (_name, _icon, _picture) = (name, icon, picture);
        Menu = new(menu);
        Menu.Chosen += at => Chosen?.Invoke(at);
    }

    /// <summary>An entry of the menu, counted from 0. A click on the icon is the first.</summary>
    public event Action<int>? Chosen;

    public TrayMenu Menu { get; }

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
            ["Menu"] = new ObjectPath(TrayMenu.MenuPath),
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
                    Chosen?.Invoke(0);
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

/// <summary>The menu of the icon, which the desktop shows. It is always the same.</summary>
internal sealed class TrayMenu(IReadOnlyList<string> titles) : IPathMethodHandler
{
    public const string Interface = "com.canonical.dbusmenu";
    public const string MenuPath = "/MenuBar";

    private const uint Revision = 1;

    private static readonly ReadOnlyMemory<byte> Description = Encoding.UTF8.GetBytes(
        $"""
        <interface name="{Interface}">
          <property name="Version" type="u" access="read"/>
          <property name="TextDirection" type="s" access="read"/>
          <property name="Status" type="s" access="read"/>
          <property name="IconThemePath" type="as" access="read"/>
          <method name="GetLayout"><arg name="parentId" type="i" direction="in"/><arg name="recursionDepth" type="i" direction="in"/><arg name="propertyNames" type="as" direction="in"/><arg name="revision" type="u" direction="out"/><arg name="layout" type="(ia(sv)av)" direction="out"/></method>
          <method name="GetGroupProperties"><arg name="ids" type="ai" direction="in"/><arg name="propertyNames" type="as" direction="in"/><arg name="properties" type="a(ia(sv))" direction="out"/></method>
          <method name="GetProperty"><arg name="id" type="i" direction="in"/><arg name="name" type="s" direction="in"/><arg name="value" type="v" direction="out"/></method>
          <method name="Event"><arg name="id" type="i" direction="in"/><arg name="eventId" type="s" direction="in"/><arg name="data" type="v" direction="in"/><arg name="timestamp" type="u" direction="in"/></method>
          <method name="EventGroup"><arg name="events" type="a(isvu)" direction="in"/><arg name="idErrors" type="ai" direction="out"/></method>
          <method name="AboutToShow"><arg name="id" type="i" direction="in"/><arg name="needUpdate" type="b" direction="out"/></method>
          <method name="AboutToShowGroup"><arg name="ids" type="ai" direction="in"/><arg name="updatesNeeded" type="ai" direction="out"/><arg name="idErrors" type="ai" direction="out"/></method>
        </interface>
        """.Replace("a(sv)", "a{sv}", StringComparison.Ordinal));

    /// <summary>An entry was chosen, counted from 0.</summary>
    public event Action<int>? Chosen;

    public string Path => MenuPath;

    public bool HandlesChildPaths => false;

    /// <summary>What an entry is. The entry 0 is the menu itself, and the others are counted from 1. Null when there is none.</summary>
    internal Dictionary<string, VariantValue>? Entry(int id) => id switch
    {
        0 => new() { ["children-display"] = "submenu" },
        > 0 when id <= titles.Count => new() { ["label"] = titles[id - 1], ["enabled"] = true, ["visible"] = true },
        _ => null,
    };

    /// <summary>Something happened to an entry. Gives whether there is such a one.</summary>
    internal bool Happened(int id, string what)
    {
        if (id < 0 || id > titles.Count)
        {
            return false;
        }

        if (id > 0 && what == "clicked")
        {
            Chosen?.Invoke(id - 1);
        }

        return true;
    }

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        var request = context.Request;
        if (context.IsDBusIntrospectRequest)
        {
            context.ReplyIntrospectXml([Description]);
            return ValueTask.CompletedTask;
        }

        if (context.IsPropertiesInterfaceRequest)
        {
            DesktopCalls.AnswerProperty(context, new()
            {
                ["Version"] = 3u,
                ["TextDirection"] = "ltr",
                ["Status"] = "normal",
                ["IconThemePath"] = VariantValue.Array(Array.Empty<string>()),
            });
            return ValueTask.CompletedTask;
        }

        if (request.InterfaceAsString is not (null or Interface))
        {
            return ValueTask.CompletedTask;
        }

        var reader = request.GetBodyReader();
        switch (request.MemberAsString)
        {
            case "GetLayout":
                WriteLayout(context, reader.ReadInt32(), reader.ReadInt32());
                break;
            case "GetGroupProperties":
                WriteEntries(context, reader.ReadArrayOfInt32());
                break;
            case "GetProperty":
                if (Entry(reader.ReadInt32())?.TryGetValue(reader.ReadString(), out var value) == true)
                {
                    using var writer = context.CreateReplyWriter("v");
                    writer.WriteVariant(value);
                    context.Reply(writer.CreateMessage());
                }
                else
                {
                    context.ReplyError("org.freedesktop.DBus.Error.InvalidArgs", "There is no such entry or property");
                }

                break;
            case "Event":
                if (Happened(reader.ReadInt32(), reader.ReadString()))
                {
                    DesktopCalls.Done(context);
                }
                else
                {
                    context.ReplyError("org.freedesktop.DBus.Error.InvalidArgs", "There is no such entry");
                }

                break;
            case "EventGroup":
                List<int> wrong = [];
                var events = reader.ReadArrayStart(DBusType.Struct);
                while (reader.HasNext(events))
                {
                    reader.AlignStruct();
                    var (id, what) = (reader.ReadInt32(), reader.ReadString());
                    reader.ReadVariantValue();
                    reader.ReadUInt32();
                    if (!Happened(id, what))
                    {
                        wrong.Add(id);
                    }
                }

                Reply(context, "ai", (ref MessageWriter w) => w.WriteArray(wrong));
                break;
            case "AboutToShow":
                Reply(context, "b", (ref MessageWriter w) => w.WriteBool(false));
                break;
            case "AboutToShowGroup":
                Reply(context, "aiai", (ref MessageWriter w) =>
                {
                    w.WriteArray(Array.Empty<int>());
                    w.WriteArray(Array.Empty<int>());
                });
                break;
        }

        return ValueTask.CompletedTask;
    }

    private delegate void Writing(ref MessageWriter writer);

    private static void Reply(MethodContext context, string signature, Writing write)
    {
        var writer = context.CreateReplyWriter(signature);
        try
        {
            write(ref writer);
            context.Reply(writer.CreateMessage());
        }
        finally
        {
            writer.Dispose();
        }
    }

    private void WriteLayout(MethodContext context, int parent, int depth)
    {
        if (Entry(parent) is not { } entry)
        {
            context.ReplyError("org.freedesktop.DBus.Error.InvalidArgs", "There is no such entry");
            return;
        }

        Reply(context, "u(ia{sv}av)", (ref MessageWriter w) =>
        {
            w.WriteUInt32(Revision);
            w.WriteStructureStart();
            w.WriteInt32(parent);
            w.WriteDictionary(entry);
            var children = w.WriteArrayStart(DBusType.Variant);
            for (var id = 1; parent == 0 && depth != 0 && id <= titles.Count; id++)
            {
                w.WriteVariant(Struct.Create(id, new Dict<string, VariantValue>(Entry(id)!), new Array<VariantValue>()));
            }

            w.WriteArrayEnd(children);
        });
    }

    /// <summary>Without any asked for, it is all of them.</summary>
    private void WriteEntries(MethodContext context, int[] ids) => Reply(context, "a(ia{sv})", (ref MessageWriter w) =>
    {
        var all = w.WriteArrayStart(DBusType.Struct);
        foreach (var id in ids.Length > 0 ? ids : Enumerable.Range(0, titles.Count + 1))
        {
            if (Entry(id) is { } entry)
            {
                w.WriteStructureStart();
                w.WriteInt32(id);
                w.WriteDictionary(entry);
            }
        }

        w.WriteArrayEnd(all);
    });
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
