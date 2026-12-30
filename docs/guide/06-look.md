# How it looks

Under Appearance in Settings:

- **Theme:** light, dark or the same as the system, on the Colors tab.
- **Color theme:** a set of colors that go together, also on the Colors tab. See Colors below.
- **Zoom:** Ctrl+Plus, Ctrl+Minus, or Ctrl with the mouse wheel. The View menu has the default zoom. The text size of your desktop counts too.
- **Text sizes:** messages, the message box, the buffer list and the nick list each have their own, in percent of the zoom. 150% for messages makes only those larger. The first three are under Appearance, Window, and the last under Nick list. By command: `/set message_size 150`, `box_size`, `tree_size` and `nicklist_size`. `/set zoom 150` changes everything.
- **Font:** any that is on your system, on the Message list tab. Two more come with AppleCat: OpenDyslexic, made for people with dyslexia, and Atkinson Hyperlegible, for people with low vision. By command, `/set font OpenDyslexic`.
- **Font of the window:** another one for lists, dialogs, the message box and the status bar. By command, `/set window_font Cantarell` or `/set window_font OpenDyslexic`.
- **Title bar:** where the desktop leaves it to programs, as GNOME does, it has the colors of a color theme too. `/set color_title_bar off` leaves it to the desktop.
- **Space:** compact, normal or relaxed. It sets how far apart messages and lines are, and how much room lists and bars take. Each of these has a setting of its own too.
- **Layout:** four ways to show messages, one of them your own, with a format for each part. `/format list` lists presets for that, for speech and for reading the list, and `/format messages 2` takes one.
- **Icons and roles:** roles such as op and bot can be signs, words or icons, with or without colors.
- **Timestamps:** before or after a message, in a format of your own.
- **Emoji:** in color, and larger when a message has nothing but up to five of them. Turn these off on the Message list tab, or with `/set color_emoji off` and `/set large_emoji off`. Without color they come from a font of your system that has them plain, if there is one. The Message list tab says when there is none.
- **What you search for:** after `/find`, F3 or going to a message from the search window, the words are marked in the messages until you press Escape, open another buffer or type `/find -clear`. F3 still goes on after Escape. `/set mark_found off` turns the marks off, and `/set color.found orange` changes their color, as the color manager does.

Joins, parts and quits in a row can be one line, such as "3 joined, 1 left". Enter on it shows each of them. Long messages can show only their start: Enter, or Show more, opens the rest. Both are off at first. Turn on the first under Messages, Highlights and filters in Settings, or with `/set group_traffic on`. The second is under Messages, Reading, or `/set fold_messages 500` for messages of more than 500 characters. `/unfold` opens the newest one, or `/unfold 3` that of the third last message.

## Colors

The Colors tab, under Appearance in Settings, has everything about colors. An example at the top shows a small AppleCat in the colors that you choose, and What it looks like has the same in words.

- **Color theme:** a theme is light or dark by itself, and goes before the light or dark one chosen above it. These come with AppleCat:
  - Light ones: Paper, Lilac, Cotton candy, Sky, Mint, Peach and Pearl.
  - Dark ones: Midnight, Twilight, Berry, Blueberry, Ocean, Forest, Ember, Sunset, Cocoa, Slate, Black, Green terminal and Amber terminal.
  - For people who are color blind: Color blind friendly, light, and Color blind friendly, dark. They have blue and orange in place of green and red.
- **Day and night:** you can choose one color theme for day and one for night. AppleCat changes between them when your system changes between light and dark.
- **Manage color themes:** a list of all themes, each with an example and its colors in words. You can use one, change its colors, save the colors you have now as a theme, export one to a file to give to others, and add one from such a file. Those that come with AppleCat stay as they are: changing one makes a new one.
- **Accent color:** the color of what stands out. It can be that of the theme, that of your desktop where it has one, one from the list, or another one by name or number, such as #FF8800.
- **Color manager:** a color of your own for each part of messages and windows, for buffers with something new, and for the first 16 colors that people put in messages. Those of a theme, and the usual ones, stay for the rest. For each it says the color in words and how well it stands out, and there are buttons to make it lighter or darker. The colors can be saved as a theme there too.
- **Unread buffers:** in the list and the tabs, those with unread messages, private messages and mentions each have a color. The number and the @ before the name say the same. Muted buffers have no color. Color buffers with unread messages turns the colors off, as does `/set activity_colors off`.

