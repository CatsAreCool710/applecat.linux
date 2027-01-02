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

using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Forms;
using AppleCat.Irc.Net;
using AppleCat.Irc.Protocol;
using AppleCat.Irc.Session;
using AppleCat.Irc.Text;
using AppleCat.Linux;

namespace AppleCat.Terminal;

/// <summary>
/// AppleCat in a terminal. New messages of the open conversation, and what is said about the others,
/// come as plain lines above the one that is typed in. Nothing that was written is changed afterwards.
/// </summary>
internal sealed partial class TerminalApp : ISpeaker, ICalled, IDisposable
{
    /// <summary>How many lines of a conversation that wasn't seen before are shown.</summary>
    private const int FirstLines = 10;

    private const int MostLines = 100;

    /// <summary>What an answer has in it was written right before.</summary>
    private static readonly TimeSpan JustNow = TimeSpan.FromSeconds(10);

    private readonly Loop _loop;
    private readonly Input _input = new();
    private readonly Display _display = new();
    private readonly Paint _paint = Paint.For(Environment.GetEnvironmentVariable);
    private readonly Sight _sight;
    private readonly ScreenReaders _readers;
    private readonly Whereabouts _where;
    private readonly Delivery _delivery;
    private readonly SystemVoice _voice = new();
    private readonly Questions _questions;
    private readonly string _folder;
    private readonly ChatApp _app;
    private readonly StatusWindow _status;
    private readonly TerminalSettings _own;
    private readonly Task<string?> _migration;
    private readonly Opened _opened;
    private readonly Outside _outside;
    private readonly ConnectionWatch _watch;
    private readonly Awake _awake;
    private readonly Queue<CertificateQuestion> _certificates = new();
    private readonly ChannelLists _channelLists;
    private readonly DetachedAway _detached;
    private readonly ExtensionTalk _extensions;
    private readonly LinkTalk _links;
    private bool _wasAttached = true;

    /// <summary>The first and last line of each conversation that were written, to go on from there.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Conversation, WrittenLines> _written = [];

    /// <summary>Lines that were just written, and so needn't be again when they are spoken.</summary>
    private readonly List<(ChatLine Line, long At)> _justWritten = [];

    private readonly List<(string Text, bool Interrupts, ChatLine? About)> _saidMeanwhile = [];

    /// <summary>Lines from between those that were written, which come many at once.</summary>
    private readonly List<ChatLine> _older = [];

    private Rgb? _background;
    private LineLayout _layout;
    private Conversation? _shown;
    private bool _isLoading;
    private KeyKind _lastKey;
    private long _lastKeyAt = Stopwatch.GetTimestamp();
    private bool _isLeaving;

