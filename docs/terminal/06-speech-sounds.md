# Speech, sounds and notifications

## Speech

What is on the screen is read by your screen reader. AppleCat speaks through it while it isn't on the screen, as [With a screen reader](screen-readers) says. The settings here are for that, and for the fallback voice.

`/set -section speech` lists them all. These are the ones that say what is spoken:

- `speech` is for everything, and `/ftts` turns it on or off too.
- `speech_open`, `speech_channels` and `speech_servers` are for the open buffer, other channels, and what servers say.
- `speech_mentions` and `speech_private` are for mentions and private messages from any buffer.
- `speech_background` is for everything while AppleCat is in the background. `speech_background_personal` speaks only mentions, private messages and notices to you then. Connecting and losing the connection are quiet too.
- `speech_typing` is for who is typing: `off`, `current`, `private` for private chats too, or `all`. `sound_typing` is the same for its sound. From another buffer the place is said, as in "ann is typing in #cats". `speech_typing_background` is for that in the background, and `/chanset` has all of these for one buffer.
- `speech_levels` chooses by the kind of line, as in `/set speech_levels ALL -JOINS -PARTS -QUITS`.

So this keeps AppleCat to what is for you, while you do something else:

    /set speech_background_personal on
    /set speech_typing_background off

Only mentions from a channel that isn't open are spoken, unless you ask for more: `/speech #cats on` speaks all of #cats. `/chanset` has the same for the open buffer, and `/network set speech off` turns off a network.

### How it is worded

`/format list` lists the presets for speech, and `/format speech 2` takes one, such as with the word "mention" first or only the message. `speech_format.message` and the others that begin with `speech_format` let you write your own. `/set timestamp_speech after` puts the time after the message, and `none` leaves it out.

### When a lot is said at once

`/set speech_summary on` reads the first messages of a busy channel and then counts the rest. `speech_busy_count` and `speech_busy_seconds` say when that begins. `/hush` stops what is being spoken.

## Sounds

More than 70 events have a sound. `/set sounds off` turns all of them off, and `/set sound_volume 30` changes how loud they are.

<!-- linux -->
Sounds come through PipeWire, PulseAudio or ALSA, whichever works. `/set sound_system` chooses one, and `/set sound_device` the device by its name.
<!-- /linux -->

<!-- mac
SoX plays them, which Homebrew installs with AppleCat. `/set sound_device` chooses another device than the usual one, by its name.
-->

If that device is missing, Alt+S tells you once. Sounds can go to the usual device until yours is back. AppleCat checks again when a sound plays, at most once every five seconds.

- `/set sound.join off` turns off one event, and `/set sound_file.join ~/Sounds/door.wav` gives it a file of your own.
- `/set sound.switched_private on` turns on one for going to a private chat, `sound.switched_encrypted` is for an encrypted one, `sound.switched_channel` is for a channel, `sound.switched_shared` for a buffer with several channels, `sound.switched_status` for a Status window, `sound.switched_window` for a buffer of your own without a channel, and `sound.switched_back` for going back to where you were with Alt+Z or Alt+Q. They are off at first. `sound.switched` is for any other buffer, and plays for those as well when you turn only that one on. `sound.switched_item` is for going to the next channel in the same buffer, and `sound.switched_split` for going to another split.
- `/soundprofile` lists the profiles, which say what is on: Default, Essentials, Conversations, Channels, Comings and goings, or Everything. `/soundprofile Essentials` uses one, and `/soundprofile save Night` keeps what is on now as your own.
- `/soundtheme` is for what the sounds sound like. [Making a sound theme](sound-themes) has how to make one.
- `/set sound_background off` plays none while AppleCat is in the background.

When a lot happens at once, sounds are held back. Different ones can play together, up to four at once, and `/set sound_flood_together` changes how many. `/set -section sound_flood` lists all settings for that.

### Sounds of people

Someone can have a sound of their own for their messages:

- `/personsound ann private` uses AppleCat's sound for a private message for ann.
- `/personsound ann ~/Sounds/ann.wav` uses a file.
- `/personsound ann meow -private` plays it only for ann's private messages. meow is one that you added with `/own_sounds add ~/Sounds/meow.wav`.
- `/personsound` lists all of them, and `/personsound ann off` removes one.

AppleCat keeps copies of the files that you add, so they still play when the files are gone.

## Notifications

<!-- linux -->
They are for mentions, private messages and more. They go to your desktop or to Fenrir, by where you are, and [With a screen reader](screen-readers) says how to choose that. `/set notify_through terminal` leaves them to your terminal, where it can show them, and `/set notify_through bell` only rings its bell.
<!-- /linux -->

<!-- mac
They are for mentions, private messages and more. They are those of macOS, or of your terminal over SSH, and [With a screen reader](screen-readers) says how to change that. `/set ssh_sounds` says what you get for sounds over SSH.
-->

`/notifications status` says what you are notified of and where that goes, and `/notifications test` sends one after five seconds. `/set notifications off` turns them off. `/set notify_` lists what each of them is for, such as `notify_kicks` and `notify_friends`.

## Quiet

- **`/dnd`** turns Do not disturb on or off, which holds back speech, sounds and notifications. `/dnd 1h` is for an hour, `/dnd hours 22:00-07:00` for every night, and `/dnd allow ann` always lets ann through.
- **`/alerts off`** is for one buffer, mentions too. `/alerts off 2h` is for two hours. `/sounds`, `/speech` and `/notifications` are for one of the three.
- **`/filter free coins`** hides messages with that in them. `/filter -here` and a text is only for this channel.
- **`/speechfilter`** and a text shows them, and only leaves out the speech.
- **`/buffer hidelevel JOINS PARTS QUITS`** hides who comes and goes in this channel. `/set smart_filter on` hides it everywhere for people who said nothing lately, and `/set group_traffic on` puts several in one line, which `/unfold` writes out.
- **`/ignore ann`** hides what ann writes.