Your own colors go before those of a theme. Text is made lighter or darker when it couldn't be read on its background.

By command:

- `/colortheme` lists the themes, and `/colortheme Midnight` uses one. `/colortheme default` goes back to the usual colors.
- `/colortheme save My colors` keeps the colors you have now. `/colortheme export My colors` makes a file of them, and `/colortheme add` with the path of a file adds a theme.
- `/colortheme show Twilight` shows a few messages in its colors and says what they are.
- `/colortheme day Paper` and `/colortheme night Midnight` choose one for day and one for night. With `off` in place of a name, that ends.
- `/set accent purple` changes the accent color, `/set accent system` follows your desktop where it has one, and `/set accent theme` goes back to that of the theme.
- `/set color.link orange` changes the color of links, and `/set color` lists all of them. `/colors -reset -yes` puts all back.
- `/colors` shows the 16 usual colors for messages with their numbers, and `/colors -all` all 99.

### Nicks and networks

- **A nick:** Nick color, in the menu of a nick, gives someone a color of your own, in messages and in the nick list. They keep it even when nicks aren't colored. Ignored, friends, relay bots and nick colors, in the Tools menu, has all of them. By command: `/nick_color ann purple`, and `/nick_color ann default` for the automatic color.
- **A network:** the Server tab in the settings of a network has a color for its mark, a bar beside each of its buffers in the list and the tabs. By command: `/network set color blue`.

### In what you write

Ctrl+K opens the colors for a message. All 99 are there by name, for the text and for what is behind it, and Exact text color and Exact background take any other. With text selected, only that gets the color.

While there is formatting in the message box, a line above it shows how the message will look. The box itself stays plain text. Buttons for formatting, color and emoji are below the box. They are one Tab stop, with the arrow keys inside. Both can be turned off under Writing, Typing in Settings, or with `/set format_preview off` and `/set format_bar off`.

Ctrl+Shift+J opens the emoji, with a field to find one by name.

Some people type `*this*` for bold and `_this_` for underlined. AppleCat shows it that way. Under Appearance, Message list in Settings, you can turn that off, or also take `/this/` for italics, several words together, and leave out the signs. By command, the settings are `emphasis`, `emphasis_italics`, `emphasis_multiword` and `emphasis_replace`.

## Effects

These are off at first, on the Effects tab under Appearance in Settings.

- **Background picture:** a file to show behind the messages. AppleCat makes it as faint as text needs, so a higher strength doesn't always show more of it. With high contrast there is none. By command, `/set background_picture ~/Pictures/cats.jpg` and `/set background_strength 20`. One buffer can have its own, or none, in its settings or with `/chanset background_picture none`.
- **Window opacity:** less than 100% shows what is behind the window, and makes all text harder to read. 40% is the least. Dialogs stay solid, and with high contrast everything does. It is there where your desktop can do it. By command, `/set window_opacity 90`.
- **Moving pictures:** GIF files in messages, pictures of people and the picture window can move while you point at them or their message is selected, or always. By themselves they stop after five seconds. The picture window has Play to start and stop them. By command, `/set animations hover`, `always` or `never`. When your desktop is set to show no animations, nothing moves.

## Where things are

The Arrangement tab, under Appearance in Settings, has what is in the window, where, and how large. By command:

