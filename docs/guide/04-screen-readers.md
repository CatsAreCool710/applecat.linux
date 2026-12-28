# With a screen reader

This page is about what AppleCat does with your screen reader.

## Which screen readers

- **Orca,** version 49 or later, and **Cthulhu:** AppleCat hands them what it has to say directly. They speak it whatever window is in front.
- **Fenrir,** in its newer version that is written in Go, does the same on a text console. [In the terminal](terminal) has more about it.
- **Others,** and older versions of Orca, get what AppleCat says from its window.

If more than one is running, the one that you hear right now speaks: on the desktop that of the desktop, and on a text console Fenrir. Speak through, under Speech, How it is spoken in Settings, chooses one of them, or none. So does `/set speech_through`, with `auto`, `orca`, `cthulhu`, `fenrir` or `none`.

If something reads badly with yours, that is a bug. [Troubleshooting](troubleshooting) says how to report it.

## Who says what

Two voices take turns, though they sound the same:

- **Your screen reader** reads what has the focus, as in any program: the message that you go to in the list, a button, what you type.
- **AppleCat** has your screen reader say what happens by itself: new messages, someone joining, the answer to a command. With Orca 49 or later, Cthulhu and Fenrir, this works while another program is in front too.

So what is spoken as it comes, and how a message reads in the list, are two things with settings of their own. Both are on the Speech page of Settings: Messages are read as, under How it is spoken, and Messages in the list are read as, under Lists. Each has presets, and a button to write your own. You can have the nick first in one and the time first in the other.

With no screen reader running, AppleCat is silent. The fallback voice, which comes from Speech Dispatcher, can speak then, if you turn it on under Accessibility, Fallback voice, or with `/set speech_fallback_voice on`.

## The message list

Each message is one item, read in one go: who, what, and whatever else you chose. Reactions and what it replies to can be part of it.

- Typing goes on in the message box, so you can start to answer from the list.
- Enter opens a link in the message, or lets you choose when there are several.
- When new messages come while you read older ones, you stay where you are.
- F4 opens the message as text, to go through by word and letter.

## Without leaving the message box

- **Ctrl+1 to Ctrl+0** read the last ten messages, the newest first. Press twice to copy one, and three times to copy its link.
- **F12** says the last thing again.
- **Ctrl+I** says where you are, how you are connected and what is unread.
- **Alt+1 to Alt+0** open the first ten conversations.

## Braille

What AppleCat has your screen reader say goes to the braille display as well, where the screen reader does that. Orca and Cthulhu do. How long it stays there is up to your screen reader. The message list is read from the list itself, so it stays for as long as you are on it.

## Too much, or too little

- **Ctrl+Shift+S** turns all speech on or off, **Ctrl+F5** the speech in the background, and **Shift+F5** the open conversation.
- Under Speech, Summaries, a busy channel can be summarized: after so many messages, you hear how many more there were.
- The settings of a conversation have whether everything, only mentions, or nothing is spoken there, and whether joins, parts and quits are.
- Texts that you never want to hear, such as the lines of a file server, go under "Don't speak messages containing" on the tab What is spoken.
- Under How it is spoken, a nick can be said only once for several messages in a row, and links and emoji can be shorter or left out.

## Keys that clash

If a key does something in your screen reader, your desktop or another program, it may not reach AppleCat. Every shortcut can be changed under Keyboard shortcuts in Settings, and what a second and third press of the number keys does too.
