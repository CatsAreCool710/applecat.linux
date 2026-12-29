# Running a channel

`/topic` shows the topic, and `/topic Welcome to the cats` changes it. With a space and Tab after `/topic`, the topic there is goes into the line, to change a part of it. `/mode` shows the modes, and `/mode +m` sets one.

    /op ann
    /voice bob
    /kick ann Please calm down

`/deop`, `/devoice`, `/halfop` and `/dehalfop` do the rest.

## Bans

A ban can be for a host, a nick, an account or a whole domain, and for a time or for good. A ban for a time is lifted by AppleCat, so it has to be connected then.

    /ban -time 30m ann
    /kickban ann Enough
    /unban ann

`/set ban_type` says what a ban goes by when you don't, and `custom` takes the parts you name, as in `/set ban_type custom nick domain`. With `kick_first_on_kickban`, `/kickban` kicks first. `/knockout ann` bans ann for five minutes and kicks, and `/mute -time 10m ann` lets ann stay and read until `/unmute ann` or the time is over.

A wildcard stands for everyone who fits. More than six people need `-yes`, or what `max_wildcard_modes` says.

    /kick spam* Enough
    /voice -yes *

`/bans` lists the bans with numbers, and `/unban 2` removes the second. `/bans ann` shows only those that keep ann out. The same goes for:

- `/quiets`, for who is muted
- `/exceptions`, for who can join in spite of a ban
- `/invites`, for who can join without an invitation

`/wall` writes to the other ops only.

## Joining

`/invite ann` invites ann to this channel, and `/invite` alone lists who invited you. `/cycle` leaves a channel and joins it again.

`/set -section channels` lists what happens when you join one, or are invited, such as `focus_joined`, `join_on_invite` and `names_on_join`. A channel that is joined on connecting is also joined when someone invites you to it. One that is unavailable for now, as after a netsplit, is tried again every five minutes. `/rmrejoins` stops that. `/set rejoin_after_kick on` joins once more after a kick.

## Leaving

`/part` leaves a channel and closes it. `/part -keep` leaves it open to read, and `/set keep_left_channels on` makes `/part` always do that. `/partall` leaves every channel of the network. `/chanset join_on_connect off` doesn't join it any more when you connect.

## Services

ChanServ keeps a channel yours while you are gone. `/cs help` tells what it can do on your network.

## Server operators

For the people who run a network, `/oper` and the commands under Server operators in `/help` are there. `/buffer new notices SNOTES` makes a buffer for all server notices, and `/set notices_` lists where each kind of them goes, such as `notices_kills` and `notices_connections`. UnrealIRCd says what each notice is about, and AppleCat goes by that. Other servers only have words for it, so there it can be wrong at times.
