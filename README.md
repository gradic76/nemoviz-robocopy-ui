# Nemoviz Robocopy UI

**English** · [Hrvatski](README.hr.md) · [Srpski](README.sr.md)

Nemoviz Robocopy UI is a graphical interface for **Robocopy**, the Windows console program. It was made to simplify copying, without writing commands or batch files full of paths, arguments and switches. It is just as useful to blind users as to the rest of the world's population.

You choose the source and the destination, the copy mode and a few options; the program builds the command, runs it and at the end tells you in plain words what happened.

## Accessibility

The program is made for use with a screen reader (JAWS, NVDA), and everything works from the keyboard. The window is an ordinary Windows dialog: every control has a name, and shortcuts are announced through underlined letters.

## Download

**[Download Nemoviz Robocopy UI (zip)](https://github.com/gradic76/nemoviz-robocopy-ui/releases/latest/download/Nemoviz-Robocopy-UI.zip)**

The link always leads to the latest version. Older versions are on the [Releases](https://github.com/gradic76/nemoviz-robocopy-ui/releases) page.

The program is a single file and is not installed: unzip it anywhere and run `Nemoviz Robocopy UI.exe`. It remembers no settings, so to remove it, delete that file.

You need:

- Windows 10 or 11, 64-bit;
- .NET Framework 4.8, which Windows 10 and 11 already have.

The program is not digitally signed, so on the first start Windows SmartScreen may report an unknown publisher. Choose More info, then Run anyway.

## How to use it

- **A, source** (Alt+A): the folder to copy from. **Choose source** (Alt+O) opens the Windows folder picker.
- **B, destination** (Alt+B): the folder to copy to; if it does not exist, it will be created. **Choose destination** (Alt+E).
- **Mode**: copy with subfolders, only the top folder, mirror (the destination becomes an exact copy of the source and extras are deleted) or move.
- **What to copy**: content with attributes and times, also permissions, or also the owner (that needs an administrator).
- **Retries**, **Wait** and **Threads**: behaviour with locked files, and speed.
- **Simulation**: copies and deletes nothing, only shows what would happen. Good before mirroring.
- Other check boxes: resume large files, skip newer files at the destination and links to other folders, leave out hidden and system files, save the log in Documents\Robocopy.
- **Leave out folders** and **Leave out files**: names, paths or wildcards, separated by semicolons.
- **Command**: the command that will run, for checking and copying.

Buttons at the bottom:

- **Confirm** (Alt+C) starts copying. Mirroring and moving ask for confirmation first.
- **Stop** (Alt+T) stops the copying in progress.
- **Help** (Alt+H) opens a menu: Help (F1), Check for updates, What's New, About.
- **Exit** (Alt+X) closes the program. Esc does not close the window, so it cannot be closed by accident.

Copying progress is shown in the window title, and at the end a summary gives the number of copied, skipped and failed files, with an offer to open the log.

## Languages

The interface is in Croatian, English and Serbian, Latin and Cyrillic. The language follows the Windows language; for other languages the program is in English.

## Building from source

C# on .NET Framework 4.8, with no extra libraries. `bash gradi.sh` builds the program with csc from Visual Studio; the path is set at the top of the script.

## Licence and authors

Free software under the GNU General Public License, version 3 ([LICENSE](LICENSE)).

Design and project: Nemoguća vizija · Coding: Claude (Anthropic) · [nemoviz.org](https://nemoviz.org)