    public TerminalApp(Loop loop, string folder)
    {
        _loop = loop;
        _nick = _guest;
        var seat = new Seat();
        _sight = new(seat);
        _readers = new(_sight.IsOnConsole, seat: seat);
        _where = new(_sight, seat);
        _delivery = new(_readers);
        _folder = folder;
        _questions = new(_display, text => Tell(text), Prompt);
        _opened = Start.Open(folder, this, loop.YieldAsync, hasOwnStatus: true);
        _app = _opened.App;
        _app.Kind = ClientKind.Cli;
        _app.SystemSettings = LinuxSettings.OfTerminal.AddRange(TerminalOptions.All);
        _app.KeepTerminalSettings();
        _own = TerminalSettings.Load(folder);
        _migration = _own.MoveAsync(_app.Preferences, _app.SaveNowAsync);

        _splits = Splits.Load(_own.Splits);
        _status = new(_app);
        _caption = new(_app);
        _layout = NewLayout();
        _outside = new Outside(_app, _delivery, where =>
        {
            // A program can't bring its terminal to the front, but the conversation is there when the user comes.
            if (where is not null)
            {
                _app.Current = where;
            }
        })
        {
            Takes = TakesSound,
        };
        _app.HoldsSound = WhyHeld;
        _outside.Alerted += OnAlerted;
        _outside.Rang += OnRang;
        _watch = new(_app);
        _awake = new(_app);
        _channelLists = new(_app);
        _detached = new(_app);
        _app.IsActive = true;
        _app.Client = this;
        _links = new(_app, question => _questions.AgreesAsync(question, isRisky: true), text => Tell(text), OpenLinkAsync) { IsOverSsh = () => _where.Nearest?.IsOverSsh };
        _extensions = new(_app, (question, label, cancel) => _questions.AnswerAsync(question, label, cancel: cancel), question => _questions.AgreesAsync(question, isRisky: true), text => Tell(text), text => Write(text),
            command => Commands.TypedAsync(_app, Here, command), DoAfterAsync);
        FollowPosition(_app, _status, () => _splits, () => IsFull, () => !IsFull || _marksReading ? _reading : null, () => _display.HasRoom);
        _app.Written = () => _questions.Written;
        _questions.Asking = asking =>
        {
            _app.HasDialog = asking;
            if (!asking)
            {
                _app.LookedAgain();
            }
        };
        _app.MayOpen = () => !_questions.IsAsking && _questions.Written.Trim().Length == 0;
        _app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatApp.Current))
            {
                ShowCurrent();
            }
        };

        // With one channel left, a buffer that was made for several goes away around it. The user is still at that channel.
        _app.Windows.CollectionChanged += (_, _) =>
        {
            if (_hasBegun)
            {
                ShowCurrent();
            }
        };
        _app.PreferencesChanged += () =>
        {
            _layout = NewLayout();
            UseReaders();
            BindKeys();
            UseLayout();
        };
        UseReaders();
        _app.Extensions.Changed += BindKeys;
        _app.WhoisArrived += (network, whois) => Tell(string.Join('\n', network.DescribeWhois(whois)));
        _app.WindowAsked += OnWindowAsked;
        _app.LineAsked += (where, line) => Watch(ShowFromAsync(where, line));
        _app.RawLine += (network, line) => Write($"{network.Title} {(line.IsFromServer ? "received" : "sent")}: {line.Line}", isAnswer: false);
        _app.CertificateAsked += question =>
        {
            _certificates.Enqueue(question);
            _ = AskAboutCertificatesAsync();
        };
        _app.Uploads.Finished += OnUploaded;
        _app.TextWaiting += where =>
        {
            if (_hasBegun && where == Writes)
            {
                TakeWaiting();
            }
        };
        _app.Failed += e => Tell("Something went wrong: " + e.Message, isAnswer: false);
        _app.Announcer.Answered += _unsaid.Add;

        _input.Asking = () => _questions.IsAsking;
        _input.UsesEscape = () => Readline.UsesEscape;
        _input.Key += OnKey;
        _input.Pasted += OnPasted;
        _input.Focused += isActive =>
        {
            _where.Told(isActive);
            LookAround();
        };
        _input.Answered += OnAnswered;
        Readline.Failed += OnFailed;
        loop.Failed += OnFailed;
        loop.Typed += OnTyped;
        loop.Waited += _input.Finish;
        loop.Ticked += OnTick;
        loop.Idle += OnIdle;
    }

    /// <summary>What to start with again after ending, when a backup was restored.</summary>
    public bool StartsAgain { get; private set; }

    /// <summary>Somebody hears what is said, as far as that can be asked.</summary>
    public bool IsHeard => _readers.IsThere;

    /// <param name="networks">The ids of networks that another one was using, in whose place this goes on.</param>
    public async void Begin(Start start, IReadOnlyList<string> networks)
    {
        // There is something to type in at once, and nothing has to be answered first.
        _shown = _status.Window;
        _shown.Lines.CollectionChanged += OnLines;
        _display.Begin(Prompt());
        _hasBegun = true;
        BindKeys();
        UseLayout();
        if (_paint.HasColors)
        {
            Display.Send(Screen.AskBackground);
        }

        Watch(_readers.WatchAsync());
        Watch(_where.WatchAsync());
        if (_opened.Problem is { } problem)
        {
            Tell(problem.Replace("\n\n", ". ", StringComparison.Ordinal));
        }

        var failure = await _migration;
        if (_isLeaving)
        {
            return;
        }

        if (failure is not null)
        {
            Tell("Settings couldn't be saved: " + failure);
        }

        bool HasNoNick() => !_app.Settings.IsSetUp && _app.Networks.All(n => n.Config.Nick.Length == 0);
        var isNew = HasNoNick();
        _app.Take(start.Options);
        var isFirst = HasNoNick();
        FillInNicks();
        _app.Networks.CollectionChanged += (_, _) => FillInNicks();
        Greet();
        await Start.BeginAsync(_app, networks);
        if (MorePages.NewsAfterUpdate(_app) is { } news)
        {
            foreach (var line in NewsLines(news))
            {
                _status.Print(line);
            }
        }

        if (_app.History.Problem is { } trouble)
        {
            Tell("The history can't be used: " + trouble);
        }

        // Before anything is connected to, because that needs the nick.
        var goesOn = start.Wish is not null;
        if (networks.Count == 0 && (isNew || (!goesOn && !_own.WasAskedForReader)))
        {
            await SetUpAsync(isWhole: isFirst, goesOn);
        }

        if (start.Link is { } link)
        {
            await OpenLinkAsync(link);
        }
        else if (goesOn)
        {
            await _app.FollowAsync(start.Options);
        }
    }

    /// <summary>AppleCat was started again while it was running.</summary>
    public void Called(string text, string? token)
    {
        if (!_isLeaving && text.Length > 0)
        {
            _ = StartOptions.FromText(text) is { } wishes ? _app.FollowAsync(wishes, isRunning: true) : OpenLinkAsync(text);
        }
    }

    public bool IsLeaving => _isLeaving;

    public IReadOnlyList<string> Networks => Start.NetworksOf(_app);

    public void GoOnIn(AppKind program) => Watch(ChangeProgramAsync(program));

    private Task<bool> MayLeaveAsync() =>
        Forms.Writing.MayLeaveAsync(_app, question => _questions.AgreesAsync(question, isRisky: true));

    private async Task ChangeProgramAsync(AppKind program)
    {
        if (!_isLeaving && await MayLeaveAsync())
        {
            if (program != AppKind.None)
            {
                _app.WillGoOn();
            }

            await LeaveAsync(program switch
            {
                AppKind.None => "AppleCat was asked to close",
                AppKind.Desktop => "Going on in the desktop version",
                AppKind.Terminal => "Going on in another terminal",
                _ => "Going on in another AppleCat",
            });
        }
    }

    public void SwitchQuiet()
    {
        if (!_isLeaving)
        {
            _app.Quiet.Toggle();
            Tell(_app.Quiet.Text);
        }
    }

    public void Resized()
    {
        if (_display.IsLent)
        {
            return;
        }

        _mouse?.Cancel();
        var hadRoom = _display.HasRoom;
        _display.Resized();
        if (!hadRoom && _display.HasRoom)
        {
            _app.LookedAgain();
        }
    }

    /// <summary>Leaves the terminal as the shell needs it, if that isn't done yet.</summary>
    public void GiveBack() => _display.GiveBack();

    /// <summary>The shell gets the terminal back until it calls us again.</summary>
    public void Pause()
    {
        if (!ShellAbove.IsThere())
        {
            Tell("There is no shell to go back to, so AppleCat goes on. /quit leaves it");
            return;
        }

        if (!_display.IsLent)
        {
            _display.Pause();
        }

        _ = Native.kill(Native.getpid(), Native.SignalStop);
    }

    /// <summary>The shell called us, whether Ctrl+Z stopped us or something else did.</summary>
    public void Resume()
    {
        if (!_display.IsLent)
        {
            _display.Resume();
        }
    }

    /// <summary>Ctrl+C takes away what is there: a question, or what was written.</summary>
    public void Interrupted()
    {
        if (_display.IsLent)
        {
            // It was for the program that has the terminal.
            return;
        }

        FinishChoice();
        if (_input.EndPaste())
        {
            return;
        }

        var wasSearching = _questions.EndSearch();
        if (_questions.IsAsking)
        {
            _questions.Cancel();
        }
        else if (wasSearching || Readline.Text.Length > 0)
        {
            _questions.Message = WrittenText.None;
        }
        else
        {
            Tell("Type /quit to leave AppleCat");
        }
    }

    /// <param name="why">What is said about it.</param>
    public async Task LeaveAsync(string why = "Leaving")
    {
        if (_isLeaving)
        {
            return;
        }

        _isLeaving = true;
        LeavePager();
        _questions.Scripts.End();
        Tell(why);
        _display.Flush();
        KeepDraft();
        KeepSplits();
        try
        {
            // Saying goodbye takes a moment, but a server that doesn't answer isn't waited for.
            await Task.WhenAll(_migration, _own.Saved, _app.DisposeAsync().AsTask()).WaitAsync(TimeSpan.FromSeconds(10));
        }
#pragma warning disable CA1031 // Whatever goes wrong, the user gets the terminal back.
        catch (Exception e)
#pragma warning restore CA1031
        {
            ErrorLog.Write(e);
        }

        _display.End();
        await _outside.Player.FinishAsync();
        _loop.End();
    }

    public void Dispose()
    {
        Readline.Failed -= OnFailed;
        _watch.Dispose();
        _awake.Dispose();
        _outside.Dispose();
        _readers.Dispose();
        _sight.Dispose();
        _where.Dispose();
        _voice.Dispose();
        _questions.Dispose();
    }

    // ---- What is written.

    public void Say(string text, bool interrupts) => Say(text, interrupts, null);

    /// <summary>
    /// What the core says goes on the screen, where a screen reader finds it. A line of the open
    /// conversation is there already, or comes with others in one line.
    /// </summary>
    public void Say(string text, bool interrupts, ChatLine? about)
    {
        if (!_delivery.Hold(text, interrupts, about, isTold => SayNow(text, interrupts, about, isTold)))
        {
            SayNow(text, interrupts, about, isTold: false);
        }
    }

    /// <param name="isTold">The user has heard it as a notification.</param>
    private void SayNow(string text, bool interrupts, ChatLine? about, bool isTold)
    {
        if (isTold && (_isLoading || (IsRead && _readers.HasFenrirHere)))
        {
            // Fenrir would read it here a second time. It is in its own buffer, and in the list of Fenrir.
            return;
        }

        // The list of colors is said with its codes.
        text = FormattedText.Strip(text);
        if (_isLoading)
        {
            // Such as who is in a channel that was just joined. Its lines come first.
            _saidMeanwhile.Add((text, interrupts, about));
            return;
        }

        var isAnswer = _unsaid.Count > 0 && interrupts;
        if (isAnswer)
        {
            _unsaid.RemoveAt(_unsaid.Count - 1);
        }
        else if (_unsaid.Count > 0 && _unsaid[^1] == text)
        {
            // A problem, which can arise on its own.
            _unsaid.RemoveAt(_unsaid.Count - 1);
        }

        if (about is null && !interrupts && TakesTyping(text))
        {
            return;
        }

        // An answer about a line, such as reading it again, is written again too.
        var rest = about is null ? Rest(text)
            : !interrupts && (_shown?.Lines.Contains(about) == true || _group?.Known.Contains(about) == true) ? "" : text;
        if (rest.Length > 0)
        {
            Write(rest, isAnswer, about is not null && ForUser(about));
        }

        _said = text;
        if (!isTold && (!IsFull || _splits.Active.Top is null || interrupts || about is not null && ForUser(about) || !IsRead))
        {
            Speak(text, interrupts);
        }
    }

    /// <summary>Answers and problems that aren't spoken, such as with speech off. They are written all the same.</summary>
    private readonly List<string> _unsaid = [];

    private void WriteUnsaid()
    {
        if (_unsaid.Count == 0 || _isLoading)
        {
            return;
        }

        WriteUnsaid(_unsaid, Rest, (text, isAnswer) => Write(text, isAnswer));
    }

    internal static void WriteUnsaid(List<string> unsaid, Func<string, string> rest, Action<string, bool> write)
    {
        foreach (var text in unsaid.Select(rest).Where(t => t.Length > 0).ToList())
        {
            // Problems can come from elsewhere while speech is off.
            write(text, false);
        }

        unsaid.Clear();
    }

    /// <summary>What of an answer isn't there yet as a line of its own.</summary>
    private string Rest(string text)
    {
        var lines = _justWritten.Where(l => !l.Line.IsChat).Select(l => l.Line).ToList();
        var written = lines.Where(l => l.LaidText is null).Select(l => (Text: l.ShownPlainText + LineLayout.Behind(l), Time: _app.Wording.Time(l))).ToList();
        var rest = Unwritten(AfterTitle(Untimed(text, written), _shown?.Title ?? "", written.Select(l => l.Text)), written.Select(l => l.Text));
        return lines.Find(l => l.LaidText is not null) is { } laid && IsInColumns(rest, _app.Wording.Time(laid), lines.Where(l => l.LaidText is not null).Select(l => l.PlainText)) ? "" : rest;
    }

    /// <summary>What happens in the open window is said with its name, sentence by sentence. Those that a line there has already are left out.</summary>
    internal static string AfterTitle(string text, string title, IEnumerable<string> written)
    {
        if (title.Length == 0 || !text.StartsWith(title + ": ", StringComparison.Ordinal))
        {
            return text;
        }

        var all = text[(title.Length + 2)..].Split(". ");
        var rest = all.Where(s => !written.Any(l => l.Contains(s.TrimEnd('.'), StringComparison.Ordinal))).ToList();
        return rest.Count == 0 ? "" : rest.Count == all.Length ? text : $"{title}: {string.Join(". ", rest)}";
    }

    /// <summary>Nicks that are on the screen in columns are said one after the other, and in another order than the rows have.</summary>
    internal static bool IsInColumns(string text, string time, IEnumerable<string> rows)
    {
        if (time.Length > 0)
        {
            text = text.StartsWith(time + " ", StringComparison.Ordinal) ? text[(time.Length + 1)..]
                : text.EndsWith(", " + time, StringComparison.Ordinal) ? text[..^(time.Length + 2)] : text;
        }

        return rows.SelectMany(r => r.Split(", ")).ToHashSet().IsSupersetOf(text.Split(", "));
    }

    /// <summary>
    /// What of a text isn't on the screen yet, such as how many there are of what was just listed.
    /// When that isn't clear, all of it: twice is better than not at all.
    /// </summary>
    internal static string Unwritten(string text, IEnumerable<string> written)
    {
        var rest = text;
        var rows = written.Where(l => l.Length > 0).Reverse().ToList();
        foreach (var line in rows)
        {
            // A setting is written as "name = value. What it does", and said as "name: value".
            if (line.Contains(text, StringComparison.Ordinal) || line.StartsWith(text.Replace(": ", " = ", StringComparison.Ordinal) + ". ", StringComparison.Ordinal))
            {
                return "";
            }

            // In a list that is read as a whole, each line has a stop after it.
            var its = rest.EndsWith(line, StringComparison.Ordinal) ? line : line + ".";
            if (rest.EndsWith(its, StringComparison.Ordinal))
            {
                rest = rest[..^its.Length].TrimEnd();
            }
        }

        // A list ends with the count on its own line. The answer starts with it, or adds "listed".
        if (rest.Length > 0 && char.IsAsciiDigit(rest[0]))
        {
            var count = rest.Length < text.Length && rest.EndsWith('.') ? rest[..^1] : rest;
            const string Listed = " listed";
            var at = count.IndexOf(Listed, StringComparison.Ordinal);
            var end = at + Listed.Length;
            if (rows.Contains(count) || (at > 0 && (end == count.Length || count[end] == ' ') && rows.Contains(count.Remove(at, Listed.Length))))
            {
                return "";
            }
        }

        // What ends with a colon only says where it was, such as the name of a network.
        return rest.Length == 0 || (rest.Length < text.Length && rest.EndsWith(':')) ? "" : rest.Length < text.Length && rest.EndsWith('.') ? rest[..^1] : text;
    }

    /// <summary>An answer is read with the time of its lines, before or after each. On the screen it has a place of its own.</summary>
    internal static string Untimed(string text, IEnumerable<(string Text, string Time)> written) =>
        written.Where(l => l.Text.Length > 0 && l.Time.Length > 0).Aggregate(text, (all, l) =>
            all.Replace($"{l.Time} {l.Text}", l.Text, StringComparison.Ordinal).Replace($"{l.Text}, {l.Time}", l.Text, StringComparison.Ordinal));

    public void Silence()
    {
        _voice.Silence();
        _readers.Silence();
    }

    /// <summary>The words to read and, below, what the formatting says about them.</summary>
    internal static string ForReading(ChatLine line)
    {
        var text = Wording.Viewed(line).Text;
        if (line.IsChat && !line.IsDeleted && line.Group.IsEmpty)
        {
            Add(line.ShownText, "Formatting");
            if (line.RepliesTo is { IsDeleted: false } reply)
            {
                Add(reply.ShownText, "Reply to " + reply.Sender);
            }
        }

        return text;

        void Add(string words, string title)
        {
            var marked = Wording.DescribeFormatting(words);
            if (marked != AppleCat.Irc.Text.FormattedText.Strip(words))
            {
                text += $"\n\n{title}: {marked}";
            }
        }
    }

    /// <summary>Something to know at once, whatever is on or off.</summary>
    private void Tell(string text, bool isAnswer = true)
    {
        if (_isHushed)
        {
            return;
        }

        Write(text, isAnswer, urgent: !isAnswer);
        Speak(text, interrupts: true);
    }

    private void Write(string text, bool isAnswer = true, bool urgent = false)
    {
        if (_isHushed)
        {
            return;
        }

        if (IsFull)
        {
            Note(text, isAnswer, urgent);
            return;
        }

        foreach (var line in LinesFor(text))
        {
            _display.Add(_layout.Rows(line, Here.Network.Rules, _display.Width));
        }
    }

    /// <summary>
    /// A screen reader reads new rows by itself, as long as it can see them. On another console, or in
    /// another window of a multiplexer, it can't, so there it is told. So is Orca where it leaves them out.
    /// </summary>
    private void Speak(string text, bool interrupts)
    {
        // Before the app is there, nobody can ask.
        var hearing = _app?.Hearing;
        if (_readers.IsSilent)
        {
            hearing?.NotTaken(text, "speech_background_through is set to none, and you are somewhere else");
            return;
        }

        if ((!IsRead || IsLeftOut || (IsFull && _splits.Active.Top is not null && !_readers.IsFenrir)) && _readers.Say(text, interrupts))
        {
            hearing?.TakenBy(_readers.TookLast);
            return;
        }

        if (_readers.UsesVoice(_app is { Preferences.UsesWindowsVoice: true }, isTerminal: true))
        {
            hearing?.TakenBy("The system's voice");
            SpeakAloud(text, interrupts);
        }
        else if (IsRead)
        {
            hearing?.TakenBy("The screen, where your screen reader reads it,");
        }
        else
        {
            hearing?.NotTaken(text, "AppleCat isn't on the screen in front, and it found no screen reader that it can speak through");
        }
    }

    /// <summary>
    /// Orca reads new text of a terminal while the user types. After an arrow or Backspace it takes it for
    /// something else and says nothing. Other screen readers don't ask which key it was.
    /// </summary>
    private bool IsLeftOut => _lastKey == KeyKind.Other && _readers.IsOrca && !_readers.HasFenrirHere;

    /// <summary>What was just written where the user is. A screen reader that reads it by itself would say it twice.</summary>
    private void SpeakWritten(string text)
    {
        if (IsLeftOut || !_readers.IsThere)
        {
            SpeakRead(text);
        }
    }

    /// <summary>Something about what is being typed, which the screen shows in another way.</summary>
    private void SpeakOnly(string text)
    {
        if (!_readers.IsOfDesktop && _readers.IsThere)
        {
            return;
        }

        if (!_readers.Say(text, interrupts: true) && _app.Preferences.UsesWindowsVoice)
        {
            SpeakAloud(text, interrupts: true);
        }
    }

    /// <summary>The user has a screen reader, as far as anyone knows.</summary>
    private bool HasReader => _readers.IsAnyRunning || TerminalOptions.ScreenReader.IsOn(_app.Preferences);

    private bool ReadsOnlyScreen => _readers.ReadsOnlyScreen(TerminalOptions.ScreenReader.IsOn(_app.Preferences));

    /// <summary>A line that was gone to. It isn't new on the screen, so nothing else reads it.</summary>
    private void SpeakRead(string text)
    {
        if (!_readers.Say(text, interrupts: true) && _app.Preferences.UsesWindowsVoice)
        {
            SpeakAloud(text, interrupts: true);
        }
    }

    private void SpeakAloud(string text, bool interrupts)
    {
        // VoiceOver has read it from the screen. And over SSH, the voice would speak to someone else.
        if (_readers.IsSilent || (_readers.HasVoiceOver && !_readers.WantsVoice) || SoundsOverSsh is not null)
        {
            return;
        }

        var p = _app.Preferences;
        _voice.Use(p.Voice, p.VoiceSpeed, p.VoiceVolume, p.VoicePitch);
        _voice.Say(text, interrupts);
    }

    private static bool ForUser(ChatLine line) => line.IsChat && (line.IsMention || line.IsPrivateInChannel || (line.Level & (Levels.Msgs | Levels.DccMsgs)) != Levels.None);

    private void Arrived(Pane pane, string urgent)
    {
        if (pane.Arrived(_app.Clock, urgent) && IsRead && urgent.Length == 0 && _app.Preferences.Speaks)
        {
            Speak(pane.Notice, interrupts: false);
        }
    }

    private void WriteLine(ChatLine line)
    {
        if (_shown is null)
        {
            return;
        }

        if (IsFull)
        {
            // It is drawn with all the others.
            if (!line.IsHistory && !line.IsOwn && line.Kind != LineKind.NewMessages && _splits.Active.Top is not null)
            {
                Arrived(_splits.Active, ForUser(line) ? $"{line.Sender}: {line.ShownPlainText}" : "");
            }

            _justWritten.Add((line, Stopwatch.GetTimestamp()));
            return;
        }

        WriteGathered();
        _display.Add(RowsOf(line));
        _justWritten.Add((line, Stopwatch.GetTimestamp()));
        Follow(line, []);
    }

    // ---- Joins, parts and quits in one line.

    /// <summary>
    /// The line that others can be put in, and those of them that were written. The core changes a line
    /// that is there already, and here only what is new can be written.
    /// </summary>
    private (ChatLine Line, HashSet<ChatLine> Known)? _group;

    /// <summary>What came to a group since then. It is written together, before the next line or after a while.</summary>
    private readonly List<ChatLine> _gathered = [];

    private long _gatheredAt;

    private void Follow(ChatLine line, IEnumerable<ChatLine> known)
    {
        if (_group is { } old)
        {
            old.Line.PropertyChanged -= OnGroupChanged;
        }

        _group = null;
        if (line.Kind == LineKind.Traffic)
        {
            _group = (line, [line, .. line.Group, .. known]);
            line.PropertyChanged += OnGroupChanged;
        }
    }

    private void OnGroupChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_group is not { } group || _isLoading)
        {
            return;
        }

        foreach (var line in group.Line.Group.Where(group.Known.Add))
        {
            if (_gathered.Count == 0)
            {
                _gatheredAt = Stopwatch.GetTimestamp();
            }

            _gathered.Add(line);
        }
    }

    private void WriteGathered()
    {
        if (_gathered.Count == 0)
        {
            return;
        }

        List<ChatLine> all = [.. _gathered];
        _gathered.Clear();
        if (all.Count < 3 || _group is not { } group)
        {
            all.ForEach(l => _display.Add(RowsOf(l)));
        }
        else
        {
            // All of the group, as the others show it.
            _display.Add(RowsOf(group.Line));
        }
    }

    private List<string> RowsOf(ChatLine line) => RowsOf(_shown!, line, _display.Width);

    private List<string> RowsOf(Conversation where, ChatLine line, int width)
    {
        var network = _status.NetworkOf(line) ?? ChatApp.HomeOf(where, line).Network;
        return _layout.Rows(line, network.Rules, width, where == _status.Window ? _status.OriginOf(line) : "", network);
    }

    /// <summary>Mentions and private messages from elsewhere are written even when they aren't spoken.</summary>
    private void OnAlerted(Alert alert)
    {
        if (!alert.IsSeen && !_app.IsAt(alert.Conversation) && alert.Kind is AlertKind.Mention or AlertKind.PrivateMessage
            && !(_app.Preferences.Speaks && _app.Preferences.SpeaksInBackground))
        {
            Write($"{alert.Title}: {alert.Line.ShownPlainText}", isAnswer: false, urgent: true);
        }
    }

    private LineLayout NewLayout()
    {
        var before = Abilities.Now;
        UseLooks();
        WearTheme(before);
        return new(_app.Preferences, _paint, KnownBackground);
    }

    private void OnAnswered(string text)
    {
        _ = _sight.Learn(text) || LearnColors(text);
    }

    // ---- What is shown.

    private void ShowCurrent()
    {
        if (_status.ViewOf(_app.Current) is var next && next == _shown)
        {
            ShowTalk();
        }
        else
        {
            Watch(ShowAsync(next));
        }
    }

    private string Prompt() => PromptFor(Writes) + TypingPart();

    internal static string PromptFor(Conversation? writes)
    {
        var name = Screen.Plain(writes?.Title ?? StatusWindow.Name);
        var network = writes is not null && writes.TalkName != writes.Title ? ", " + Screen.Plain(writes.Network.Title) : "";
        return $"[{Wording.Shorten(name, Math.Max(4, 24 - network.Length))}{network}] ";
    }

    private void KeepDraft()
    {
        FinishChoice();
        _questions.EndSearch();
        if (_shown is { } old)
        {
            KeepDraft(old, _questions.Message);
            TellTyping(TypingState.Done);
        }
    }

    /// <summary>What is kept for each conversation that was open. The core only keeps the text.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Conversation, WrittenText> _drafts = [];

    private void KeepDraft(Conversation where, WrittenText written)
    {
        where.Draft = written.Text;
        _drafts.AddOrUpdate(where, written);
    }

    /// <summary>A text that is from an earlier start can have been pasted then. What came to it since, such as the link of an upload, is known.</summary>
    private WrittenText DraftOf(Conversation where) =>
        _drafts.TryGetValue(where, out var kept) ? kept.Changed(where.Draft) : new(where.Draft, isPasted: true) { IsFromBefore = where.Draft.Length > 0 };

    /// <summary>The user types to another channel of the same buffer. What they were writing goes there then.</summary>
    private void ShowTalk()
    {
        TellTyping(TypingState.Done);
        (_completion, _people) = (null, null);
        TakeWaiting();
        RefreshHistory();
        if (!_questions.IsAsking)
        {
            _display.Prompt(Prompt());
        }
    }

    /// <summary>Something can wait for one of the channels in a buffer, such as the link of an upload. The text itself is kept with the buffer.</summary>
    private void TakeWaiting() => TakeWaiting(Writes, _shown, _questions.Append);

    internal static void TakeWaiting(Conversation? talk, Conversation? shown, Action<string> append)
    {
        if (talk is null)
        {
            return;
        }

        if (talk != shown && talk.Draft is { Length: > 0 } draft)
        {
            append(draft);
            talk.Draft = "";
        }

        if (talk.TakeWaiting() is { Length: > 0 } waiting)
        {
            append(waiting);
        }
    }

    private async Task ShowAsync(Conversation next)
    {
        if (_isLeaving || next == _shown)
        {
            return;
        }

        if (_shown is { } old)
        {
            WriteGathered();
            KeepDraft();
            _notes.GetOrCreateValue(old).ForgetAgain();
            old.Lines.CollectionChanged -= OnLines;
            _before = old;
        }

        _shown = next;
        _reading = null;
        if (IsFull)
        {
            Place(next);
        }

        _marksReading = false;
        _older.Clear();
        (_completion, _people, _page) = (null, null, null);
        _questions.Message = DraftOf(next);
        TakeWaiting();
        RefreshHistory();
        if (!_questions.IsAsking)
        {
            _display.Prompt(Prompt());
        }

        // The number of unread messages is gone by the time they are here.
        next.Lines.CollectionChanged += OnLines;
        _isLoading = true;
        _display.Add(_layout.Heading(SpokenOf(next), _display.Width));
        if (IsFull)
        {
            // The whole screen changes, and this says to what.
            SpeakRead(SpokenOf(next));
        }
        else
        {
            Speak(SpokenOf(next), interrupts: true);
        }

        await LoadedAsync();
        if (_shown == next)
        {
            _isLoading = false;
            WriteNew(next);
            foreach (var (text, interrupts, about) in _saidMeanwhile)
            {
                Say(text, interrupts, about);
            }

            _saidMeanwhile.Clear();
        }
    }

    /// <summary>
    /// Waits for what is kept of a conversation. The history does one thing after the other, so when it
    /// is done with this question, it has given what was asked for before.
    /// </summary>
    private async Task LoadedAsync()
    {
        await _app.History.ReadyAsync();
        await _loop.YieldAsync();
    }

    /// <summary>Writes what the user hasn't seen, or the last lines of a conversation that wasn't open before.</summary>
    private void WriteNew(Conversation where)
    {
        if (IsFull)
        {
            // They are all drawn, and what is said about the newest ones isn't written once more.
            var now = Stopwatch.GetTimestamp();
            _justWritten.AddRange(where.Lines.Reverse().Take(MostLines).TakeWhile(l => _app.Clock.GetUtcNow() - l.Time < JustNow).Select(l => (l, now)));
            return;
        }

        var lines = where.Lines;
        var (first, last) = Written(where);
        var from = last >= 0 ? last + 1
            : where.FirstUnread is { } unread && lines.IndexOf(unread) is >= 0 and var at ? Math.Min(at > 0 && lines[at - 1].IsSeparator ? at - 1 : at, Math.Max(0, lines.Count - FirstLines))
            : Math.Max(0, lines.Count - FirstLines);
        if (lines.Count - from > MostLines)
        {
            Write($"{Wording.Count(lines.Count - from - MostLines, "line", "lines")} before these. /history shows them");
            from = lines.Count - MostLines;
        }

        for (var i = from; i < lines.Count; i++)
        {
            WriteLine(lines[i]);
        }

        if (lines.Count > 0)
        {
            // The line that says "New messages" moves, so it is no place to remember.
            var start = lines.Skip(first >= 0 ? first : from).FirstOrDefault(l => l.Kind != LineKind.NewMessages) ?? lines[^1];
            _written.AddOrUpdate(where, new(start, lines[^1]));
        }
    }

    private sealed record WrittenLines(ChatLine First, ChatLine Last);

    /// <summary>Where the first and last line are that were written, or -1 for none.</summary>
    private (int First, int Last) Written(Conversation where) => !_written.TryGetValue(where, out var seen) ? (-1, -1)
        : where.Lines.IndexOf(seen.Last) is >= 0 and var last ? (Math.Max(0, where.Lines.IndexOf(seen.First)), last) : (-1, -1);

    /// <summary>Goes further back than what was written, and loads more when there is no more here.</summary>
    private async Task WriteEarlierAsync(Conversation where)
    {
        if (IsFull)
        {
            await ScrollPageAsync(-1);
            return;
        }

        const int Most = 50;
        if (_shown != where || Written(where).First > 0 || where == _status.Window || await Commands.LoadOlderAsync(_app, TalkOf(where), says: false) is >= 0)
        {
            var end = Written(where).First;
            if (_shown != where || end <= 0)
            {
                Tell("No older messages");
                return;
            }

            var from = Math.Max(0, end - Most);
            WriteBlock(where.Lines.Skip(from).Take(end - from).ToList());
            _written.AddOrUpdate(where, new(where.Lines[from], _written.TryGetValue(where, out var seen) ? seen.Last : where.Lines[end - 1]));
            Tell(Wording.Count(end - from, "older line", "older lines"));
        }
    }

    /// <summary>Lines can't go above what is there already, so older ones come below, together and in their order.</summary>
    private void WriteBlock(IReadOnlyList<ChatLine> lines)
    {
        Write("Older messages:");
        foreach (var line in lines)
        {
            WriteLine(line);
        }

        Write("End of older messages");
    }

    private void OnLines(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e is { Action: NotifyCollectionChangedAction.Remove, OldItems: [ChatLine removed] } && _shown is { } where)
        {
            if (_written.TryGetValue(where, out var seen) && seen.Last == removed && e.OldStartingIndex > 0)
            {
                // It goes into the line above it.
                var above = where.Lines[e.OldStartingIndex - 1];
                _written.AddOrUpdate(where, new(seen.First == removed ? above : seen.First, above));
                Follow(above, [removed]);
            }

            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Reset && !_isLoading)
        {
            _gathered.Clear();

            // Cleared, and here that means the screen.
            _older.Clear();
            _page = null;
            _notes.Remove(_shown!);
            _display.Wipe();
            return;
        }

        if (_shown is { } shown && e is { Action: NotifyCollectionChangedAction.Add, NewItems.Count: var count })
        {
            StayBelow(shown, e.NewStartingIndex, count);
        }

        if (_isLoading || _shown is not { } here || e is not { Action: NotifyCollectionChangedAction.Add, NewItems: { } added })
        {
            return;
        }

        if (IsFull)
        {
            foreach (ChatLine line in added)
            {
                WriteLine(line);
            }

            return;
        }

        var at = e.NewStartingIndex;
        foreach (ChatLine line in added)
        {
            var (first, last) = Written(here);
            if (at > last)
            {
                WriteLine(line);
                _written.AddOrUpdate(here, new(first >= 0 ? here.Lines[first] : line, line));
            }
            else if (at > first && line.Kind != LineKind.NewMessages)
            {
                // What was missed while the connection was gone, for example.
                _older.Add(line);
            }

            at++;
        }
    }

    /// <summary>Has what the user reached go on from the message below a date, when older ones come in between the two.</summary>
    private void StayBelow(Conversation where, int at, int count)
    {
        ChatLine Stay(ChatLine line) => StayingBelow(where.Lines, line, at, count)!;
        if (_written.TryGetValue(where, out var seen))
        {
            _written.AddOrUpdate(where, seen with { First = Stay(seen.First) });
        }

        if (_page is { } page)
        {
            _page = (Stay(page.First), page.Last);
        }

        _reading = _reading is { } read ? Stay(read) : null;
        foreach (var pane in _splits.All.Where(p => p.Shown == where))
        {
            if (pane.Top is var (top, _) && StayingBelow(where.Lines, top, at, count) is { } newTop && newTop != top)
            {
                pane.Top = (newTop, 0);
            }

            if (StayingBelow(where.Lines, pane.Drawn.Line, at, count) is { } drawn && drawn != pane.Drawn.Line)
            {
                pane.Drawn = (drawn, 0);
            }
        }
    }

    /// <summary>
    /// A date at the top stays there while older lines of its day come in under it. So whoever is at the
    /// date goes on at the message that was below it, and so does whoever is above the first line, which
    /// is null here. Everything else stays where it is.
    /// </summary>
    /// <param name="at">Where lines came in just now, and how many.</param>
    internal static ChatLine? StayingBelow(IList<ChatLine> lines, ChatLine? line, int at, int count) =>
        (line is null || (line.IsSeparator && lines.IndexOf(line) is var place && place >= 0 && place < at)) && lines.Take(at).All(l => l.IsSeparator)
            ? lines.Skip(at + count).FirstOrDefault(l => !l.IsSeparator) ?? line : line;

    private void WriteOlder()
    {
        if (_older.Count > 0 && _shown is { } here)
        {
            WriteBlock([.. _older.Where(l => here.Lines.Contains(l)).OrderBy(here.Lines.IndexOf)]);
        }

        _older.Clear();
    }

    /// <summary>Writes a message with those after it, for a command that goes to one.</summary>
    private async Task ShowFromAsync(Conversation where, ChatLine line)
    {
        where = _status.ViewOf(where);
        await LoadedAsync();
        _older.Clear();
        if (_shown != where)
        {
            return;
        }

        if (IsFull)
        {
            (_reading, _marksReading) = (line, true);
            if (!ReadsOnlyScreen)
            {
                ScrollTo(_splits.Active, line);
                SpeakRead(line.ToString());
                return;
            }
        }

        var at = Math.Max(0, where.Lines.IndexOf(line));
        var rest = where.Lines.Count - at;
        Write($"From {Wording.Moment(line.Time)}:");
        foreach (var one in where.Lines.Skip(at).Take(FirstLines))
        {
            if (IsFull)
            {
                NoteAgain(one);
            }
            else
            {
                WriteLine(one);
            }
        }

        if (rest > FirstLines)
        {
            Write($"{Wording.Count(rest - FirstLines, "line", "lines")} after these");
        }
    }

    private void OnIdle()
    {
        WriteOlder();
        WriteUnsaid();
        if (!_isLeaving && _shown is not null)
        {
            ShowStatus();
        }

        _display.Flush();
    }

    /// <summary>What is written here is on the screen that the user has in front.</summary>
    private bool IsRead => _where.Place == Linux.Place.Here;

    private void UseReaders()
    {
        var p = _app.Preferences;
        _readers.Use(p);
        _voice.Enable(p.UsesWindowsVoice);
        _delivery.Use(p, isTerminal: true);
        _where.How = Enum.Parse<DetectFront>(TerminalOptions.Front.Read(p), ignoreCase: true);
        LookAround();
    }

    public string DescribeNotifications() =>
        _delivery.Describe(_where.Source, [Linux.Place.Here, Linux.Place.Window, Linux.Place.Desktop, .. OperatingSystem.IsMacOS() ? Array.Empty<Place>() : [Linux.Place.Console], Linux.Place.Detached]);

    /// <summary>Over SSH, the sounds would be heard at the other computer. The terminal has its bell, for messages to the user.</summary>
    private bool TakesSound(SoundEvent? sound)
    {
        if (SoundsOverSsh is not { } wanted)
        {
            return false;
        }

        if (wanted == "bell" && IsForBell(sound))
        {
            Display.Send("\a");
        }

        return true;
    }

    private string? WhyHeld(SoundEvent sound) =>
        SoundsOverSsh is { } wanted && (wanted == "off" || !IsForBell(sound)) ? $"you are here over SSH, and ssh_sounds is {wanted}" : null;

    private static bool IsForBell(SoundEvent? sound) => sound is SoundEvent.Mention or SoundEvent.Private;

    /// <summary>What there is for sounds over SSH, or null when they are played as always.</summary>
    private string? SoundsOverSsh => _readers.IsOverSsh && TerminalOptions.SshSounds.Read(_app.Preferences) is var wanted and not "play" ? wanted : null;

    /// <summary>Notifications that the terminal is to make.</summary>
    private void OnRang(Alert alert, NotifyWays ways)
    {
        Display.Send((ways.HasFlag(NotifyWays.Terminal) ? Abilities.Notify(alert.Title, alert.Text, Abilities.Now.Inside, Environment.GetEnvironmentVariable) : "")
            + (ways.HasFlag(NotifyWays.Bell) ? "\a" : ""));
    }

    /// <summary>Tells the core whether the user is here.</summary>
    private void LookAround()
    {
        var place = _where.Place;
        var isActive = place == Linux.Place.Here;
        _delivery.Place = place;
        _readers.IsRemote = _where.Nearest?.IsRemote == true;
        _readers.IsOverSsh = _where.Nearest?.IsOverSsh == true;
        _readers.LookFrom(place, _where.Nearest?.Window ?? 0, _where.Nearest?.Programs);
        _display.IsHeld = place == Linux.Place.Desktop && TerminalOptions.Holds.Read(_app.Preferences) switch
        {
            "on" => true,
            "auto" => _readers.HasFenrirHere,
            _ => false,
        };
        if (_app.IsActive == isActive)
        {
            return;
        }

        _app.IsActive = isActive;
        if (isActive)
        {
            _ = AskAboutCertificatesAsync();
        }
    }

    private async Task LookAgainAsync()
    {
        await _where.TickAsync();
        if (!_isLeaving)
        {
            LookAround();
        }
    }

    /// <summary>Whoever types is here, whatever anything says.</summary>
    private async Task ComeBackAsync()
    {
        _display.IsHeld = false;
        if (!IsRead)
        {
            await _where.TypedAsync();
            LookAround();
        }
    }

    private void OnTick()
    {
        if (_isLeaving)
        {
            return;
        }

        if (_gathered.Count > 0 && Stopwatch.GetElapsedTime(_gatheredAt) > TimeSpan.FromSeconds(5))
        {
            WriteGathered();
        }

        _justWritten.RemoveAll(l => Stopwatch.GetElapsedTime(l.At) > JustNow);
        _app.ListWidth = Math.Max(20, _display.Width - 10);
        _app.Tick();
        _watch.Tick();
        _awake.Tick();
        Watch(_readers.TickAsync());
        Readline.HasLongCodes = HasReader;
        Watch(_sight.TickAsync());
        var attached = _sight.IsAttached;
        if (attached && !_wasAttached)
        {
            Watch(_readers.WatchAsync());
            Watch(_where.WatchAsync());
        }

        _wasAttached = attached;
        _detached.Tick(attached, TerminalOptions.DetachedAway.IsOn(_app.Preferences));
        Watch(LookAgainAsync());
        _outside.Clean();
        if (_typing == TypingState.Active && Stopwatch.GetElapsedTime(_lastKeyAt) > TimeSpan.FromSeconds(5))
        {
            TellTyping(TypingState.Paused);
        }
    }

    internal void OnFailed(Exception e) => Report(e, text => Tell(text, isAnswer: false));

    // ---- Questions from the core.

    private async Task AskAboutCertificatesAsync()
    {
        // Only while the user is here: a question mustn't come out of nowhere.
        while (_app.IsActive && !_isLeaving && _certificates.TryDequeue(out var question))
        {
            var (network, certificate) = question;
            bool IsWanted() => _app.Networks.Contains(network) && !network.IsConnected;
            if (!IsWanted())
            {
                continue;
            }

            // The rest of a message that is being typed is no answer.
            if (!await _questions.Scripts.WaitAsync(() => _questions.IsAsking || _questions.Written.Length > 0,
                () => Tell($"The certificate of {network.Title} needs an answer. It is asked when your line is empty.", isAnswer: false), isOwn: true))
            {
                return;
            }

            if (!IsWanted())
            {
                continue;
            }

            if (network.Config.AcceptedCertificates.Contains(certificate.Fingerprint))
            {
                // Trusted meanwhile, with another network at the same place.
                if (network.State == ConnectionState.Disconnected)
                {
                    await network.ConnectAsync();
                }

                continue;
            }

            if (await _questions.AgreesAsync(
                $"The certificate of {network.Title} can't be trusted: {certificate.Problems}\n"
                + $"Someone could be listening in, or the server made its own certificate. It says it is for {MorePages.InOneLine(certificate.Subject)}.\n"
                + $"SHA-256 fingerprint: {certificate.Fingerprint}\nTrust this certificate from now on?", isRisky: true))
            {
                await network.AcceptCertificateAsync(certificate.Fingerprint);
            }
            else
            {
                Tell("Not trusted");
            }
        }
    }

    private void OnUploaded(Conversation where, string link) => Tell(AddUpload(where, link, _app.Current));

    internal static string AddUpload(Conversation where, string link, Conversation? current)
    {
        Writing.AddTo(where, link);
        return $"{link} is the link, and it is in the message{(where == current ? "" : " for " + where.Title)}";
    }

    private void OnWindowAsked(WindowRequest request, Conversation where, string text)
    {
        switch (request)
        {
            case WindowRequest.Help when OpensHelp && ShowHelp("Commands", new WebField("Commands", HelpPage.Commands(_app), static _ => { }).Text.ReplaceLineEndings("\n").Split('\n'), TellCommands):
                break;
            case WindowRequest.Help:
                TellCommands();
                break;
            case WindowRequest.Search:
                Watch(SearchAsync(where, text));
                break;
            case WindowRequest.ChannelList:
                Watch(ListChannelsAsync(where.Network, text));
                break;
            case WindowRequest.Browse:
                _ = BrowseAsync(text);
                break;
            case WindowRequest.Copy:
                Watch(CopyAsync(text));
                break;
            case WindowRequest.Settings:
                Tell($"Type /set to see and change the settings of {text}");
                break;
            case WindowRequest.View:
                // Everything is text here, that can be gone through by letter as it is.
                if (RecentMessages.At(where, int.Parse(text, CultureInfo.InvariantCulture)) is { } line)
                {
                    Tell(ForReading(line));
                }

                break;
            case WindowRequest.DebugReport:
                Tell(DebugReport.Of(_app, "Terminal"));
                break;
        }
    }
}
