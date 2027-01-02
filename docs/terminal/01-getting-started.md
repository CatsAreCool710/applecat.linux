# Getting started

`applecat-cli` is AppleCat for the terminal, on a text console, in a terminal window or over SSH. Everything in it is done with commands and keys.

## Installing

<!-- linux -->
On Arch Linux, there are packages for the terminal version alone, for the desktop version, and for both together. They are in [applecat-pkgbuilds](https://github.com/CatsAreCool710/applecat-pkgbuilds). For other systems, the [releases](https://github.com/CatsAreCool710/applecat.linux/releases) have an archive to unpack. Look under **Assets** for `applecat-cli`. The name ends in `x86_64.tar.gz` for x86-64 or `aarch64.tar.gz` for Arm64. The downloads need glibc 2.34 or later. For Alpine Linux or Void Linux with musl, use a build made for musl.

Packages built from source for the system's .NET use the system's SQLite. The downloads include SQLite. Searching the history needs SQLite with FTS5.
<!-- /linux -->

<!-- mac
On a Mac, it comes with [Homebrew](https://brew.sh):

    brew install catsarecool710/applecat/applecat-cli

Homebrew also installs what it needs: Readline for the line you type in, SoX for the sounds, and libotr for Off-the-Record chats. It is for Macs with Apple silicon.

It has nothing to do with the AppleCat app for the Mac, which has windows. Each has settings, history and passwords of its own, and both can run at the same time. `/backup create` in one and `/backup restore` in the other takes them along.
-->

If IRC itself is new to you, [IRC basics](irc-basics) explains the words and the few commands that everybody uses.

<!-- linux -->
If you unpack an update, the version in the folder name changes. Start the new copy and change any shortcuts that still point to the old folder.
<!-- /linux -->

## Removing AppleCat

<!-- linux -->
Quit AppleCat with `/quit`, then remove its package or the folder you unpacked.

Removing the program leaves your settings and history in `~/.local/share/applecat`, or in `$XDG_DATA_HOME/applecat` if you set that. If you used `--data`, they stay in the folder you chose. Text logs usually stay in AppleCat logs in Documents. Files you received usually stay in Downloads. The key to your saved passwords stays in the keyring of your desktop, if you have one. To delete it, open the program for that, such as Passwords and Keys or KWallet Manager, and delete the entry AppleCat. A backup with a password of its own doesn't need it. Check the folders you chose before deleting anything.

## Checking a download

GitHub signs which project, workflow and commit made each download, so you can find out whether a file is really from there before you start it. With the [GitHub CLI](https://cli.github.com), type this in a terminal, with the name of the file in place of `FILE`:

    gh attestation verify FILE --repo CatsAreCool710/applecat.linux --signer-workflow CatsAreCool710/applecat.linux/.github/workflows/dev.yml --source-ref refs/heads/dev

It says that the verification succeeded, or that it failed. When it failed, don't start the file.

That is for development builds. For a release, put `release.yml` in place of `dev.yml`, and `refs/heads/main` in place of `refs/heads/dev`.

The packages for Arch Linux whose names end in `-bin` need none of this. They compare the download with a checksum, which is only put there when the signature is right.
<!-- /linux -->

<!-- mac
Quit AppleCat with `/quit`, then type `brew uninstall applecat-cli`.

Your settings, history and passwords stay in `~/Library/Application Support/applecat-cli`. If you used `--data`, they stay in the folder you chose. Text logs are in AppleCat logs in your home folder, and files you received in Downloads, unless you chose other folders. Delete these yourself if you don't want them any more.
-->

## The first start

Type `applecat-cli`. AppleCat asks two things:

1. **Your nick.** Others see it, so it need not be your real name. If you only press Enter, you are guest with a number. If most networks would refuse the one you type, AppleCat asks whether to use it anyway.
2. **Whether you use a screen reader.** With yes, it leaves out the status bar and the lists of buffers and nicks at the sides. Alt+S says what is in the status bar.

Escape leaves a question, and a command does too. `/setup` asks both again. Changing your nick there changes it for the next connection on every network that used the old one. Networks with a nick of their own keep it. `/nick ann` changes your nick, and `/set screen_reader on` or `off` changes the second answer.

## What is on the screen

AppleCat takes the whole screen. From top to bottom, there are:

- the top line, with the topic of the channel, or who a private chat is with
- the messages of the open buffer
- the status bar
- the line you type in, which begins with where you are

When you leave, what was there before comes back. If you would rather have new messages only written above the line you type in, type `/set terminal_layout plain`. [How it looks](look) has more about both.

## Joining a network

`/network list` lists the networks that AppleCat knows. `/connect` and a name connects to one, and `/join` joins a channel:

    [(status)] /connect Libera.Chat
    [(status)] /join #cats
    [#cats] Hello!

`/connect irc.example.org` works for a server that isn't in the list, and adds it. `/list cats` shows the channels with cats in their name or topic, with numbers. Type the number of one to join it.

To connect to a network whenever AppleCat starts, type `/network modify -auto Libera.Chat`. [Networks](networks) has the rest.

## Finding your way

<!-- linux -->
You start in the status buffer, which is always number 1. Each channel and private chat gets a buffer of its own. Alt+1 opens the first, Alt+2 the second and so on, and Alt+A goes to the next one with something unread. [Buffers](buffers) has more.
<!-- /linux -->

<!-- mac
You start in the status buffer, which is always number 1. Each channel and private chat gets a buffer of its own. Alt+1 opens the first, Alt+2 the second and so on, and Alt+A goes to the next one with something unread. [Buffers](buffers) has more.

**Alt is the Option key.** Most terminals on a Mac use it for special letters until you change that. In Terminal, turn on **Use Option as Meta Key** in the settings under Profiles, Keyboard. In iTerm2, it is **Left Option Key: Esc+** under Profiles, Keys.
-->

- `/help` lists the commands, and `/help join` explains one.
- `/set` lists the settings, `/set speech` those with speech in their name, and `/set NAME VALUE` changes one. AppleCat saves by itself.
- `/shortcuts`, or Alt+K, lists the [keys](keys).
- `/guide` opens this guide, and `/guide networks` one chapter of it.

## Your account

Most networks let you register your nick, so that nobody else can use it. On the network, type this with your own email address and password:

    /network register -email ann@example.org -password PASSWORD

AppleCat logs in by itself from then on. If the network sends you a code, `/network verify CODE` finishes it. If you have an account already, this tells AppleCat about it:

    /network modify -sasl_username ann -sasl_password PASSWORD Libera.Chat

What you type after such a command isn't kept in what Up brings back.

## Leaving

`/quit` disconnects from every network and leaves AppleCat. `/disconnect` leaves only the network you are in.

## If something doesn't work

[Troubleshooting](troubleshooting) has the usual reasons, and how to report a problem. [With a screen reader](screen-readers) says what AppleCat does with yours.