- **Sides:** `/set tree_side right` moves the buffer list to the right, and `/set nicklist_side left` the nick list to the left.
- **Width of the lists:** drag the edge between a list and the messages, or double-click it to fit the list to its longest name. Settings, Appearance, Arrangement has both widths as numbers. Fit lists to their names in the View menu, or `/fit_lists`, does both lists. `/set tree_width 250` and `/set nicklist_width 200` set a width.
- **Narrow windows:** where there isn't enough room, as with large text, the lists get narrower. Then the nick list goes away, and after it the buffer list. They come back when there is room. F6 still goes to a list that is away, and it stays until you leave it. `/set hide_lists_when_narrow off` always keeps them.
- **Only unread buffers:** in the View menu, or `/set tree_filter unread`. The list then has your networks, and the buffers that have something new, are open or are pinned. The others are still open: their numbers and Ctrl+G go to them.
- **Topic:** three lines of it are above the messages, and more while you are in it. `/set topic_lines 1` shows one.
- **Message box:** it grows to six lines as you write. Drag its upper edge to make it higher, or use `/set box_lines_least 3` for its height while it is empty and `/set box_lines 12` for how far it grows.
- **Your nick:** a button before the message box shows it. Clicking it can change your nick or set you as away. It is for the mouse, as the AppleCat menu has the same. `/set nick_button off` hides it.
- **Length of lines:** in a wide window, long lines are hard to follow. `/set message_width 90` ends them after about 90 characters.
- **Dialogs:** they open in the size that you gave them. `/set keep_dialog_sizes off` ends that.

The Nick list tab has its order: by role, by name, or who spoke last first (`/set nicklist_order spoke`). In the order of roles, the name of each role can be above its people (`/set nicklist_headings on`). How many people and ops there are is above the list, unless `nicklist_count` is off.

With `/set link_cards on`, pointing at a link shows the title and picture of its page. The site sees your address then, so it is off at first. It is under Privacy and security, Links in Settings.

## Buffer tabs

The open buffers can be tabs above or below the messages, besides the list at the side or in its place. Choose where under Appearance, Arrangement in Settings, or with `/set conversation_tabs top`, `bottom` or `none`. A click or Enter opens a buffer, and the middle button and the menu work as in the list. A tab shows how many messages are unread.

## People

- **Details of a nick:** point at one, in the nick list or in a message, for what AppleCat knows about them: their role, whether they are away, their profile and address, and the channels you share. Nothing is asked from the server for it. `/set nick_cards off` turns it off.
- **Away:** people who are away are dimmer in the nick list. `/set dim_away off` shows them like the others.
- **Pictures:** some people have a picture (avatar) in their profile, and some networks have one too. Both are off, as the sites that have the pictures can see your IP address. Turn them on under Appearance, Message list and Window, or with `/set avatars on` and `/set network_icons on`.

## With the mouse

- **Point at a message** for buttons to reply, react, copy, and More for its menu. They are where the message has no words, so a message that fills all its lines has none. `/set message_buttons off` hides them.
- **Right-click** a message, buffer or nick for its menu.
- **Middle-click** a buffer to close it, which leaves a channel, or to open it in its own window. It does nothing until you choose one of these under General, Scrolling and mouse in Settings.
- **Double-click** a nick for a private chat, or to look them up or write their nick.
- **The back button** goes to the buffer before.
- **Marks beside the scroll bar** show where things are in the messages that are loaded: a line across for the first unread message, a dash at the left for one that was found, a dot for a mention, and a ribbon at the right for a bookmark. Point at one to read what it is, and click it to go there. The keyboard has F3, the bookmarks, the mentions and First unread message for the same. `/set scroll_marks off` turns them off.
- **New messages** scroll in by themselves while you are at the bottom, or within two lines of it, and also after you read a few lines back. Scroll further up, and nothing moves until you are back at the bottom, choose Jump to latest or write something.
- **Jump to latest** shows once a screen and 50 newer messages are below you. Set another number under General, Scrolling and mouse in Settings, or with `/set scroll_jump_latest 20`. 0 never shows it.
- **Jump to first unread** shows when that message is out of sight and you haven't been there, with the time it is from. It goes away once you go there or write something. `/set scroll_jump_unread off` never shows it.
- **Drag a buffer**, in the list or in the tabs, to put it in another place. A line shows where it will be. Escape cancels.
- **Drop files** anywhere on the window to send them. With buffers beside each other, they go to the one that you drop them on. The question names the buffer and where the files will be uploaded. You can drop files but not folders.
- **Point at a time** for the whole date, at a link for where it goes, or at a nick for details.

