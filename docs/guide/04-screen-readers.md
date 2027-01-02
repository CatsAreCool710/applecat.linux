# With a screen reader

This page is about what AppleCat does with your screen reader.

## Which screen readers

- **Orca,** version 49 or later, and **Cthulhu:** AppleCat hands them what it has to say directly. They speak it whatever window is in front.
- **Linda** takes what AppleCat says under Orca's name. So it works the same way, and wherever you choose between screen readers, it is Orca.
- **Fenrir,** in its newer version that is written in Go, gets it directly too, for while you are on a text console.
- **Others,** and older versions of Orca, get what AppleCat says from its window.

If more than one is running, the one that you hear right now speaks: Orca or Cthulhu on the desktop, and Fenrir on a text console. Speak through, under Speech, How it is spoken in Settings, chooses one of them, or none. So does `/set speech_through`, with `auto`, `orca`, `cthulhu`, `fenrir` or `none`. AppleCat finds Fenrir's socket by itself. If yours is in another place, type its path under Fenrir's socket on the same tab, or with `/set fenrir_socket`.

Mentions, private messages and whatever else you have notifications on for are told by the program that also keeps them, so you hear each one once. While you are in another window, that is the desktop, whose notifications Orca and Cthulhu read. While you are on a text console, it is Fenrir: Fenrir+Control+N lists them, and Fenrir+N says the last one again. The Notifications page of Settings can have them go elsewhere for each of these places, and has a button that sends a test. `/notifications status` says which screen readers were found and where messages for you go.

Some programs show notifications in a way that no screen reader can read, such as dunst. Then AppleCat speaks the message too. If yours aren't read, turn on Also speak messages that became a notification, under Speech, How it is spoken. While you are elsewhere, speak through, on the same tab, is for everything else that is spoken then.

If something reads badly with yours, that is a bug. [Troubleshooting](troubleshooting) says how to report it.

## Who says what

Two voices take turns, though they sound the same:

- **Your screen reader** reads what has the focus, as in any program: the message that you go to in the list, a button, what you type.
- **AppleCat** has your screen reader say what happens by itself: new messages, someone joining, the answer to a command. With Orca 49 or later, Cthulhu and Fenrir, this works while another program is in front too.

So what is spoken as it comes, and how a message reads in the list, are two things with settings of their own. Both are on the Speech page of Settings: Messages are read as, under How it is spoken, and Messages in the list are read as, under Lists. Each has presets, and a button to write your own. You can have the nick first in one and the time first in the other.

An answer stays at the bottom of the window until the next answer, even with the status bar off. If you type, send another message or go to another buffer it goes away once you have had ten seconds to read it. Point to the answer to see all of it. In a dialog, look above the buttons for its last answer.

With no screen reader running, AppleCat is silent. The fallback voice, which comes from Speech Dispatcher, can speak then, if you turn it on under Accessibility, Fallback voice, or with `/set speech_fallback_voice on`. It speaks whenever AppleCat reaches neither Orca, Cthulhu nor Fenrir directly. So leave it off with another screen reader or an older Orca, or both speak.

If Speech Dispatcher is unavailable, AppleCat tries again with the next sentence after 30 seconds. To try again sooner, turn the fallback voice off and on. You can also use Try the voice in Settings.

## The message list

Each message is one item, read in one go: who, what, and whatever else you chose. Reactions and what it replies to can be part of it.

- Typing goes on in the message box, so you can start to answer from the list.
- Enter opens a link in the message, or lets you choose when there are several. On a message without one, it opens the menu.
- When new messages come while you read older ones, you stay where you are.
- If you leave the list on its last message, you come back to the newest one, and otherwise to the message you were on. To always come back to the same message, choose "Last position" for "Return to the list at" in Settings, or `/set list_newest off`.
- F4 opens the message as text, to go through by word and letter. Ctrl+Shift+Y opens all messages of the buffer that way. Both keep the formatting, full links and emoji, even if you have chosen to hear less. Ask your screen reader for the attributes of a word to find out if it is bold, struck out or colored.

## Without leaving the message box

- **Ctrl+1 to Ctrl+0** read the last ten messages, the newest first. Press twice to copy one, and three times to copy its link.
- **Alt+Up and Alt+Down** go through the messages one by one and read them.
- **F12** says the last thing again. **Shift+F12** goes back: each press says what came before that.
- **Say formatting at the caret**, in Format in the Edit menu, says how the next letter you type will look, such as bold or a color. You can give it a shortcut in Settings.
- **Ctrl+I** says where you are, how you are connected and what is unread.
- **Alt+1 to Alt+0** open the first ten buffers. Alt+Shift+1 to Alt+Shift+0 open the next ten. For the others use Go to buffer or type the number, as in `/21`.

## Braille

What AppleCat has your screen reader say goes to the braille display as well, where the screen reader does that. Orca and Cthulhu do. How long it stays there is up to your screen reader. The message list is read from the list itself, so it stays for as long as you are on it.

## Too much, or too little

- **Ctrl+Shift+S** turns all speech on or off, **Ctrl+F5** the speech in the background, and **Shift+F5** the open buffer.
- Under Speech, Summaries, a busy channel can be summarized: after so many messages, you hear how many more there were.
- The settings of a buffer have whether everything, only mentions, or nothing is spoken there, and whether joins, parts and quits are.
- Texts that you never want to hear, such as the lines of a file server, go under "Don't speak messages containing" on the tab What is spoken.
- Under How it is spoken, a nick can be said only once for several messages in a row, and links and emoji can be shorter or left out.

## Keys that clash

If a key does something in your screen reader, your desktop or another program, it may not reach AppleCat. Every shortcut can be changed under Keyboard shortcuts in Settings, and what a second and third press of the number keys does too.
