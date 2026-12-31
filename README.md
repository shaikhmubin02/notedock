<div align="center">

# NoteDock

**A quick-notes panel, one double-tap of Ctrl away.**
Tap, type, move away. That's the whole product.

[![License: MIT](https://img.shields.io/badge/License-MIT-black.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-black.svg)]()
[![Size](https://img.shields.io/badge/binary-82%20KB-black.svg)]()
[![Dependencies](https://img.shields.io/badge/dependencies-none-black.svg)]()

</div>

---

![NoteDock on the desktop](docs/hero.jpg)

## Why

Every note app wants to be your second brain. This one wants to be a sticky note.

- **Two taps of Ctrl** and it is in front of you. Nothing else on the machine uses that.
- **82 KB.** One executable. No installer, no runtime to download, no service, no account, no network.
- **Zero dependencies.** Compiles with the C# compiler that already ships inside Windows.
- **Your notes are `.txt` files** in a normal folder. Open them in Notepad. Grep them. Sync them. Delete the app and they're still there.
- **Asleep when closed.** 0 ms of CPU while the panel is shut.
- **Opens in ~60 ms**, in a single frame.
- **Sits where you want it** — on a screen edge, floating in the middle, or full screen.
- **Follows your Windows light/dark setting**, live, in Apple's system palette.

## Install

**Download** the latest `NoteDock.exe` from [Releases](https://github.com/shaikhmubin02/notedock/releases), double-click it, done. A tab appears on your right screen edge and an icon in the tray. Double-tap `Ctrl` to open it.

**Or build it yourself** — there is genuinely nothing to install first:

```
git clone https://github.com/shaikhmubin02/notedock.git
cd notedock
build.cmd
```

`build.cmd` calls `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, which is part of the .NET Framework that ships with Windows. No SDK, no NuGet, no MSBuild.

Then open **Settings** (the gear in the panel) and turn on **Start with Windows**.

## Writing

NoteDock stores plain text but never shows you the markup.

| You type | You see | On disk |
| --- | --- | --- |
| `- ` then text | a real bullet | `- text` |
| `[] ` then text | a real tick-box | `[ ] text` |
| `# ` then text | a large heading, the `#` disappears | `# text` |
| `## ` then text | a smaller heading | `## text` |

- **Click a tick-box** to tick it. Completed lines go grey.
- **Enter** on a bullet or tick-box starts another. Enter on an empty one ends the list.
- **Paste is always plain text** — no fonts, colours or tables can sneak into your `.txt`.

### Slash commands

Type `/` anywhere for a Raycast-style palette. Arrow keys, Enter, or click.

<div align="center">
<img src="docs/slash-light.png" width="300" alt="Slash command palette">
</div>

`/text` `/todo` `/bullet` `/h1` `/h2` `/h3` `/divider` `/date` `/time`

`/h1`-`/h3` change the heading on the line you are on, whatever it is now, and
`/text` (also `/p`) turns a heading back into an ordinary line.

## Notes and titles

The title in the header is the note's **name**, and it is completely independent of the
body — typing in a note never rewrites the header above it. Click the title or press
`F2` to rename; the file on disk is renamed to match when you press Enter or click away.

`Scratch` is always the first tile: the throwaway pad. It can't be renamed or deleted.

## The dock

<div align="center">
<img src="docs/panel-dark.png" width="300" alt="NoteDock dark theme">
</div>

Tiles magnify as you sweep across them, and the dock narrows to hug however many notes
you have. **Drag a tile** to reorder it — the order is remembered. When you have more
notes than fit, the extras collapse behind a `…` tile.

## Keyboard

| | |
| --- | --- |
| `Ctrl` `Ctrl` | **Open / close, from any app.** Tap Ctrl twice |
| `Ctrl` `Alt` `N` | Open / close, the same thing as a chord |
| `Ctrl` `Alt` `Shift` `N` | New note, from any app |
| `Ctrl` `Alt` `H` | Hide / show the edge tab, from any app |
| `Esc` / `Ctrl` `W` | Close |
| `F11` | Full screen on / off |
| `Ctrl` `N` | New note |
| `Ctrl` `D` | Delete note (recoverable in `_trash`) |
| `F2` / `Ctrl` `R` | Rename |
| `Ctrl` `S` | Save now |
| `Ctrl` `P` | Pin / unpin |
| `Ctrl` `Tab` / `Ctrl` `Shift` `Tab` | Next / previous note |
| `Ctrl` `PageDown` / `PageUp` | Next / previous note |
| `Ctrl` `1` … `Ctrl` `9` | Jump to note by dock position |
| `Ctrl` `Shift` `←` / `→` | Move note along the dock |

**Double-tap Ctrl** is the one worth learning: one key, hit twice, and nothing else on
the machine uses it. A tap only counts when Ctrl goes down and comes back up with nothing
pressed in between, so `Ctrl` `C` then `Ctrl` `V` does not open the panel. Turn it off in
Settings if you would rather not have a keyboard hook running.

The shortcut sheet in Settings lists only the shortcuts that apply to how NoteDock is set
up right now - no edge tab shortcut when the panel is not on an edge.

## Where the panel sits

| | |
| --- | --- |
| **Edge** | A tall panel welded to the left or right screen edge, with a grip you can hover. The default. |
| **Centre** | A 760x620 window floating in the middle of the screen. Nothing on screen when it is shut. |
| **Full** | Fills the screen, for when the note is the task. `F11` toggles it and drops back to where you were. |

Pick one under **Layout** in Settings. In every layout the writing column is capped at
700px and centred, so a full-screen note is still a column of text and not a 1920px line.

## Saving

Continuous, and deliberately paranoid:

- 250 ms after you stop typing
- **and** at least every 1.5 s while you keep typing — a pure debounce never fires during a long burst
- and again when the panel closes, loses focus, or quits
- **and once more on the way down if it ever crashes**, before the process goes — the
  stack lands in `notedock-crash.log` next to the executable

A crash still ends the process and still reports itself to Windows, deliberately: an app
that limps on quietly in a half-broken state is how a bug hides for two releases. It just
does not take your writing with it.

Deleting moves the file to a `_trash` subfolder. Nothing is ever destroyed.

## Settings

<div align="center">
<img src="docs/settings-light.png" width="300" alt="Settings">
</div>

The gear covers theme, layout, dock side, the edge tab, open-on-hover, double-tap,
pin, start-with-Windows, notes folder and shortcuts. Controls that cannot apply are not
shown: with the panel in the middle of the screen there is no dock side and no edge tab
to configure.

**Theme** defaults to **Auto**, which follows the Windows light/dark setting and switches
with it, live — pick Light or Dark to pin it instead. Rarer knobs live in `notedock.ini`
next to the executable — close NoteDock first, and delete the file to reset:

```ini
side=right          ; right | left - which edge, in the edge layout
layout=edge         ; edge | center | full
theme=system        ; system | light | dark - system follows Windows
lang=system         ; system | any code in the lang folder - system follows Windows
doubletap=1         ; 1 | 0 - tap Ctrl twice to open or close
heightratio=0.72    ; open height, as a fraction of the screen
tabheight=120       ; height of the closed tab, in pixels
showtab=1           ; 1 | 0 - with 0 the edge tab is invisible; the shortcuts still open it
animms=110          ; open transition in ms; 0 is perfectly instant
notesdir=           ; where the .txt files go; blank = Documents\NoteDock
```

**Show edge tab** turns the sliver at the screen edge off entirely, so NoteDock leaves
nothing on screen until you call it. `Ctrl` `Alt` `H` flips it from anywhere, and the
panel still answers a double-tap of `Ctrl` and the tray icon while it is hidden. The
centre and full layouts leave nothing on screen either way — there is no tab to hide.

## Languages

The interface ships in twenty languages — 简体中文, 繁體中文, English, 日本語, 한국어,
Español, Português, Français, Deutsch, Italiano, Русский, Українська, Polski, Nederlands,
Türkçe, Tiếng Việt, Bahasa Indonesia, हिन्दी, ไทย and العربية — and every one of them is a
file in the `lang` folder next to the executable. The gear's **Language** row lists
whatever that folder holds, so adding a language is adding a file, never a rebuild.

A file is one flat JSON object: the English string the panel asks for, then how it reads.
`_code` is what goes into `notedock.ini`, `_name` is the language's own name for itself and
`_order` is its row in the menu. Copy `en.json` to start — it is the whole key list:

```json
{
  "_code": "de",
  "_name": "Deutsch",
  "_order": 90,

  "Settings": "Einstellungen",
  "Saved": "Gespeichert"
}
```

Any line left out falls back to English, so a half-finished file still runs; a file that
does not parse is skipped and the rest still load. Language codes follow Windows' own
(`zh-hant`, `pt`, `sr-latn`), and `lang=system` picks the Windows language, region included
— a `zh-TW` system starts in 繁體中文.

## Where your notes live

```
C:\Users\<you>\Documents\NoteDock\
```

On first run it seeds **Scratch**, **To-do**, **Ideas** and **Links**, then records a
marker so that deleting them keeps them deleted.

Files are UTF-8 without a BOM. Notepad and VS Code read that correctly. PowerShell 5.1's
`Get-Content` guesses ANSI and will show `â˜` for tick-boxes — that's PowerShell, not the
file. Use `[System.IO.File]::ReadAllText($f, [Text.Encoding]::UTF8)`.

## How it works

A few decisions worth knowing if you're reading the source:

- **The window is never animated.** WPF drives a `Window.Left` animation off the dispatcher and burns the whole timeline in a frame or two — you get a stutter then a pop. NoteDock places the window in one `SetWindowPos` and animates only a `RenderTransform` on the content, which the render thread composites.
- **Closed means asleep.** The panel is `Visibility.Collapsed` while shut, so an idle NoteDock measures and renders nothing.
- **Mouse-leave is polled, not evented.** WPF loses the enter/leave pair when the window resizes out from under the cursor, so a 120 ms cursor poll runs — but only while the panel is open.
- **Heading markers live on `Paragraph.Tag`**, not in the visible text, which is how `#` can vanish from the screen and still be in the file.
- **Saving never renames.** The filename is owned by the title field alone. An earlier version derived it from the body on every save, which renamed the file several times a second while you typed.

Everything is one file, [`NoteDock.cs`](NoteDock.cs), about 2,000 lines of WPF with no XAML.

## Contributing

Issues and PRs welcome. The bar is low and the codebase is one file.

- Keep it dependency-free — it must still build with stock `csc.exe`.
- Keep the notes plain `.txt`. Anything that can't round-trip through Notepad doesn't belong.
- Keep it fast. If it makes an idle NoteDock do work, it needs a good reason.

Set `NOTEDOCK_DEBUG=C:\path\to\log.txt` to log save failures.

## License

[MIT](LICENSE)