What these clicks do is under General, Scrolling and mouse in Settings. The same tab has whether Page up and Page down scroll the messages while you are in the message box, and whether they go only half a page.

The icon in the dock or panel shows how many mentions and private messages wait, where your desktop can show that. The menu of the icon can turn Do not disturb on or off. In Ubuntu's dock it also has the buffers you used last, with what is unread in them. So does the menu of the icon in the tray, which is there while Keep running in the tray when closed is on, under General in Settings. How many of them there are is under Appearance, Arrangement, where 0 is none, as the desktop can keep their names.

`applecat --do-not-disturb` turns Do not disturb on or off in the AppleCat that is running, so you can give it a shortcut in the settings of your desktop. It works for the terminal version too.

## Graphics card

GTK draws the window with the graphics card. If the window flickers, stays black or looks broken, turn that off under Appearance, Window in Settings, or with `/set graphics_acceleration off`. It counts from the next start. If the variable `GSK_RENDERER` is set, that goes first.

## Accessibility

The Accessibility page in Settings has what makes AppleCat easier to see and hear, in three tabs.

- **Vision:** zoom, high contrast in light and dark, bold text, full contrast for details, a thicker focus outline, and larger buttons and rows. Shapes before nicks tell people apart without colors.
- **Hearing:** the name of each sound in the status bar, and a frame around the window when you're mentioned or get a private message. It shows once and doesn't blink.
- **Fallback voice:** reads messages when no screen reader is running, with the voice, speed, volume and pitch you choose. It is off until you turn it on, and comes from Speech Dispatcher.

What is spoken, and how, is on the Speech page. The font is under Appearance, Message list.

## Windows

F11 is full screen. Ctrl+Shift+W gives a buffer its own window, on another screen if you like. Closing it puts the buffer back. Every window is there again the next time, in the size it had.

### Splits

Up to four buffers can be in the main window at once, beside each other or below each other. Each has its messages, topic and message box. Open beside and Open below, under Splits in the View menu, put the buffer you were in before next to the open one. In the menu of a buffer in the list, they put that one there. `/buffer beside #dogs` and `/buffer below #dogs` do the same.

- **Ctrl+F6** and **Ctrl+Shift+F6** go to the next and the previous split. F6 goes through the parts of all of them.
- **Close split** takes one out of the window. It stays open in the list. Each split also has a button for it, for the mouse.
- **Size:** drag what is between two of them. `/buffer split_size 60` gives the open one 60 percent.
- **Three or four in two rows,** under Splits in the View menu, or `/buffer grid`: two are beside each other in each row, and the last of three has a row for itself. What is between the rows moves in the same way, and `/buffer row_size 60` gives the first row 60 percent of the height.
- **Swap splits** lets the open one and the next change places.

The one you are in is the open buffer, for speech, sounds, commands and the lists beside it. Its name is bold and has a bar at its side, and the names of its message box and list say which one it is. The others are in view, but are treated like any buffer that isn't open: what is spoken and what makes a sound there is up to those settings, and messages count as unread until you go there. `/chanset speech_not_open on` speaks one of them all the same.

In a narrow window or with large text, they are below each other when there is no room beside each other. When there is no room for that either, you see the one you are in. The splits come back the next time you start AppleCat.

### Status windows

What a server says that belongs to no channel or chat is in its Status window: connecting, the message of the day, notices and errors. In the list, it is the row with the name of the network, and the network's channels are below it.

