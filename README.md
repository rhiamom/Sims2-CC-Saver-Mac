# Sims 2 CC Saver for Mac

When *The Sims 2* packages a lot to a file, it can **remove the custom content
used on that lot from your Downloads folder**. For example, packaging a house that
uses a CC porch fence can make the fence's mesh file disappear, and the fence
then shows up broken or missing everywhere else.

Sims 2 CC Saver protects your Downloads while you play. Start the game from CC
Saver instead of from the Dock. When you quit, CC Saver shows you any CC the game
removed and puts it back with one click.

It's for the Aspyr **Sims 2 Super Collection** from the Mac App Store (Intel and
Apple Silicon, macOS 10.15 or later).

## How it works

1. **Click Play The Sims 2.** CC Saver makes an instant safety copy of your
   Downloads folder and checks that it's complete. The copy uses the Mac's APFS
   cloning, so it takes a moment and almost no disk space. If the copy can't be
   made, CC Saver doesn't start the game, and it tells you why.
2. **Play as usual.** Package lots, build, download. CC Saver waits.
3. **Quit the game.** The window says *"The Sims 2 has closed…"*. Wait a few
   seconds while CC Saver makes sure the game has fully quit.
4. **Check the list.** If nothing was removed, you'll see *"All your CC is still
   there."* If files were removed, they're listed with ticks. Untick any you
   deleted on purpose, then click **Put Them Back**.

Files you **moved or renamed** while playing aren't listed. CC Saver compares the
files' contents as well as their names, so it can tell a moved file from a
missing one.

The game also lets you delete CC from the catalog, and CC Saver can't tell that
apart from the packaging problem. That's why it asks before putting anything back,
and why every file starts ticked: untick only the ones you meant to delete.

## The first time: macOS permission

Your Downloads folder lives inside the game's own storage, so macOS needs your
permission before CC Saver can copy from it.

When CC Saver asks, click **Open System Settings**, turn on **Sims 2 CC Saver**
under **Privacy & Security › Files and Folders**, then click **Try Again** in CC
Saver.

macOS may also show a small notification in the top-right corner of the screen.
It's easy to miss, and clicking it may just dismiss it, so use the button
instead. macOS asks only once. If you turned the permission off, turn it back on
in the same place in System Settings.

## What CC Saver never does

- It never deletes, moves, renames or overwrites anything in the game's folder.
  The only thing it ever does there is **add back** a missing file, plus any
  folder that file needs.
- If something is already where a file used to be, that file is left alone and
  CC Saver tells you so.
- It removes its own safety copies only: automatically once everything is back,
  or after asking you if it finds old ones.

## Good to know

- **Always start the game from CC Saver.** If you open it from the Dock, there's
  no safety copy, so nothing can be put back.
- **If CC Saver or your Mac crashes** while the game is open, CC Saver offers to
  check the next time it opens.
- **If you untick files**, the safety copy is kept until the next time you play,
  in case you change your mind. Before the next game, CC Saver offers to show
  those files again.
- **Changed files**: a file that's still there but has different contents is
  listed for your information only. CC Saver never overwrites files.
- **Duplicates**: if two identical copies of a file were in Downloads and the game
  removed one, it isn't listed, because the contents are still there.
- **Downloads on another drive**: the instant safety copy only works when
  Downloads is on the same drive as your home folder. If it isn't, CC Saver
  tells you and doesn't start the game.
- **Links**: if Downloads contains aliases or symbolic links to folders elsewhere,
  the files they point to aren't protected.
- CC Saver finds Downloads the same way Clean Installer and the other Sims 2 Mac
  tools do (`~/Library/Application Support/Sims2Tools/paths.json`). If it can't,
  it asks you to choose the folder.
- Safety copies and a log of every session are kept in
  `~/Library/Application Support/Sims2CCSaver`. **Show Log** in the window opens it.

## Building from source

Requires the .NET 8 SDK.

```sh
dotnet build -c Release
dotnet run --project CCSaver.App -c Release
```

`release.sh <version>` builds, signs and notarizes the universal `.app` and
`.dmg` (needs the developer's signing identity).

`CCSaver.SmokeTest` tests everything on dummy folders with a fake game, never your
real Downloads:

```sh
tests/make-fake-game.sh /tmp/ccs            # builds /tmp/ccs/FakeSims2.app
dotnet run --project CCSaver.SmokeTest -- /tmp/ccs/work /tmp/ccs/FakeSims2.app
```

`dotnet run --project CCSaver.SmokeTest -- dryrun <folder>` is a read-only
rehearsal on your real Downloads. It makes a safety copy in `<folder>`, checks
it, and compares it with Downloads, but never writes to Downloads.

To point the app at test folders, set `CCSAVER_DOWNLOADS`, `CCSAVER_GAME_APP`
and `CCSAVER_DATA`.

## Credits and licence

- Sims 2 CC Saver and icon © 2026 GramzeSweatshop (Rhiamom). The icon is drawn
  by `packaging/icon/make-icon.swift`.
- Built with [Avalonia](https://avaloniaui.net) and the .NET Community Toolkit
  (both MIT licence).

GNU General Public License, version 3. See `LICENSE`.
