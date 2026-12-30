# Clypher

![Clypher, clipboard manager for Windows 11: keyboard-driven, encrypted, open source](clypher.jpg)

30 December 2026

Clipboard manager for Windows 11 by Hervé Thouzard with the help of Claude Code, inspired by [Ditto](https://github.com/sabrogden/Ditto).
Encrypted history, instant keyboard search, text transformations on paste.

WPF / .NET 10 application, encrypted SQLite database (SQLCipher), driven entirely from the
keyboard through a single window opened by a global shortcut.

## Installation

Download `Clypher.exe` from the [latest release](https://github.com/hervehobbes/Clypher/releases/latest)
and run it: Clypher starts in the notification area, and `Ctrl+Shift+V` opens the search window.
There is no installer, and .NET does not need to be installed. Requires Windows 11 x64.

The executable is not code-signed: Windows SmartScreen may warn on first launch. Each release
publishes its SHA-256 checksum.

---

## Contents

- [Clypher](#clypher)
  - [Installation](#installation)
  - [Contents](#contents)
  - [How it works](#how-it-works)
  - [Features](#features)
    - [Capture](#capture)
    - [Search](#search)
    - [Organization](#organization)
    - [Paste](#paste)
    - [Text transformation](#text-transformation)
    - [Transformation palette (`Ctrl+Enter`)](#transformation-palette-ctrlenter)
    - [Command palette (`Ctrl+Shift+P`)](#command-palette-ctrlshiftp)
    - [Privacy and security](#privacy-and-security)
    - [Deletion and trash](#deletion-and-trash)
    - [Import / export and statistics](#import--export-and-statistics)
    - [Appearance](#appearance)
    - [Language](#language)
  - [Keyboard shortcuts](#keyboard-shortcuts)
    - [List navigation](#list-navigation)
    - [Search and filters](#search-and-filters)
    - [Actions on selected entry](#actions-on-selected-entry)
    - [Window](#window)
  - [Settings](#settings)
  - [Data location](#data-location)
  - [Build and run](#build-and-run)
    - [Tests](#tests)
    - [Publishing a self-contained executable](#publishing-a-self-contained-executable)
  - [Architecture](#architecture)
  - [Out of scope](#out-of-scope)
  - [License](#license)

---

## How it works

Clypher runs in the background, with no visible window, as an icon in the notification
area. It listens to the Windows clipboard (`AddClipboardFormatListener`) and records every
copy into an encrypted database.

A global keyboard shortcut (**Ctrl+Shift+V** by default) or a double-click on the tray
icon opens the quick search window. This window is the **only** one of the application in
everyday use: search, navigation, filters, groups, tags, editing, deletion and pasting all
live there. You type, you arrow, you press Enter — the content is pasted into the
application that had focus, and the window disappears. It is built once and kept alive for
the whole session (hidden, never closed) — a hidden warm-up runs it once, invisibly, a few
seconds after startup, so the first real opening is as fast as the following ones. It opens
centered on the current monitor, like the Settings window (see below).

The focus model mirrors Ditto's: real keyboard focus is on the list, not on the search
box. Arrows navigate, `Del` deletes — and typing a printable character automatically
switches to the search box with that character.

---

## Features

### Capture

- **Text, images and files** (paths copied from File Explorer). Each type can be enabled
  or disabled independently.
- **HTML formatting**: when the application you copy from places HTML on the clipboard
  alongside the text (web browser, Word, Outlook…), Clypher stores it with the entry, as
  is. The entry still shows and searches the plain text. In the list, such an
  entry carries a 🎨 icon at the right end of its row. It can be turned off in
  Settings → General ("HTML formatting"), in which case only the text is kept.
  `Enter` pastes the text and its formatting together, and the target application picks
  the one it understands (Notepad takes the text, Word or Outlook the formatting);
  `Shift+Enter` pastes the text only. A paste whose text was changed by a systematic
  transformation, a multiple paste and the transformation palette always paste plain
  text: the formatting would no longer match.
- **Source application** recorded for each entry (name of the foreground process at the
  time of the copy).
- **Thumbnails** generated automatically for images (48 px max, PNG).
- **Deduplication within the active workspace** (Ditto behavior): text and files are compared
  by binary content, images byte by byte, across all active entries of the active workspace — not just the
  previous one. Copying an existing content again creates no duplicate: the existing entry
  rises back to the top with its capture date refreshed (pinning and group preserved),
  and takes the HTML formatting of the new copy.
  The content of an entry in the trash is not recognized as a duplicate: copying deleted
  content creates a new entry. This notably neutralizes the double event that the Windows
  Snipping Tool (`Win+Shift+S`) systematically produces. The same content may exist in two different workspaces.
  A copy identical to a shared entry (of a shared group, or bearing a shared tag) brings that
  shared entry back instead of creating a new one, keeping it in its workspace of origin.
- **Size limit**: texts exceeding `MaxContentLength` (1,000,000 characters by default)
  are ignored. An HTML formatting longer than that is dropped, and the entry is kept as
  plain text.
- **History purge**: beyond `MaxHistorySize` (500 by default), the oldest unpinned
  entries go to the trash. Pinned entries, those of protected groups and shared entries
  are never purged.
  This limit applies to the default workspace (General) only: other workspaces are never trimmed.

### Search

Three modes, combined automatically:

| Mode | Behavior |
|---|---|
| **Exact** | Native SQLite FTS5 full-text search: every typed word must start a word of the entry (`conf` finds `configuration`); punctuation separates words and FTS5 operators (`OR`, `NOT`, quotes…) are taken literally |
| **Fuzzy** | `FuzzySharp` score (`PartialRatio` / `TokenSetRatio`), threshold 60, over the first 300 characters of the 200 most recent active text entries |
| **Auto** (default) | FTS5 first; with fewer than 3 results, adds the entries whose text contains the typed text as is (case-insensitive for unaccented letters, whole history, punctuation included: `%S` finds `%Sx…`); still fewer than 3, falls back to fuzzy, exact matches first |

- **Tag filter**: `/t <tag> [tag2…]` command typed in the search box, exclusive of
  full-text search. Each token is resolved to an existing tag (case-insensitive exact
  match, otherwise fuzzy with a threshold of 70); an unresolved token is ignored.
  **AND** or **OR** mode, configurable.
- **Tag autosuggestion**: prefix popup, opened with `Ctrl+Space` in `/t` mode.
- **Group search**: `/g <group> [text]` typed in the search box searches the text
  within a group, in place of the group filter of the palette. The group is the
  longest group name matching the start of the input (case-insensitive), otherwise
  the first group, alphabetically, whose name starts with the first word; an unknown
  group gives an empty list. `Ctrl+Space` suggests group names.
- **Regular expression search**: `/r <pattern>` typed in the search box, .NET regular
  expression syntax, case-insensitive (`(?-i)` makes it case-sensitive). Searches the
  text of text and file entries only: images are excluded and the HTML formatting is
  not searched. Accents are significant, unlike exact search. Lookarounds,
  backreferences, atomic groups and conditionals are not supported: the engine runs in
  time proportional to the text, so a pattern can never freeze the window. An invalid
  pattern empties the list and says so on the status line. Exclusive of `/t`, `/g` and
  full-text search; combined with every palette filter.
- Search coexists with all the filters: group, content type, source application,
  deletion state. Everything happens on the SQLite side, in a single parameterized
  query.

### Organization

- **Pinning**: pinned entries systematically rise to the top of the list, whatever the
  sort, and escape the automatic purge.
- **Groups**: free-form classification, an entry belongs to zero or one group. Each group
  carries a **protection flag**: when active, the group's entries are immune to any
  deletion (trash, permanent deletion, purge, history-limit overflow). The group itself
  always remains deletable — deleting it simply detaches its entries without ever erasing
  them.
- **Tags**: free, reusable labels, several per entry, managed from the `Ctrl+I` window
  with autosuggestion. A dedicated tab in the settings allows renaming and deleting them
  globally. In the list, every tagged entry carries a 🏷️ icon at the right end of its row
  (after the 📌 and 📁 ones when present, before 🎨), so tags are visible at a glance in every mode;
  hovering it lists them, one per line — 10 at most, the rest summarized as
  "… and N more". The same icon, with the same tooltip, also appears in the metadata
  footer of the `F3` window (text editing and image preview alike).
- **Workspaces**: a silo of entries ("General" by default). Everything copied lands in
  the active workspace, and the list, search, filters, pinned entries and trash show only its entries — except entries of
  a group or a tag marked "Shared between workspaces" (Groups and Tags tabs), which
  are visible and pasteable from every workspace, in the list as in the search, without
  leaving their workspace of origin. A dedicated
  Workspaces tab in the settings lets you create a workspace, rename it and
  choose its color from 8 predefined ones, and delete it. Deletion, confirmed,
  moves its entries to the trash, while those of protected groups and shared entries go to
  General. A deleted workspace can be restored from the "Deleted workspaces"
  list; it is purged along with the trash. When a non-default workspace is
  active, the search window carries a colored banner with its name, and the tray
  icon tooltip reads "Clypher — <name>"; the default workspace shows neither.
  The active workspace is switched from the tray menu (Workspaces submenu, active
  one checked), from the command palette ("Switch workspace…"), or with
  `Ctrl+W`, which opens the palette directly on that choice. Both lists end with
  "New workspace…", which opens Settings on the Workspaces tab, ready to create
  one, with the name field focused. Entries can be moved to another workspace,
  individually or as a multi-selection, from the context menu ("Move to
  workspace") or the command palette; a duplicate in the target does not merge —
  both copies remain — and the entry otherwise keeps its tags, group, pin and date.
- **Filter palette** (`Ctrl+Shift+L`): a Linear-style overlay with two levels — pick a
  dimension (group, type, application, state, period, sort), then pick a value. The period
  dimension filters on the **capture date** (`All dates`, `Today`, `Last 7 days` — seven
  civil days including today — and `Custom…`); it is not persisted and goes back to
  `All dates` every time the window is opened. `Custom…` opens a small panel over the
  palette with two date fields: both dates are required, the **end date is included**
  (a range ending on the 14th covers the whole of the 14th), and `Apply` stays disabled
  until the range is valid. `Esc` or `Cancel` goes back to the palette without applying.
  Fully keyboard-driven
  (`↑`/`↓` navigate, `Enter`/`→` open or apply, `←`/`Esc` go back, typing
  filters the list case- and accent-insensitively, `Backspace` deletes one typed
  character and goes back only when the query is empty) and mouse-driven (every row
  and the back chevron are clickable); anything else is absorbed, nothing drives the window
  behind the overlay. `Ctrl+G`, `Ctrl+T`, `Ctrl+E`, `Ctrl+R` and `Ctrl+S` jump straight to
  the values of their dimension. Choosing a neutral value (`All`, `Active`) removes the
  filter; picking a value applies it and closes the palette.
- **Sort indicator**: a permanent block to the right of the search box always shows the
  current sort (`Date ↓` by default) — sorting is not a filter, so it never becomes a chip
  and never disappears. Clicking the label opens the palette on the sort dimension;
  clicking the arrow reverses the direction in place. The palette offers the six sort
  fields only: the direction stays on the arrow and on `Ctrl+Shift+S`.
- **Active filter chips**: a row of chips under the search box shows one chip per
  non-neutral filter (dimension icon + label + value); the row disappears entirely when
  nothing is filtered. Sorting never appears there. Each chip has two clickable areas:
  its body reopens the palette on the values of that dimension, and the cross — which
  always reserves its place and only fades in on hover — removes the filter. Long labels
  are truncated with an ellipsis; the chip tooltip shows the full text.
- **Available sorts**: capture date, content, application, type, **paste frequency** and
  **last pasted**. The last two rely on counters incremented on every actual paste.
  "Last pasted" falls back to the capture date for an entry never pasted, so that the
  sort remains usable from day one.

### Paste

| Action | Effect |
|---|---|
| `Enter` or double-click | Pastes the selected entry, with its HTML formatting when it has one |
| `Shift+Enter` | Pastes the selected entry as plain text, without its formatting |
| `Ctrl+1..9, 0` | Pastes the Nth entry of the displayed list directly, without navigating (`0` targets the 10th entry) |
| `Alt+Enter` | Pastes all the selected entries, joined by a configurable separator |
| `Alt+Shift+Enter` | Same, in reverse order |
| `Ctrl+Enter` | Opens the transformation palette (see below) |

Pasting hides the window, reactivates the target application, puts the content on the
clipboard and simulates `Ctrl+V` (`SendInput`). The multiple-paste separator accepts the
escaped sequences `\n`, `\r`, `\t` and `\\` (newline by default). Images are excluded from
multiple paste; "files" entries are included, one path per line. If the target window
cannot be reactivated (Windows focus lock, security dialog, window closed in the
meantime), **nothing is pasted and nothing is put on the clipboard**: the palette
reappears as it was, simply try again.

### Text transformation

Two complementary mechanisms, applied **on paste only** — the stored content is never
modified. Each carries an **execution mode**: `Always` (applied automatically on every
text paste) or `On demand` (default at creation — applied via the `Ctrl+Enter` palette,
never automatically).

1. **Transformation rules** — `sed`-style search/replace, in literal text or regular
   expression (capture groups `$1`, case / multiline / singleline options). The rules are
   ordered and individually enableable, with live pattern validation while typing, and a
   **one-second cap per rule** that prevents a pathologically backtracking pattern from
   freezing the application; the real-time preview applies all active rules, whatever
   their execution mode.
2. **JavaScript scripts** — sandboxed [Jint](https://github.com/sebastienros/jint)
   engine (4 MB of memory, 5 s execution, 50,000 instructions, strict mode). A script
   receives `input` (the text) and `entry` (`sourceApp`, `contentType`, `capturedAt`,
   `isPinned`), and returns the transformed text. A built-in test panel lets you try a
   script without touching the history.

Pipeline order on paste: `Always` transformation rules, then `Always` scripts, then — if
the palette was confirmed with checks — the checked transformations in their check order
(the rank displayed in the box).

A rule with an invalid or too-slow pattern or a failing script never interrupts the
paste: the offending transformation is skipped, the following ones apply, and the text is
pasted.
The failure is logged in `logs\` (`transform` / `script` categories) and, for
transformations checked in the palette, reported on screen before pasting.
An unexpected error during the composition itself leaves the confirmation open without
pasting anything, and goes to `logs\` (`transform-paste` category).

### Transformation palette (`Ctrl+Enter`)

`Ctrl+Enter` (from the list as from the search) opens a palette listing the rules and
scripts active in `On demand` mode — rules first, then scripts, a Segoe Fluent Icons
glyph at the start of the line (pencil for a rule, code chevrons for a script), with the
subtitle "Applied in selection order.". In each section, the sort is by recency:
transformations already pasted first (most recent first, date ties broken by declaration
order), never used next in declaration order; the last-use date is recorded at paste
time — including on the second `Paste` after failures — and this display sort changes
neither the execution order (always the check order) nor the orders defined in the
Rules/Scripts tabs. Typing filters the list: only the transformations with a word
of their name starting with the typed text remain (case and accents ignored,
`Backspace` erases; no space, `Space` still checks); a checked transformation hidden
by the filter stays checked and is applied. `↑`/`↓` navigate, `Space`
checks/unchecks (the checked box displays its rank: the check order is the execution
order, and unchecking renumbers the rest — a checked line also keeps a tinted background
that persists independently of the line currently hovered by the keyboard, so that
several checks remain visible at once), `Enter` opens a confirmation that recaps the
checked transformations in
their actual execution order and the number of entries concerned (displayed even for a
single one). A **Preview** panel, below the list, shows the result on the first pastable
entry, recomputed on every check (after a short pause, so as not to replay the
transformations on every keystroke): with no checks at all it shows what `Alt+Enter`
would paste. The text there is truncated to 400 characters **before** transformation — a
transformation that depends on the end of the text can therefore give a preview different
from the actual paste. Several entries selected: the preview says so; a files entry is
displayed as-is (never transformed); nothing left to paste displays "(nothing to paste)".
In this confirmation, `Enter` or the `Paste` button (default button) confirms; `Esc` or
`Backspace` returns to the palette without losing the checks; `Esc` from the palette
closes without pasting. If a checked transformation fails (invalid rule pattern,
crashing script), the confirmation displays a short line per skipped transformation —
Rule "X" skipped: invalid pattern — and a second `Enter`/`Paste` pastes anyway: the
offending transformation skipped, the others applied. The effective selection is pasted
as a multiple paste: each text entry goes through the complete pipeline, the contents are
joined by the configured separator, the files are pasted as-is and the images ignored.
With no checks at all, the paste is identical to `Alt+Enter`. If no `On demand`
transformation is active, the palette opens with a message.

### Command palette (`Ctrl+Shift+P`)

`Ctrl+Shift+P` (from the list as from the search, as in VS Code) opens a palette listing
the window's commands as "Category: Command", with the keyboard shortcut on the right
when there is one: paste, pin, tags, add to or remove from a group, edit, delete,
restore, empty the trash, the filters and the sort, help, settings, hide and quit.
Typing filters the list word by word: every typed word
must start a word of the displayed title or of its English title (case and accents
ignored), so `sort rev` finds "Filtres : Inverser le sens du tri" in a French interface,
while `tri` no longer matches "entries". Commands
that make no sense at that moment (no selection, nothing deleted in the selection, no
group…) are not listed. `↑`/`↓` navigate, `Enter` or a click runs the command,
`Backspace` erases a character, `Esc` or `Ctrl+Shift+P` closes. Some commands open a
list of choices inside the palette: typing filters it, `Enter` or a click applies the
choice, `Esc` (or `Backspace` when nothing is typed) goes back to the commands. `Add to
group…` lists the existing groups, the one the selection already belongs to marked
"Current", and moves the selected entries into the chosen one; it is not listed when the
selection mixes several groups, as in the context menu. The
five commands run most recently come first, the latest on top, so `Enter` runs the last
one again; they stay first while typing.

The **Preferences** category switches seven settings on or off immediately, without
opening the Settings window: start with Windows, capture of text, images and files,
respect of applications' exclusion requests, compact display, image preview on hover.
`Theme…` lists "Follow the system" and every theme, the current one marked "Current":
choosing one applies it at once, as the selector in the Settings window does. `Tag
search…` chooses how a `/t` search combines several tags, all of them (AND) or at least
one (OR), as the selector of the Tags tab does; a tag search on screen is run again at
once. Each switch
shows its current state on the right ("On" / "Off"). These commands are hidden
while the Settings window is open, whose `Save` button would overwrite them.

The **Settings** category opens the Settings window where a setting is typed rather than
switched: on the General tab with the field focused and its value selected (maximum
number of history entries, maximum content length, multiple paste separator, purge
delay, and the "Compact database" button, which `Enter` then runs), or on any other tab
(keyboard shortcut, excluded applications, transform rules, scripts, groups,
workspaces, tags, import/export, statistics, errors). If the Settings window is
already open, it switches to the requested tab. "Open the settings folder" opens
the data folder in Explorer.

### Privacy and security

- **Fully encrypted database**: SQLCipher (AES-256) over the entire file. The key is
  generated on first run and protected by **Windows DPAPI** (current-user scope), stored
  outside the database.
- **Clipboard exclusion formats** respected: `Clipboard Viewer Ignore`,
  `ExcludeClipboardContentFromMonitorProcessing` and `CanIncludeInClipboardHistory`.
  Password managers and browsers in private browsing signal through these formats that
  their content must not be recorded — Clypher then records nothing. If that request
  cannot be read, the copy is not recorded. Can be disabled if needed.
- **Sensitive content detection**: a copied text containing an access token (SonarQube
  `squ_`/`sqp_`/`sqa_`, GitHub, GitLab, AWS access key), a private key
  (`-----BEGIN … PRIVATE KEY-----`), an IBAN (checked by its key) or a payment card number
  (checked by the Luhn algorithm) is not recorded. Enabled by default; to keep such a copy
  anyway, uncheck the option before copying.
- **Excluded applications**: list of processes (without `.exe`, case-insensitive) from
  which no copy is captured. Applications are chosen among the running processes (there
  is no free-text entry).
- **No network, no telemetry, no synchronization.** Everything stays on the machine.

### Deletion and trash

Deletion is **reversible by default**:

- A first deletion puts the entry in the trash (soft delete). It remains viewable through
  the state filter, displayed dimmed, and restorable from the context menu.
- A second deletion on an entry already in the trash erases it permanently.
- `Ctrl+Z` undoes the last deletion: the entries come back into the list without having
  to change filter. A single undo level, and only reversible deletions are concerned — a
  permanent erase cannot be undone.
- Entries in the trash for more than N days are purged automatically (30 by default, 0 to
  disable): at startup then every 24 h.
- The **Empty trash** button (Settings → General → Maintenance) permanently deletes the
  whole trash, all workspaces included — deleted workspaces too, once emptied — after a
  confirmation stating the exact content ("12 entries and 1 workspace"), then compacts
  the database. The button is disabled when the trash is empty. The command palette
  (`Ctrl+Shift+P`, "Entry: Empty trash") does the same with the same confirmation; it is
  only listed when the trash is not empty. Once the operation is complete, the palette
  shows a notification in the notification area with the database size before and after
  (freed size included), or an error notification if emptying or compaction fails.
- A confirmation is requested for multiple deletions and for pinned entries.
  `Shift+Del` / `Ctrl+Shift+D` skip this confirmation.
- Entries of protected groups are **fully immune** at every level.

### Import / export and statistics

- **JSON export** of the whole active history (no 500-entry cap): content, type, source application, date, pinning,
  group, tags and HTML formatting. Images are embedded as base64: the file is significantly larger than a
  text-only export. Entries in the trash are excluded. Groups are exported with their
  protection and "shared between workspaces" flags, including empty groups. Each entry carries its workspace by name — the
  default workspace has no name, so a file exported in French reimports fine in English —
  and a section lists the non-default workspaces with their color. A section lists **all**
  tags, including those without entries, with their "shared between workspaces" flag. The export also carries
  **all** transformation rules and **all** scripts, the default set included, without their last-used date.
- **Import** of the same format, backward compatible with files containing neither
  groups, images nor HTML formatting (thumbnails are regenerated on import). A group
  that already exists locally keeps its own protection and sharing flags. A tag that
  already exists locally keeps its own sharing flag; tags missing locally are created,
  shared if the file says so. A workspace named by the file
  is reused, restored from the trash if needed, or created with the file's color; entries
  from files predating workspaces land in the default one, and deduplication is per
  workspace. Transformation rules and
  scripts are added when their `Id` is unknown locally — existing ones are never
  overwritten or renumbered, and imported ones carry no last-used date. A rule without
  an `Id` gets a fresh one. Enabled automatic rules and scripts are imported disabled
  unless you agree to enable them.
- **Ditto import**: retrieves the clips of a Ditto database detected automatically in
  `%APPDATA%\Ditto` (manual selection possible otherwise). The imported content types
  follow the "Captured content types" preferences, unsupported formats are silently
  ignored, the HTML formatting of a text clip comes along (unless "HTML formatting" is
  unchecked), and the operation is single-use: the button disables permanently once the
  import has succeeded. **The import does not take the maximum history size into
  account.** All imported clips land in the default workspace.
- **Ditto export (.dto)**: writes the active history (trash excluded, no 500-entry
  cap) to a plain SQLite file readable by Ditto's "Import Clips" menu. What goes in:
  text entries as-is, file entries as one path per line. What stays out: images
  (counted and reported, the format does not carry them) and every metadata — pinning,
  groups, tags, capture date, source application — for the same reason. The most recent
  entry is written first so Ditto restores the chronological order on import.
  The format stays flat: entries from all workspaces are exported together, since it
  carries no workspace metadata. **The .dto file is not encrypted**: a warning is shown before writing it.
- **Statistics tab**: number of copied items broken down by month, by content type and
  by source application. When a workspace exists beyond the default one, a selector
  narrows the three breakdowns to a single workspace; "All workspaces" counts the whole
  history, deleted workspaces included.
- **Errors tab**: list of error and crash logs (`logs\`), master-detail with the raw
  content of the selected file, copy of that content to the clipboard (**Copy** button
  or `Ctrl+C`), opening of the folder, deletion of the selected log
  with `Delete` (no confirmation) or of all logs. A red dot lights
  up on the gear of the quick search window as long as an error more recent than the
  last viewing of the tab has not been seen. The folder is capped at 200 files: beyond
  that, the oldest are deleted at startup then every 24 hours.

### Appearance

- **20 color themes**, selectable in Settings → General. Besides *Clypher Dark* and
  *Clypher Light*, the usual families from code editors: Catppuccin (Latte, Frappé,
  Macchiato, Mocha), Dracula, Nord, Tokyo Night (Night, Storm, Day), Gruvbox (Dark,
  Light), Rosé Pine (Main, Moon, Dawn), Solarized (Dark, Light), One Dark and Monokai.
  "Follow the system" aligns Clypher with the Windows light/dark setting. The change
  applies immediately, without restarting.
- **Application icon**, selectable in Settings → General among four designs: applies
  immediately to the notification area icon and to the windows. The executable's own
  icon (File Explorer, pinned shortcuts) stays the original.
- The theme repaints the **whole** interface, including the native Fluent controls:
  accent, hover, focus, check boxes, combo boxes and scrollbars follow the chosen
  palette, instead of the Windows accent color.
- The **title bar** of the windows with native chrome (Settings, Tags, Edit entry, Image
  preview) also follows the chosen palette, background and text, instead of the Windows
  accent color.
- **Compact display** option: hides the second line (application, date and time) of each entry,
  its type icon (and image thumbnail — the hover preview remains available), and tightens
  the row height to make the list denser. Each entry becomes a single non-wrapping line
  (truncated with an ellipsis, regular weight), separated from the next one by a thin
  hairline.
- **Image preview on hover**: hovering an image-type entry displays a preview of it.
  Active by default, can be disabled in the settings.
- The window can be moved by dragging the thin strip at its top.
- The window size and position are remembered, across restarts too. If no monitor
  shows that position any more (monitor unplugged), the window reopens centered on the
  current monitor.

### Language

The interface is localized in two languages: **English**, neutral resources embedded in
the executable, and **French**, satellite resources. The displayed language follows the
Windows display language; there is no language selector in the interface. The
`CLYPHER_UI_CULTURE` environment variable (for example `fr`, `en`, `de`) forces the
language at startup; an invalid culture name is ignored. The architecture accepts other
languages: just add a `Strings.<code>.resx`.

---

## Keyboard shortcuts

All from the quick search window. `F1` displays this list as an overlay. When the tag
autosuggestion popup is open: `↑`/`↓` navigate, `Tab` or `Enter` completes the tag, `Esc`
closes the popup without triggering the `Esc` cascade. While the help overlay is open,
`↑`/`↓` scroll it line by line, `Page↑`/`Page↓` page by page, and `Home`/`End` jump to
either end; `Esc` or `F1` close it, and every other key is ignored.

### List navigation

| Shortcut | Action |
|---|---|
| `↑` / `↓` | Select |
| `Shift+↑` / `Shift+↓` | Multi-select |
| `PgUp` / `PgDn` | By page |
| `Ctrl+A` | Select all |
| `Enter` | Paste selected entry |
| `Alt+Enter` | Paste all selected entries |
| `Alt+Shift+Enter` | Paste all selected entries, in reverse order |
| `Ctrl+Enter` | Transformation palette to apply on paste |
| `Ctrl+1..9, 0` | Paste the Nth entry in the list (`0` targets the 10th entry) |
| `Del` | Delete selection |
| `Shift+Del` | Force delete (without confirmation) |
| `Ctrl+Z` | Undo last delete |

### Search and filters

| Shortcut | Action |
|---|---|
| `Ctrl+F` | Search box |
| `/t <tag>` | Search by tags (typed in the search box) |
| `/g <group> [text]` | Search within a group (typed in the search box) |
| `/r <pattern>` | Search by regular expression (typed in the search box) |
| `Ctrl+Space` | Tag or group autosuggestion ("/t", "/g" modes) |
| `Ctrl+Shift+L` | Filter palette (all dimensions) |
| `Ctrl+G` | Filter palette: group values |
| `Ctrl+T` | Filter palette: type values |
| `Ctrl+E` | Filter palette: application values |
| `Ctrl+R` | Filter palette: state values (active / deleted / all) |
| `Ctrl+S` | Filter palette: sort values |
| `Ctrl+Shift+S` | Reverse sort direction |
| `Shift+F11` | Reset filters and sorting |

### Actions on selected entry

| Shortcut | Action |
|---|---|
| `Ctrl+P` | Pin / Unpin |
| `Ctrl+I` | Tags |
| `Ctrl+D` | Delete |
| `Ctrl+Shift+D` | Force delete (without confirmation) |
| `Ctrl+Shift+R` | Restore (deleted entries — no effect otherwise) |
| `F3` | Edit (text) / Preview (image) |
| `Apps` / `Shift+F10` | Context menu |

The `F3` window opens on the monitor of the search window. Its position and size are
remembered separately for plain text, text carrying HTML, and images, across restarts
too. If the search window is now on another monitor, the `F3` window keeps the same
place relative to that monitor, pulled back inside its work area if needed. When
closed maximized, it reopens at its normal size.

### Window

| Shortcut | Action |
|---|---|
| `F1` | Help (shortcuts) |
| `Ctrl+Shift+P` | Command palette |
| `Ctrl+W` | Switch workspace (command palette, directly on the choice) |
| `Ctrl+O` / `Ctrl+,` | Settings |
| `Ctrl+Q` | Quit Clypher |
| `Esc` | Close overlay / clear search / close (one step per press, in that order) |

---

## Settings

Accessible via `Ctrl+O`, `Ctrl+,` or the tray icon. Eleven tabs. Only the General tab has
Save / Cancel; every other tab applies its changes immediately and only offers Close;
closing the window (Close, title-bar cross, Alt+F4) with unsaved General settings asks
whether to save them (Yes / No / Cancel). Closing the window — including via Save /
Cancel — with an unvalidated form in Transform rules, Scripts or Groups first asks
whether to discard it.

- **General** — start with Windows (written to the per-user `Run` registry key and
  applied as soon as the box is ticked — stored in Windows itself, not in
  `settings.json`), theme, application icon, history size, maximum content length,
  captured content
  types, privacy, multiple-paste separator, compact display, image preview on hover,
  trash retention period, manual database compaction (VACUUM, with the before/after
  size displayed) and emptying the trash (permanent deletion of the whole trash,
  database compacted right after; applied immediately, like the compaction).
- **Keyboard shortcut** — capture of the global combination by direct key press, applied
  immediately by its Validate button; a capture not validated is discarded when the
  window closes.
- **Excluded applications** — list of ignored processes, chosen among the running
  applications; applied immediately, like groups and tags (not affected by Save / Cancel).
- **Transform rules** — the selected rule (or a new one, via "New rule") is edited in a
  form validated by "Add" / "Edit"; adding, editing, deleting (after confirmation),
  reordering and the list's enable check box are saved immediately, like groups (not
  affected by Save / Cancel); the real-time test shows the effect of the rule being edited.
  Choosing another rule or "New rule" while the form has unsaved changes asks whether to
  discard them.
- **Scripts** — the selected script (or a new one, via "New script") is edited in a form
  validated by "Add" / "Edit"; adding, editing, deleting (after confirmation), reordering
  and the list's enable check box are saved immediately, like groups (not affected by
  Save / Cancel). The preview re-runs automatically 600 ms after the script code or the
  test input stops changing; it runs the form's code, even before the script is added.
  Choosing another script or "New script" while the form has unsaved changes asks whether
  to discard them.
- **Groups** — master-detail, creation, renaming, protection flag, "Shared between
  workspaces" check box (🔗 icon on shared groups in the list), entry count. Choosing
  another group or "New group" while the form has unsaved changes asks whether to discard
  them.
- **Workspaces** — creation, renaming, color choice among 8, deletion and
  restoration.
- **Tags** — renaming and global deletion, "Shared between workspaces" check box
  applied immediately (🔗 icon on shared tags in the list).
- **Import/Export**, **Statistics** and **Errors**.

On a multi-monitor machine, the window reopens at its last position and size, across
restarts too, even on a monitor other than the current one, pulled back inside the work
area if it sticks out of it. With no remembered position, or if no monitor shows that
position any more, it opens centered on **the current monitor** — the one of the
foreground window (tray menu, palette), otherwise the one of the cursor — bounded to
that monitor's work area, instead of systematically on the primary monitor. When closed
maximized, it reopens at its normal size.

---

## Data location

Everything lives in `%AppData%\Clypher`:

| File | Content |
|---|---|
| `clypher.db` | Encrypted SQLite database (history, groups, tags, full-text index, transformation rules, scripts) |
| `.clypher.key` | Encryption key, protected by DPAPI |
| `settings.json` | Preferences, global shortcut, excluded applications, filters |
| `logs\` | Error and crash logs, capped at 200 files (oldest deleted) |

If `settings.json` cannot be read, Clypher sets a damaged file aside
(`settings.corrupt-<date>.json`), starts with the default settings and says so in a notification.

The `--data-dir <path>` command-line argument redirects **all** of these files to
another folder. An instance launched this way is completely isolated from the real
profile — including its single-instance mutex — and displays a banner indicating that it
runs on isolated data. This is the mode used by the interface tests.

---

## Build and run

**Prerequisites**: Windows 11 x64, .NET 10 SDK.

```bash
git clone <url> clypher
cd clypher
dotnet build
dotnet run --project Clypher/Clypher.csproj
```

### Tests

```bash
dotnet test Clypher.Tests
```

The `Clypher.UiTests` project (FlaUI / UI Automation) is **excluded from this command**:
it is slow, requires an interactive Windows session, and must be targeted explicitly.

Strict Release build, with warnings treated as errors:

```bash
dotnet build Clypher.slnx -c Release -warnaserror
```

### Publishing a self-contained executable

From the repository root, in PowerShell:

```powershell
.\publish.ps1
```

The script — versioned, the executable source of truth for the flags — displays at the
end of its run the absolute path and the size of the produced executable. The latter
appears in `Clypher\bin\Release\net10.0-windows\win-x64\publish\Clypher.exe` — the
`win-x64` segment, not easily guessed, comes from the `RuntimeIdentifier` fixed by
`Directory.Build.props`.

`.\publish.ps1 -Destination <folder>` copies the published executable to that folder as
`Clypher.exe` (example: `.\publish.ps1 -Destination C:\Tools`). The copy happens only if the
publication and the runtime check have succeeded, and the folder must already exist. If
Clypher is running from that folder, the copy fails: quit Clypher, then run the script again.

`IncludeNativeLibrariesForSelfExtract` is **mandatory**: without it, the native SQLCipher
libraries are not extracted and the application does not start. `PublishTrimmed` is
incompatible with WPF and Jint's reflection — do not enable it.

A self-contained executable carries the .NET runtime of the SDK that published it: a runtime
security update installed on the machine does not reach it. `publish.ps1` therefore compares
the runtime embedded in the produced executable with the latest release of its channel
(official `releases.json` metadata) and fails if it is behind — install the latest SDK, then
publish again. If the metadata cannot be fetched, it only warns.

If `publish.ps1` fails, fix the script — do not work around it by re-running the command
by hand.

---

## Architecture

Three projects, solution in `.slnx` format:

- **`Clypher/`** — the application: models, services, ViewModels, WPF views, data access
  (raw ADO.NET + embedded SQL migrations), converters, Win32 interop.
- **`Clypher.Tests/`** — xUnit + Moq, organized as a mirror of the main project.
- **`Clypher.UiTests/`** — FlaUI + UIA3, real interface automation.

**Dependencies**: `Microsoft.Data.Sqlite.Core`, `SQLitePCLRaw.bundle_e_sqlcipher`,
`FuzzySharp`, `Jint`, `Hardcodet.NotifyIcon.Wpf`. No other shipped dependency: the sixth
`PackageReference`, `Microsoft.CodeAnalysis.ResxSourceGenerator`, lives only at compile
time — it generates the `Strings` class of the localized resources (cf.
[Language](#language)) and is marked `PrivateAssets="all"`.

**Structural choices**:

- **No ORM.** Data access is raw ADO.NET: SQLCipher and FTS5 cope poorly with Entity
  Framework, and loading the list goes through a single dynamically built query
  (conditional filters, `ORDER BY` on an enumeration whitelist, values always
  parameterized). Sorting and filtering happen on the SQLite side, never in memory.
- **Versioned schema** through embedded, numbered, append-only migrations, applied in
  order at startup and tracked in a `schema_version` table.
- **System integration in direct P/Invoke**, without third-party wrapper:
  `RegisterHotKey`, `AddClipboardFormatListener`, `SendInput`, `SetForegroundWindow` +
  `AttachThreadInput`, `FindWindow` / `PostMessage` for the single instance.
- **One window** for everyday use, a deliberate and documented decision.
- **MVVM**, with code-behind deliberately fuller than the ideal on everything touching
  the focus model and keyboard routing, which does not lend itself to clean binding.

The overall structure, the design decisions and the Win32/WPF pitfalls are documented in
`ARCHITECTURE.md`.

---

## Out of scope

- Cloud or multi-machine synchronization.
- Platforms other than Windows 11 (the Linux port was abandoned early: clipboard access
  restrictions under Wayland make the model inapplicable).
- UAC elevation to paste into a window launched as administrator (known UIPI wall, not
  worked around).

---

## License

Copyright (c) 2026 Hervé Thouzard.

Clypher is free software, licensed under the **GNU Affero General Public License, version 3
or later** (`AGPL-3.0-or-later`). The license text is in [`LICENSE`](LICENSE); the
third-party components distributed with Clypher and their licenses are listed in
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
