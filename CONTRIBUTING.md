# Working on AppleCat for Linux

## Setting up

You need the .NET 11 SDK. After cloning, run this once:

```sh
scripts/setup-dev.sh
```

It turns on the hooks, switches to `dev` and gets the libraries. The hooks also use [gitleaks](https://github.com/gitleaks/gitleaks) and [shellcheck](https://www.shellcheck.net) when they are installed.

It can be built on Windows too, where the tests run in WSL.

## Where things go

The repositories, each with the next as a submodule:

- **`applecat.linux`**: what only Linux has.
  - `src/AppleCat.Linux`: what both versions share, such as passwords, notifications and sounds.
  - `src/AppleCat.Forms`: what the windows of every system have in common, without any toolkit: forms and pages for the settings and dialogs, menus, shortcuts, how a message is put together, and how the message box behaves. The Mac version has a copy.
  - `src/AppleCat.Gtk`: the version for the desktop. It only shows what the others decide. Building it needs nothing else, but the guide and other pages to read are only web pages where WebKitGTK is installed: webkitgtk-6.0 on Arch Linux, libwebkitgtk-6.0-4 on Debian and Ubuntu, webkitgtk6.0 on Fedora.
  - `src/AppleCat.Terminal`: the version for the terminal. Its guide is in `docs/terminal`, and that of the desktop in `docs/guide`.
- **`applecat.core`**: everything AppleCat does apart from its windows: conversations, settings, history, commands, sounds, what is spoken and in what words. No interface code and no code for only one system. The Windows version uses it too.
- **`applecat.irc`**: IRC itself. It knows nothing about AppleCat.

The plugins, scripts and website have their own repositories, `applecat-plugins`, `applecat-scripts` and `applecat-site`.

If it can be tested without a window, it belongs in the core. If any IRC program could use it, it belongs in the IRC library.

A change in a library is committed in the library first, on its `dev`. Then the new commit of the submodule is committed in the repository that uses it.

To keep builds from taking the whole processor, `git config applecat.jobs 4` lets the scripts use four at a time. On Windows, `git config applecat.cores 0-3` says which processors the tests may use in WSL.

## Branches

- **`dev`** is where work happens. Larger changes get a branch from it, named for the change, such as `uploads`.
- **`main`** is stable. It only takes merges from `dev`, and only when `scripts/check.sh` passes and someone has used the result with a screen reader and without one.

## Commits

One change per commit, with its tests. The first line is a plain sentence of 72 characters at most that says what changes for someone, such as `Copy over SSH from the terminal` or `Keep the place in a list when it changes`. Then comes an empty line, and why it was changed and how it was tried.

A change that people would notice also gets a line in `CHANGELOG.md`, in the same commit: at the top of its heading, so that the newest comes first. A line that is only about one of the two programs begins with `Desktop: ` or `Terminal: `, and only that program shows it. The headings are Added, Changed, Removed, Fixed and Security, in this order. Fixed is only for what was wrong in a build that people could have.

## Checks

- **Before a commit:** not on `main`, no secrets, private files or build output, C# formatted, and a good message.
- **Before a push:** `scripts/check.sh`, which also builds without warnings and runs every test. `main` and `dev` can't be rewritten or deleted.

## Rules for the terminal

- In the plain layout, what was written stays as it is. New rows go above the line that is typed in. In no layout is that line written again for them.
- Everything others write goes through `Screen.Plain`, so that it can't command the terminal.
- Everything is a command. What only the terminal has is in the list in `TerminalApp.Actions.cs`, which gives it keys that can be changed.
- `System.Console` isn't used, and other programs get none of the terminal: .NET would change its settings.
- No code from other IRC programs. Specifications and observed behavior are fine.
- Names in examples and tests are reserved ones, such as `irc.example.org`. No real people, servers or passwords.

## Rules for the desktop

- Only GTK's own controls, and every one with a name.
- Each row of a list is one item with one text for a screen reader, which `RowsView` gives it.
- New messages never move the keyboard. Only the user does.
- What others write goes through `Markup`, so that it can't change how the window looks.
- What can be tested without GTK belongs in `AppleCat.Forms`.
- What people have saved goes on working. A setting, choice, action or name in a file stays, or what was saved is changed to the new one, with a test. `tests/AppleCat.Tests/saved-names.txt` has the names that are not from the core, and a test fails when one goes away. `APPLECAT_WRITE_NAMES=1` with the tests puts new ones in.

## Releases

Every push to `dev` that changes the program becomes a development build, `X.Y.Z-dev.N`, once the tests pass. The newest three stay on GitHub. `scripts/pack.sh` makes the same downloads here, on Linux, and `scripts/try-pack.sh` looks whether all of it is in its place, and asks the programs for their version. There is no installer: how AppleCat gets into a system is up to its package manager. Those who make a package install the folder `usr` of a download, or of what `scripts/pack.sh --system` makes, where each file is in its place already.

`CHANGELOG.md` is where every version's notes come from. `scripts/release.py check` says whether it is in order.

1. On `dev`: `python3 scripts/release.py X.Y.Z` dates the newest section and commits it.
2. `git switch main && git merge --no-ff dev && git switch dev && git merge --ff-only main && git push origin main dev`. The hook checks that `dev` has the merge before `main` goes up. GitHub tests it, builds it and publishes it with that section as its notes. The Arch packages follow within a few hours. For 0.1.0, also set the plugins and scripts in the site workflow of [applecat-site](https://github.com/CatsAreCool710/applecat-site) to `main`.
3. On `dev`, run `python3 scripts/release.py next X.Y.Z` with the version after it.

### Building a release again

Whoever wants to know that a download was made from this source can make it again and compare. The same commit gives the same files of AppleCat, in whichever folder it is built:

1. `git clone --recurse-submodules`, and `git checkout --recurse-submodules` with the tag of the version, such as `vX.Y.Z`.
2. The version of the .NET SDK that `global.json` names.
3. `APPLECAT_VERSION=X.Y.Z scripts/pack.sh`, on a computer with the same kind of processor. For a development build, that is `X.Y.Z-dev.N`.
4. Compare the archives with `sha256sum`. When they differ, compare the files in them, as another version of tar or gzip can pack the same files differently.

The clone has to come from GitHub, as the build takes the name of the repository and the commit from it. `scripts/packages.py` stops the build when a library isn't the one that the lock files name.

## License

Every source file starts with the notice of the GNU General Public License, version 3 or later. `scripts/headers.sh --add` writes it into new files, and the commit hook checks for it. What you contribute is under the same license.
