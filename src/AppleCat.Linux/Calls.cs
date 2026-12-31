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
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace AppleCat.Linux;

/// <summary>Which of the programs one is.</summary>
public enum AppKind
{
    /// <summary>One that is older than this question, or newer than what is known here.</summary>
    Unknown,
    Desktop,
    Terminal,

    /// <summary>None at all: the user only wants the one that is running to close.</summary>
    None,
}

/// <summary>What another start can want of the AppleCat that is running.</summary>
public interface ICalled
{
    /// <summary>It is closing already, so others wait for it instead of asking.</summary>
    bool IsLeaving { get; }

    /// <summary>The ids of the networks that are in use, which whoever goes on connects to again.</summary>
    IReadOnlyList<string> Networks { get; }

    /// <summary>AppleCat was started again. The text is a link or a package to open, what the options say, or empty.</summary>
    /// <param name="token">What the desktop gave the one that was started, which allows a window to come to the front.</param>
    void Called(string text, string? token);

    /// <summary>The user wants to go on in another one, so this one says why and closes without asking.</summary>
    void GoOnIn(AppKind program);

    /// <summary>The user turned Do not disturb on or off from the desktop.</summary>
    void SwitchQuiet();
}

/// <summary>What is asked. The user can start any version beside any other, so whatever isn't known is ignored.</summary>
/// <param name="Ask">One of the words in <see cref="Calls"/>.</param>
/// <param name="Text">For opening: a link or a package.</param>
/// <param name="Id">For closing: which one is meant, as it said itself.</param>
/// <param name="Program">For closing: which program goes on.</param>
/// <param name="Token">For opening: what the desktop gave to come to the front with.</param>
internal sealed record Call(string? Ask, string? Text = null, string? Id = null, string? Program = null, string? Token = null);

/// <param name="IsDone">It is done, or for closing: it will be when the other says once more that it goes on.</param>
/// <param name="Networks">For closing: the ids of the networks that are in use.</param>
internal sealed record Answer(bool IsDone, string? Id, string? Program, IReadOnlyList<string>? Networks = null);

/// <summary>
/// How two of them talk over the socket. Before a call there is a number that can't be the length of
/// a text. One from before there were calls takes it for an empty text, which does no harm, and
/// answers with a single 1.
/// </summary>
internal static partial class Calls
{
    public const int Mark = -1;
    public const int Most = 65536;
    public const byte OldYes = 1;
    public const byte GoOn = 2;
    public const string Who = "who";
    public const string Open = "open";
    public const string Close = "close";
    public const string Quiet = "quiet";

    public static string NameOf(AppKind program) => program switch { AppKind.Desktop => "desktop", AppKind.Terminal => "terminal", AppKind.None => "none", _ => "" };

    public static AppKind KindOf(string? name) => name switch { "desktop" => AppKind.Desktop, "terminal" => AppKind.Terminal, "none" => AppKind.None, _ => AppKind.Unknown };

    public static byte[] Frame<T>(T value, JsonTypeInfo<T> type)
    {
        var text = JsonSerializer.SerializeToUtf8Bytes(value, type);
        var all = new byte[8 + text.Length];
        BinaryPrimitives.WriteInt32LittleEndian(all, Mark);
        BinaryPrimitives.WriteInt32LittleEndian(all.AsSpan(4), text.Length);
        text.CopyTo(all, 8);
        return all;
    }

    [JsonSerializable(typeof(Call))]
    [JsonSerializable(typeof(Answer))]
    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    internal sealed partial class Json : JsonSerializerContext;
}