- **Closing it:** Ctrl+W closes it like any other buffer. It stays closed until you open it with Status window in the Go menu or `/buffer status`, also after a restart. Ctrl+Shift+T brings it back right after you closed it. When nothing else is open, it stays.
- **While it is closed,** errors and lost connections come where you are, with the name of the network. Everything else goes on being kept in it. The channels are at the top of the list, and say which network they are on when you have several. Their menu has Server, for connecting, disconnecting and the network's settings.
- **One for all networks:** One Status window for all networks, in Settings under Messages, Routing, puts what all servers write in one buffer. Each line says which network it is from. Ctrl+Shift+K goes to the next network to type to.
- **Where errors go** is in the same place. With only the Status window chosen there, they stay in it, also while it is closed.

### Your own buffers

Any channel or private chat can take others into its buffer. Change buffer, in the Buffer menu under Order and view, lists them, and `/buffer add #dogs` does the same. Such a buffer is called after what is in it. When only one is left, that has its own buffer again. `/join -window #dogs` and `/query -window ann` open one there right away.

New buffer, in the Buffer menu, makes a buffer of your own. It can be empty, show several channels and private chats together, collect lines of some kinds from elsewhere, such as notices, or do all of that.

- **Channels and chats in it:** choose them in a list, where Space puts one in or takes it out. You can also use Put in buffer in the menu of a channel or chat, or type `/buffer new pets #cats #dogs`, and later `/buffer add #birds` and `/buffer remove #birds`. If several networks have a #birds, `/buffer add -network Example #birds` chooses the one on Example. Put quotes around a network name with spaces. Without `-network`, AppleCat looks first for a channel outside this buffer. It tries the network you type to, then the one you were on before.
- **Reading:** their messages are in one list, by time, and each says which channel it is from.
- **Writing:** what you type goes to one of them at a time. Ctrl+Shift+K goes to the next, says which it is, and keeps what you have written so far. When two names are the same, you hear the network too. The name of the message box and the title of the window have it too. The nick list, the topic and commands are about that one.
- **In the list,** the buffer is there once, in place of its channels, with what is unread in all of them. Its menu has Type to, for going to one of them right away, and Change buffer, for everything above. The Buffer menu has both too while it is open, with Change buffer under Order and view.
- **Closing it** with Ctrl+W doesn't leave any channel. They go back to their own places in the list.
- **When it is empty,** it stays, unless you turn on closing it with the last channel in it, in Settings under Messages, Reading.
- **Lines from elsewhere:** the levels say which. `/buffer new notices NOTICES` makes a buffer for all notices. `/help levels` has all of them.

When someone who is in several channels of a buffer quits or takes a new nick, that is one line there, with the names of the channels. Joining and leaving has a line for each channel. In Settings under Messages, Highlights and filters, you can have that told once too, or with `/set show_joins_once on`.

Protect from closing, in the same menu, keeps any buffer from being closed with Ctrl+W, the mouse or `/buffer close` until you turn it off. `/buffer close 5 10` closes the buffers from 5 to 10, apart from protected ones.

A channel is in one buffer at a time. When you leave one and join it again later, it comes back to the buffer that it was in.

### Order and layouts

Ctrl+Shift+Page up and Ctrl+Shift+Page down move the open buffer up and down in the list, and its number with it. While you are in the list or the tabs, they move the one you are at there. Dragging one with the mouse does the same. A buffer stays in its network, and pinned ones stay above the others. On a server, the whole network moves. `/buffer order name` puts a network's buffers in the order of their names again.

In the list and the tabs, the first letters of a name go to it. The # of a channel can be left out.

Order and view, in the Buffer menu, has the same, and Layouts. A layout keeps the numbers, order and pins of all buffers, which have their own window and which are beside each other, so that you can go from one to another. `/layout save Work` saves one, and `/layout load Work` brings it back.

Pins that soju keeps for all your programs stay as they are when you load a layout.
