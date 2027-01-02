# Chatting

## Writing

Enter sends, and Alt+Enter starts a new line in the message. Text that starts with a / is a command, and all of them are on the [commands](commands) page. Start with // to send a / as text. A command leaves the line when you press Enter, also when it can't be done. Up brings it back to change it. What you typed and didn't send is kept when AppleCat closes.

The line works like that of your shell, and also uses what you have in `~/.inputrc`.

Tab finishes what you began: a nick, a channel, a command and what comes after it, a setting, a file, or an emoji's name such as `:cat`. Press it again for the next one, or for what can follow, such as the value of a setting, and Shift+Tab for the one before. When there is nothing more, AppleCat says "No more matches". In an empty line, Tab goes through the people you wrote with last. After `/topic `, it puts in the topic there is, so that you can change a part of it.

Up and Down go through what you sent before, and Ctrl+R searches it. Ctrl+C empties the line.

### Bold and colors

`/bold`, `/italic`, `/underline`, `/strikethrough`, `/monospace`, `/reverse`, `/color` and `/plain` put the code for that style in the line. They have no keys at first, and you can give them some:

    /bind F2 bold

A color takes its number after it, such as 4 for red. `/colors` shows the 16 usual ones with their numbers. The codes are letters in reverse in the line you type in: B for bold, C for a color, I, U, S for strikethrough, M for monospace, V for reverse, and O for plain text. While a screen reader runs, or with `/set screen_reader on`, they are `^B`, `^C` and so on.

## Answering

`/reply Yes, I am` answers the last message that mentions you, and `/reply -3 That works` the third newest. After you read a message with Alt+Up, Alt+R replies to that one. `/react :thumbsup:` reacts to the last message. Which of these there are depends on the server.

Older programs don't show which message a reply is for. AppleCat can quote it for them, with `/set reply_quote on`.

## Mentions

A message mentions you when your nick is in it as a word of its own. If your nick is a common word, `/set nick_at_start_only on` counts it only at the start of a message.

`/hilight kittens` makes kittens count as a mention too, `/hilight -channel dinner*` only in this channel, where a `*` stands for any letters, and `/dehilight kittens` ends it.

Alt+Shift+Up and Alt+Shift+Down read the mentions of you in the open buffer. `/mentions` lists the latest ones from every buffer with numbers, and `/mentions goto 2` goes to the second newest.

Alt+Shift+Left and Alt+Shift+Right go to the messages of the person who wrote the one that was read last, or the newest one. Alt+Shift+Page up and Alt+Shift+Page down go to messages with a link.

## Copying

**Alt+C** copies the message that you went to with Alt+Up, or else the last one. For several, press **Alt+M** at the first, go to the last, and press Alt+C.

`/copy` copies the last message, and `/copy 3` the third last. `-words` copies only what was said, `-time` puts the time before it, and `/copy -last 5` copies the last five.

<!-- linux -->
- **On the desktop,** AppleCat uses `wl-copy` with Wayland, and `xclip` or `xsel` with X11. Without them, and while you are there over SSH, it sends the text to your terminal, which puts it on the clipboard of the computer you sit at. Some terminals don't allow that, or only when you turn it on, and none of them says whether it did.
- **In tmux,** when there is no desktop clipboard to use, AppleCat gives the text to tmux. Press the prefix and then `]` to paste it. [In a session](sessions) explains how `set-clipboard` affects copying to your computer.
- **On a text console,** which has no clipboard, it goes on Fenrir's, and Fenrir+V pastes it.
<!-- /linux -->

<!-- mac
- **On your Mac,** it goes on the clipboard, and Command+V pastes it.
- **Over SSH,** AppleCat sends the text to your terminal, which puts it on the clipboard of the computer you sit at. iTerm2 can do that, when you allow it in its settings. Terminal, which comes with macOS, can't.
- **In tmux over SSH,** AppleCat gives the text to tmux. Press the prefix and then `]` to paste it. [In a session](sessions) explains how `set-clipboard` affects copying to your computer.
-->

## Links

**Alt+L** opens the link in the message that you went to with Alt+Up, or else the newest one, in your usual browser. **Alt+U** copies it. If the message has several, AppleCat lists them with numbers and asks which.

`/url` opens the newest link, and `/url 2` the second newest. `/urls` lists the links here with their numbers, `/url copy 1` copies one, and `/url goto 1` goes to its message. `/title` says what the page of the last link is called.

<!-- linux -->
A browser needs a desktop. Over SSH or on a text console, AppleCat says that there is none, and shows the whole link. If a program of yours can open links there, name it in `$BROWSER`.
<!-- /linux -->

<!-- mac
Over SSH, a browser would open on the Mac that AppleCat runs on, where you don't see it. So AppleCat shows the whole link instead.
-->

`/set link_titles on` looks up the title of every new link. That is off at first, because the sites see your address, or that of your proxy.

Some links pretend to go to another site, with a letter of another alphabet that looks like an ordinary one, or with a well-known name in front of an @. AppleCat says where such a link really goes, and asks before it opens it. `/set link_guard off` turns that off. `link_trusted` and `link_unwanted` are lists of sites that it never or always asks about:

    /set -add link_trusted example.org

