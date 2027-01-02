# With a screen reader

This page is about what AppleCat does with your screen reader. `/help screenreaders` has the settings and commands to look at first, in AppleCat itself.

## What it leaves out

`/set screen_reader on` leaves out what would be read each time it changes: the status bar, and the lists of nicks and buffers at the sides. The first start asks for this, and `/setup` asks again. Commands and keys say the same things when you want them:

- **Alt+S,** or `/status`, says where you are, how you are connected and what is unread.
- **Alt+T** says the topic, and `/topic` who set it too.
- **Alt+N,** or `/names`, says who is in the channel.
- `/buffer` lists your buffers.

Each can be turned on again by itself: `/set status_bar on`, `/buffer nicks on` and `/buffer buffers on`.

The top line of the screen stays, with the topic or who a private chat is with. `/set topic_bar off` takes it away, and [How it looks](look) says what else can be in it.

Who is typing comes at the beginning of the line you type in. While you write something, that line stays as it is. `/set typing_place top` puts it in the top line instead.

## Who says what

<!-- linux -->
- **What comes on the screen** is read by your screen reader, on a text console and in a terminal window. AppleCat leaves that to it, so nothing is said twice.
- **While AppleCat isn't on the screen,** it hands your screen reader what there is to say. That is so on another console, on the desktop while AppleCat runs on a console, and in another window of tmux or GNU Screen.
<!-- /linux -->

<!-- mac
- **What comes on the screen** is read by VoiceOver, as in any terminal. AppleCat leaves that to it, so nothing is said twice.
- **While you are somewhere else,** messages for you are notifications, which VoiceOver reads. The fallback voice can speak the rest.
-->

What you hear in the second case is up to the settings for the background, such as only mentions and private messages. [Speech, sounds and notifications](speech-sounds) has them.

<!-- linux -->
## Which screen readers

- **Fenrir,** in its newer version that is written in Go
- **Orca,** version 49 or later
- **Cthulhu**

If more than one is running, the one that you hear right now speaks: Fenrir on a text console, and on the desktop that of the desktop. `/set speech_through` chooses one of them, with `auto`, `orca`, `cthulhu`, `fenrir` or `none`. If AppleCat doesn't find Fenrir, `/set fenrir_socket` takes the path of its socket.

What Orca and Cthulhu get this way goes to the braille display too.

If something reads badly with yours, that is a bug. [Troubleshooting](troubleshooting) says how to report it.

## Messages for you

Mentions, private messages and whatever else you have notifications on for are told by the program that also keeps them, so you hear each one once and can read it again later. Which one that is depends on where you are:

- **In AppleCat,** messages at the end of the open buffer are on the screen when you're there. Those below the screen or in other buffers go to Fenrir, if it runs in this terminal or on this console.
- **In another window of tmux or GNU Screen,** they go to Fenrir if it runs in this terminal, and otherwise to the notifications of the desktop.
- **In another window of the desktop,** they are notifications of the desktop, which Orca and Cthulhu read.
- **On a text console,** they go to Fenrir.
- **While tmux or GNU Screen is detached,** they go to whichever of the two is in front, the desktop or a console.

**Fenrir+Control+N** lists what Fenrir keeps, and **Fenrir+N** says the last one again. An encrypted message only goes to Fenrir with `/set notify_encrypted on`.

`/notifications status` says where AppleCat thinks you are, which screen readers it found, and where messages for you go from each place. `/notifications test` sends one after five seconds, so that you can go to another window first.

To have it another way:

- `/set notify_through` takes `auto`, `none`, or one or more of `fenrir`, `desktop`, `terminal` and `bell`, with commas between them. `notify_through_window`, `notify_through_desktop`, `notify_through_console` and `notify_through_detached` are for one place.
- `/set fenrir_notifications always` puts every message for you in Fenrir's list, wherever you are, and `/set desktop_notifications always` does that for the desktop. Those that both speak are heard twice.
- `/set speech_notified on` also speaks what became a notification, for a desktop where no screen reader reads those. With dunst and a few others that is so by itself, as screen readers can't read them.
- `/set speech_background_through` has all other speech while you are elsewhere go through one screen reader, such as `fenrir`, or through `voice` or `none`.

## When Fenrir reads a window you left

Fenrir in a terminal window reads what is new there only while that window is in front. In another window of the desktop, AppleCat has the background speech say it. With `/set hold_lines auto`, new lines wait then and are written when you come back, so that Fenrir reads them after all. A key that you press in AppleCat brings them at once.

## When it gets wrong where you are

The terminal says whether it is in front, or else the desktop does. In GNU Screen only the desktop can. `/set detect_front terminal` or `desktop` believes only one of them, and `/set detect_front off` believes neither: you count as in AppleCat whenever its window is the one that tmux or GNU Screen shows.

## The fallback voice

With no screen reader running, AppleCat is silent. `/set speech_fallback_voice on` turns on a voice for that, which also speaks what is on the screen. It comes from Speech Dispatcher, and is off at first. It speaks whenever AppleCat reaches neither Fenrir, Orca nor Cthulhu directly, so leave it off with another screen reader or an older Orca, or both speak. `voice`, `voice_speed`, `voice_pitch` and `voice_volume` say how it sounds.

If Speech Dispatcher is unavailable, AppleCat tries again with the next sentence after 30 seconds. To try again sooner, turn the fallback voice off and on.
<!-- /linux -->

<!-- mac
## Messages for you

Mentions, private messages and whatever else you have notifications on for are told by where you are:

