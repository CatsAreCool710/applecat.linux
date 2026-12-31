# Networks

Three commands do everything here: `/network`, `/server` and `/channel`. A word after them says what to do, options with a dash come next, and the name comes last. A value with spaces goes in quotes.

## Adding one

- `/network add -nick ann -realname "Ann Cat" Example` adds a network.
- `/server add -network Example irc.example.org +6697` gives it a server.
- `/channel add #cats Example` joins a channel there whenever it connects.
- `/connect Example` connects.

`/network add Example irc.example.org` does the first two in one. `/connect irc.example.org` alone adds a network for that server and connects.

An address can be typed in any usual way: `irc.example.org`, `irc.example.org:6697`, `irc.example.org/+6697`, or a link such as `ircs://irc.example.org`. Without a port it is 6697, and the connection is encrypted unless you say `-notls`.

## Changing one

- `/network list` lists your networks, and `/network list Example` what is set for one. `/set networks_used_only on` leaves out those that came with AppleCat and that you don't use.
- `/network modify -nick bob Example` changes something.
- `/network modify -auto Example` connects to it whenever AppleCat starts, and `-noauto` doesn't.
- `/network modify -color blue Example` marks it with a color.
- `/network remove Example` removes it. Its history stays, unless you add `-history -yes`.

A network can also have its own speech, sounds, messages and more. `/network set` lists what there is for the one you are in, `/network set quit_message Good night` changes one, and `/network set -network Example` and a setting does so for another. What you leave as it is follows the settings for everything.

`/help network`, `/help server` and `/help channel` have all options.

## Several servers

A network can have more than one server. When the first can't be reached, AppleCat tries the others in turn. `/server add -network Example irc2.example.org` adds one, `/server list Example` lists them, and `/server modify -first irc2.example.org` makes it the one that is tried first. Each has its own port and encryption, and can have its own password with `-password`, and only IPv4 or IPv6 with `-4` or `-6`.

## Channels to join

A channel that you join with `/join` or a link is for now: AppleCat doesn't join it again at the next start. After a lost connection, you are back in all the channels that you were in. Those in the network's list are joined every time it connects, and `/chanset join_on_connect on` puts the open one there.

`/set autojoin_joined on` has every channel that you join stay in the list until you leave it.

- `/channel list` lists them all.
- `/channel add #cats Example KEY` adds one, here with its key.
- `/channel add -noauto #cats Example` keeps it without joining it.
- `/channel add -bots "*!*@bots.example.org" -botcmd "msg $0 op PASSWORD" #cats Example` writes to a bot after joining, when it is there. `$0` is its nick.
- `/channel remove #cats Example` takes it from the list.

`/network modify -autosendcmd "msg bot hello; wait 2000; join #cats" Example` runs commands after connecting. Those commands are kept with your passwords.

## Importing your networks

Look for the file with the list of servers. Look in `~/.config`, or in a folder whose name begins with a dot in your home folder. If the file you choose has no networks, AppleCat can point out a list of servers in the same folder. Highlights, aliases and ignored people stay behind.

`/import FILE` reads the settings files of common IRC programs and a phone's backup. It adds the networks that you changed something in, with their nicks, logins, channels and passwords, as far as the file has them. Networks that connected by themselves there do it here too, and connect right away.

- `/import -list FILE` only shows what is in it, and which of it you have already.
- `/import -all FILE` adds the networks that came with the program too.
- `/import -network Example FILE` adds only one.
- `/import -noconnect FILE` connects to none of them yet, and `-connect` to all.

A network that you have already isn't added a second time. It gets what it lacks, such as channels, servers or a password, and what you set yourself stays.

If you use ZNC or soju there, on this computer or anywhere else, AppleCat uses it too and doesn't go around it. A network that you reached directly before goes through the bouncer from then on, with its channels and history. This also works when your bouncer is listed as a server of the network itself, as long as it has your login. AppleCat asks once whether to trust the bouncer's own certificate, if it has one.

When AppleCat can't tell what a server in the file is, it doesn't import that network yet and asks. Type the command again with your answer:

- `/import -bouncer znc.example.org FILE` says that it's your bouncer.
- `/import -server irc.example.org FILE` says that it's one of the network's own servers.
- `/import -apart irc.example.org FILE` keeps it as a network of its own.
- `/import -without irc.example.org FILE` leaves it out.

It also asks before an encrypted network goes through a bouncer without encryption.

Some things don't come along, and AppleCat says so each time. A server whose address has nothing in common with the network isn't added to it, unless you say that it's one of its own. Passwords for an encrypted server aren't used for one without encryption, and an encrypted network never goes through a bouncer without encryption by itself, unless that is on your computer or at home.

From a file that has `servers = (` and `chatnets = {` in it, everything about networks, servers and channels comes along. That is also commands on connecting and after joining, bots to wait for, channels that aren't joined by themselves, your modes, how fast to send, the IP version and your certificate, which AppleCat copies. Only commands that tell the network something come along, such as `/msg` and `/mode`, as such a file could be from someone else and others could start programs. AppleCat tells you when it left some out. From other files, commands on connecting stay behind too.

## Logging in

- **SASL password** is the usual way: `/network modify -sasl_username ann -sasl_password PASSWORD Example`. AppleCat logs in before it joins anything.
- **NickServ password** is for networks without SASL: `/network set login` lists the ways, and changes which one is used.
- **A certificate** needs no password. `/certificate make` makes one for the network you are in. Connect again, log in, and type `/certificate add` to tell your account about it.

`/network register -email ann@example.org -password PASSWORD` makes an account on the network you are in, with the server itself or with NickServ, and `/network verify CODE` finishes it with the code you were sent. AppleCat logs in to it from then on.

## Encryption on the way

AppleCat connects with TLS unless you turn that off for a server. If a server's certificate has expired, is for another server or isn't signed by anyone your computer trusts, AppleCat doesn't connect. It tells you why, and asks whether to trust that one certificate. `/certificate trust` trusts the one that was just refused, and `/certificate trust FINGERPRINT` the one with that fingerprint, and no other. `/certificate trust none` goes back to the usual check. AppleCat doesn't ask whether a certificate was taken back before it runs out, since the question would tell others which servers you use.

## How it connects

These are for all networks, and `/network set` can have another value for one:

- `/set ip_version prefer_ipv4` tries IPv4 first. The others are `any`, `prefer_ipv6`, `ipv4` and `ipv6`.
- `/set ipv4_fallback off` doesn't go over to IPv4 by itself after a connection over IPv6 broke.
- `/set reconnect_tries 10` gives up after ten tries. `reconnect_seconds` and `reconnect_longest` say how long it waits between them.
- `/set rejoin_channels` says which channels are joined after a lost connection.

For a proxy, set `proxy_address`, `proxy_port` and `proxy_kind`, and `/set proxy on`. All networks go through it then, and what AppleCat gets from the web. `/network modify -proxy_address proxy.example.org Example` gives one network its own, and `/network set proxy off` none.

Changes count from the next connection. `/reconnect` makes one now, and `/help connecting` has more.

## Several networks

They can all be connected at once. Ctrl+X goes to the next one, and in the status buffer it says which network your commands go to. `/lag` says how slow the connection is, and `/lag -all` that of all networks.

`/allserv /away Lunch` runs a command on every connected network, and `/allchan /topic` in every channel of this one.

## Bouncers

A bouncer, such as ZNC or soju, stays connected while your computer is off and keeps what you miss. [Bouncers and Ergo](bouncers) has how to use one.