A web page opens in your browser, and a link to a chat server in AppleCat. An ftp or gemini link opens in whatever program your computer has for it, so AppleCat always asks first and says which site it goes to. It doesn't ask for the sites in `link_trusted`. A link to an e-mail address opens your mail program with only the address.

## Bookmarks

`/bookmark 3 the recipe` keeps the third newest message for later, with a note. `/bookmarks` lists them with numbers, `/bookmarks goto 2` goes to one, and `/bookmarks remove 2` removes it.

`/resend` sends a message once more that didn't go out.

## What you missed

`/missed` says what came here while you were away: how many messages, who wrote, and how many mention you. With `/set speech_missed 10`, AppleCat says it by itself when you come back after ten minutes or more.

## Lists and questions

A search, the channel list or a list from a script is written as numbered lines. Type the number of one to choose it, words to look for, or press Enter to close the list. A command closes it too.

Questions where a mistake would matter need the whole word `yes`. If you pasted a command, AppleCat asks before it runs. `/set paste_commands off` turns that off.

## Sending later

`/schedule 18:30 I'm home now` sends a message at that time, and `/schedule 10m Dinner is ready` in ten minutes. `tomorrow 9:00` and `friday 18:00` work too. `/schedule` lists those that wait with their numbers. `/schedule move 1 20:00`, `/schedule edit 1` with a new text, `/schedule send 1` and `/schedule remove 1` are for the first.

AppleCat has to be running and connected at that time. When it wasn't, and more than 10 minutes have passed, the message isn't sent: you are told, and it stays in the list. Messages to an encrypted chat can't wait, as they would have to be saved without encryption.

## Long texts

If you close AppleCat while a long text is still on its way to the site, it comes back as a draft the next time you start. Where AppleCat can't keep a draft, it asks before closing.

Pasted lines go into the line you type in, and are only sent when you press Enter. When a text would make five messages or more, AppleCat asks what to do. Answer with a word, or its first letter:

- **`upload`** puts it on the server as a file and sends the link, when the server takes files or you have an upload site of your own.
- **`line`** joins it into one line.
- **`paste`** puts it on a paste site and sends the link. Anyone who has the link can read it.
- **`send`** sends it as it is.
- **`no`** leaves it in the line.

Which of these there are depends on the text and on where you are. In an encrypted chat, there is no upload and no paste site.

`/cancel` stops a long text that is still being sent. `/set paste_` lists the settings for all this, such as `paste_verify_lines` for how many messages it takes to be asked, and `paste_site`. `/paste ~/notes.txt` puts a text file on the paste site and gives you the link. `/help paste` has the sites.

## Private chats

`/query ann` opens one, and Alt+Q goes to the last one.

When someone writes to you, their chat opens by itself, and you stay where you are. `/set autofocus_query on` goes there, unless there is something in the line you type in. If private messages don't get a buffer of their own, `/set -default autocreate_query_level` brings that back.

**Message requests:** with `/set hold_strangers on`, private messages from strangers wait until you accept them. You hear once that someone wrote. `/requests` lists who is waiting, and `/requests accept bob`, `refuse` or `ignore` decides. Friends, people you wrote to and people in your channels aren't strangers.

**Spam:** `/spam on` turns the protection on. A message that comes again and again, or that names many people at once, isn't spoken then and makes no sound. `/spam` lists what was caught. People you know are never taken for spam.

**Floods:** `/set autoignore_level MSGS NOTICES CTCPS INVITES` ignores who sends you too much of these in a few seconds. `/help flooding` has the numbers for it.

**Scams:** AppleCat warns you when a stranger's nick passes for NickServ or a friend of yours, and when someone wants you to type a command that could give them your account.

**Read receipts** are off at first, and work both ways: `/set read_receipts on`.

**Your profile,** on networks that keep them: `/profile` asks for all of yours at once, and `/profile ann` says what ann says about themselves.

## People

`/whois ann` tells who ann is. `/friend ann` tells you when ann comes online or leaves, and `/friend` lists your friends. `/ignore ann` hides what ann writes, `/ignore -time 30m ann` for half an hour, and `/ignore` lists who is ignored.

`/whowas ann` tells who had that nick last, `/time ann` what time it is where ann is, and `/ping ann` how long a message takes to get there and back.

`/names` or Alt+N lists who is in the channel.

## Being away

`/away Lunch` tells others that you are away, and `/back` that you are here. `/away -time 30m Lunch` is for half an hour. `/awaylist` lists who is away here and why.

- `/set auto_away 15` marks you away after 15 minutes without a key.
- `/set back_on_message on` marks you back when you send a message.
- `/set away_nick $N|away` gives you another nick while you are away: ann is ann|away, and ann again when she is back. `$N` stands for your usual nick, which is still a mention. `/network set away_nick $N_afk` is another one for this network, and with `$N` alone you keep your nick there.
- `/set away_answer on` answers private messages while you are away, once for each person.
- `/awaytell` has this channel told when you go and when you are back. Many channels don't welcome that, so none is told until you turn it on there.
- `/set away_when_detached on` is for GNU Screen and tmux. See [Sessions](sessions).

Many channels don't welcome nicks that change often. On networks where your nick is registered, add the one for when you are away to your account too, or services may take it away.

You are told when a friend goes away or comes back, or someone you have a private chat with. For everyone else, `/set show_away on`.
