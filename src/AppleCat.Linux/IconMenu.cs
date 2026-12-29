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

/// <summary>An entry of the menu of an icon.</summary>
/// <param name="Key">What it is about. An entry with the same key is the same one, also when its title is another by now.</param>
/// <param name="Title">With an underscore before its access key, and two for one. Empty for a line between others.</param>
/// <param name="IsOn">For something that can be on or off.</param>
public sealed record IconEntry(object Key, string Title, Action? Run = null, bool? IsOn = null);

/// <summary>The menu of an icon in the tray or a dock, which the desktop shows. It asks on any thread.</summary>
internal sealed class IconMenu : IPathMethodHandler
{
    public const string Interface = "com.canonical.dbusmenu";
    public const string MenuPath = "/MenuBar";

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
          <signal name="LayoutUpdated"><arg name="revision" type="u"/><arg name="parent" type="i"/></signal>
        </interface>
        """.Replace("a(sv)", "a{sv}", StringComparison.Ordinal));

    private readonly Dictionary<object, int> _ids = [];
    private volatile Layout _layout = new(1, []);

    /// <summary>What there is, with the number that the desktop knows each by.</summary>
    private sealed record Layout(uint Revision, IReadOnlyList<(int Id, IconEntry Entry)> Entries);

    /// <summary>An entry was chosen.</summary>
    public event Action<IconEntry>? Chosen;

    public string Path => MenuPath;

    public bool HandlesChildPaths => false;

    /// <summary>What is in it from now on. Gives whether that is news, which the desktop has to be told.</summary>
    public bool Show(IReadOnlyList<IconEntry> entries)
    {
        var old = _layout.Entries;
        if (old.Select(o => (o.Entry.Key, o.Entry.Title, o.Entry.IsOn)).SequenceEqual(entries.Select(e => (e.Key, e.Title, e.IsOn))))
        {
            return false;
        }

        // A number is never used for something else, or a click could do what was in that place a moment ago.
        foreach (var gone in _ids.Keys.Except(entries.Select(e => e.Key)).ToList())
        {
            _ids.Remove(gone);
        }

        foreach (var entry in entries)
        {
            if (!_ids.ContainsKey(entry.Key))
            {
                _ids[entry.Key] = ++_lastId;
            }
        }

        _layout = new(_layout.Revision + 1, [.. entries.Select(e => (_ids[e.Key], e))]);
        return true;
    }

    private int _lastId;

    /// <summary>Tells the desktop that there is something new in the menu.</summary>
    public MessageBuffer News(DBusConnection bus)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteSignalHeader(null, MenuPath, Interface, "LayoutUpdated", "ui");
        writer.WriteUInt32(_layout.Revision);
        writer.WriteInt32(0);
        return writer.CreateMessage();
    }

    /// <summary>The numbers of the entries, from the first to the last.</summary>
    internal IReadOnlyList<int> Ids => [.. _layout.Entries.Select(e => e.Id)];

    /// <summary>What an entry is. The entry 0 is the menu itself. Null when there is none.</summary>
    internal Dictionary<string, VariantValue>? Entry(int id)
    {
        if (id == 0)
        {
            return new() { ["children-display"] = "submenu" };
        }

        if (Find(id) is not { } entry)
        {
            return null;
        }

        if (entry.Title.Length == 0)
        {
            return new() { ["type"] = "separator", ["visible"] = true };
        }

        var about = new Dictionary<string, VariantValue> { ["label"] = entry.Title, ["enabled"] = true, ["visible"] = true };
        if (entry.IsOn is { } isOn)
        {
            (about["toggle-type"], about["toggle-state"]) = ("checkmark", isOn ? 1 : 0);
        }

        return about;
    }

    private IconEntry? Find(int id) => _layout.Entries.FirstOrDefault(e => e.Id == id).Entry;

    /// <summary>Something happened to an entry. Gives whether there is such a one.</summary>
    internal bool Happened(int id, string what)
    {
        var entry = Find(id);
        if (entry is not null && what == "clicked")
        {
            Chosen?.Invoke(entry);
        }

        return id == 0 || entry is not null;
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

        var layout = _layout;
        Reply(context, "u(ia{sv}av)", (ref MessageWriter w) =>
        {
            w.WriteUInt32(layout.Revision);
            w.WriteStructureStart();
            w.WriteInt32(parent);
            w.WriteDictionary(entry);
            var children = w.WriteArrayStart(DBusType.Variant);
            foreach (var id in parent == 0 && depth != 0 ? Ids : [])
            {
                if (Entry(id) is { } about)
                {
                    w.WriteVariant(Struct.Create(id, new Dict<string, VariantValue>(about), new Array<VariantValue>()));
                }
            }

            w.WriteArrayEnd(children);
        });
    }

    /// <summary>Without any asked for, it is all of them.</summary>
    private void WriteEntries(MethodContext context, int[] ids) => Reply(context, "a(ia{sv})", (ref MessageWriter w) =>
    {
        var all = w.WriteArrayStart(DBusType.Struct);
        foreach (var id in ids.Length > 0 ? ids : [0, .. Ids])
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