- **In AppleCat,** they are on the screen.
- **In another window of the Mac,** or of tmux or GNU Screen, they are notifications of macOS. The first time, macOS may ask whether Script Editor may send them, as AppleCat in a terminal shows them through that.
- **Over SSH,** the notifications of the Mac that AppleCat runs on wouldn't reach you. So your terminal gets them, if it can show any.

`/notifications status` says where AppleCat thinks you are, and where messages for you go from each place. `/notifications test` sends one after five seconds, so that you can go to another window first.

To have it another way:

- `/set notify_through` takes `auto`, `none`, or one or more of `desktop`, `terminal` and `bell`, with commas between them. `notify_through_window`, `notify_through_desktop` and `notify_through_detached` are for one place.
- `/set desktop_notifications always` makes every message for you a notification, wherever you are.
- `/set speech_background_through voice` has the fallback voice speak what comes while you are somewhere else, and `none` leaves it all out.

## When it gets wrong where you are

Your terminal says whether it is in front. If it doesn't, or GNU Screen keeps that to itself, you count as in AppleCat. `/set detect_front off` always does that.

## The fallback voice

`/set speech_fallback_voice on` turns on a voice of the Mac for when VoiceOver isn't running. It is off at first. `voice`, `voice_speed`, `voice_pitch` and `voice_volume` say how it sounds, and `say -v '?'` in your shell lists the voices. Over SSH it is silent, as it would speak at the other computer. `/set ssh_sounds play` has it speak there all the same.
-->

## Reading messages

The keys below go to a message that is there already, so your screen reader doesn't find it by itself.

<!-- linux -->
- **Fenrir, Orca and Cthulhu** get its text from AppleCat, and the message is marked on the screen.
- **Any other screen reader** reads only what is new on the screen. So with an older Orca, `/set speech_through none` or `/set screen_reader on`, AppleCat writes the whole message once more below the others. The line you type in stays as it is, and these copies go away when you open another buffer.
- **Over SSH,** AppleCat can't tell whether you have a screen reader at your computer, and always writes it again, unless Fenrir runs in the same terminal there.
<!-- /linux -->

<!-- mac
VoiceOver reads only what is new on the screen. So while it runs, or when `screen_reader` is on, AppleCat writes the whole message once more below the others. The line you type in stays as it is, and these copies go away when you open another buffer. Over SSH, AppleCat can't tell whether you have a screen reader at your computer, and always writes it again.
-->

`/view` shows the last message. Below the text it tells you which words are bold, struck out or colored. `/view 3` does the same for the third message back.

While you read back in the layout with windows, the screen keeps your place. A count tells you when new messages arrive, then at most once every ten seconds as more come. You still get mentions and private messages in full. Alt+S tells you if there is more below. Press Ctrl+End to catch up, or Page down to read on through a long answer.

- **Alt+Up and Alt+Down** read message by message, and Alt+Home and Alt+End the first and last one.
- **Alt+Shift+Up and Alt+Shift+Down** read the mentions of you, **Alt+Shift+Left and Alt+Shift+Right** the messages of the same person, and **Alt+Shift+Page up and Alt+Shift+Page down** those with a link.
- **Alt+R** replies to the message that was read last.
- **Alt+J** goes to the first message you haven't read.
- **F12** says the last thing again. **Shift+F12** goes back: each press says what came before that. `/again 3` says what was said three back. Where your terminal sends the same for both, as a console with text does, give it another key, such as with `/bind F11 earlier_speech`.
- **`/last 3`** reads the third newest message, and `/spell` spells the nick of whoever spoke last.

How a message reads there has settings of its own. `/format reading` with a preset changes it, and `/format list` lists the presets.

With `/set terminal_layout plain`, new messages are only written above the line you type in, and nothing on the screen changes afterwards.

## Too much, or too little

- `/ftts` turns all speech on or off, `/ftts here` this buffer, and `/ftts background` what is spoken while AppleCat isn't on the screen.
- `/speech #cats on` speaks #cats also while it isn't open, and `/speech off` stops this one. Mentions are still spoken.
- `/set speech_summary on` counts the messages of a busy channel after the first few.
- `/speechfilter` and a text leaves out messages with it, such as the lines of a file server. `/speechignore bot` leaves out all that bot says.
- `/set speech_nick_once on` says a nick only once for several messages in a row, and `speech_links` and `speech_emoji` make links and emoji shorter.

These are about what AppleCat itself says. What is on the screen is read by your screen reader in its own way.

## Text size and colors

[How it looks](look) explains how to change the size of letters, use stronger contrast and tell nicks apart without colors. Some terminals do not report their background color. If the text is hard to read, choose a light or dark theme there.

[Troubleshooting](troubleshooting) says how to report a problem on GitHub. You can also ask in [#applecat on irc.stormux.org](ircs://irc.stormux.org:6697/applecat). The channel is public. Don't post passwords there.

## Keys that clash

<!-- linux -->
On a Linux text console, Alt+Left and Alt+Right can switch consoles, and the console can take Alt+Up too. If these keys don't reach AppleCat, use `/bind` to choose other keys for the previous and next buffer and the previous message.
<!-- /linux -->

<!-- mac
VoiceOver takes what you press together with Control+Option, and AppleCat doesn't get that. If Alt+A writes a special letter, [Getting started](getting-started) says how to have the Option key work as Alt.
-->

If a key does something in your screen reader, your terminal or your desktop, it may not reach AppleCat. The commands for the same things always work, and `/bind` changes every key. [Keyboard shortcuts](keys) has more.
