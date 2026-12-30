# Architecture — Clypher

30 December 2026

Structure and settled decisions. What the application does, seen from the outside, is in
`README.md`; this file explains how it is built and why.

## Overview

Clypher is a Windows 11 clipboard manager in C# on .NET 10 (`net10.0-windows`), WPF and MVVM.
It takes ideas from [Ditto](https://github.com/sabrogden/Ditto) — one window, a list-first focus
model, a paste sequence that releases the held modifiers — and implements them from scratch: no
Ditto code was copied or translated. Before changing anything about the clipboard, the keyboard
or Win32 windows, read how Ditto solves the same problem: it has met and solved nearly every trap
listed at the end of this file.

Three projects, solution in `.slnx` format (`Clypher.slnx`):

- **`Clypher/`** — the application: `Models/`, `Services/`, `ViewModels/`, `Views/` (WPF),
  `Data/` (repositories in raw ADO.NET, embedded SQL migrations), `Converters/`, `Helpers/`,
  `Interop/` (P/Invoke), `Themes/`, `Resources/`.
- **`Clypher.Tests/`** — xUnit + Moq, a mirror of `Clypher/`.
- **`Clypher.UiTests/`** — FlaUI + UIA3, on the real executable started on an isolated data
  directory (`CLYPHER_DATA_DIR`). It needs an interactive desktop session, is never part of
  `dotnet test Clypher.Tests`, and is run explicitly under a wall-clock timeout: it may not return
  once the results are printed.

Dependencies: `Microsoft.Data.Sqlite.Core` with `SQLitePCLRaw.bundle_e_sqlcipher` (encrypted
SQLite), FTS5, `FuzzySharp`, `Jint` (scripts), `Hardcodet.NotifyIcon.Wpf` (tray), and the
compile-time only `Microsoft.CodeAnalysis.ResxSourceGenerator` (`PrivateAssets="all"`), which
generates the `Strings` class at every build. No MVVM toolkit: `ViewModels/RelayCommand.cs` holds
`RelayCommand` and `AsyncRelayCommand`. `Directory.Build.props` fixes `RuntimeIdentifier` `win-x64`
and `SelfContained` `false` for the three projects, hence the `win-x64` segment in the output path,
`bin/<Configuration>/net10.0-windows/win-x64/`. `publish.ps1` publishes the self-contained single
file and checks its embedded runtime (`outils/Verifier-Runtime.ps1`).

## Data storage

One data directory, resolved by `Services/AppPaths` only: `%AppData%\Clypher`, or the folder given
by `--data-dir <path>`, which sets `CLYPHER_DATA_DIR`. A Semgrep rule rejects any other resolution
of `%AppData%`. It holds `clypher.db`, the whole database, encrypted with SQLCipher (AES-256,
`PRAGMA key`); `.clypher.key`, the 32-byte key protected with DPAPI for the current user;
`settings.json` (`Models/AppSettings`), the only persistent state outside the database; and `logs\`
(error and crash logs, `Services/ErrorLog`, capped at 200 files).
`Data/DbConnectionFactory` opens each connection, sets the key and enables foreign keys (SQLite
leaves them off by default; `entry_tag` relies on `ON DELETE CASCADE`). No ORM: repositories are
raw ADO.NET, because SQLCipher and FTS5 suit an ORM poorly.

**Isolation.** `Interop/InstanceNames` derives the single-instance mutex and the listener window
name from the *presence* of `CLYPHER_DATA_DIR` (an eight-character hash of the path), so an
instance started with `--data-dir` and the real one never activate each other. The isolated one
reads and writes nothing of the real profile, shows the `IsolatedDataBanner`, and is the mode the
UI tests use.

### Schema and migrations

Numbered SQL files embedded in the assembly, `Data/Migrations/000N_<name>.sql`, applied in order
at startup by `Data/MigrationRunner` and tracked in `schema_version`. Migrations are append-only:
a released file is never edited, a change is a new file, each file runs in one transaction. A file
starting with `-- clypher:foreign-keys-off` runs with foreign keys off (the pragma is ineffective
inside a transaction, so it is toggled before), and `PRAGMA foreign_key_check` must come back
empty before the commit: the SQLite procedure to rebuild a referenced table (`clipboard_entry` in
0014) or add a `REFERENCES` column with a non-NULL default (`workspace_id` in 0016) without firing
the cascades.

Tables: `schema_version`, `workspace`, `clip_group`, `clipboard_entry`, `tag`, `entry_tag`
(many-to-many, composite key, cascading on both sides), `transform_rule`, `script` (seeded with
the default set by migration 0012) and the virtual table `clipboard_fts`. Columns and constraints
are in the migration files. Rules to keep when writing SQL against `clipboard_entry`:

- `content` is always the plain text, whatever `content_type` (`Text`, `Image`, `Files`: the enum
  values). Images also store PNG bytes in `image_data`; file lists store one path per line.
- List queries read `preview` (the first 300 characters, `Data/EntryPreview`), `thumbnail_data`
  and `typeof(html_data) = 'text'` (which feeds `ClipboardEntry.HasHtml` without loading the
  value), never `content`, `image_data` or `html_data`, loaded on demand (`EnsureContentAsync`,
  `GetImageDataAsync`, `GetHtmlDataAsync`).
- Dates (`captured_at`, `last_pasted_at`, `deleted_at`) are local time: `DateTime.Now` or
  `datetime('now', 'localtime')`, never a bare `datetime('now')` (UTC).
- Deleting sets `deleted_at` (soft delete, reversible until purged); deleting again is a real
  `DELETE`. Entries of a group with `is_deletable = 0` are immune to delete, purge and trim.

### Full-text search

`clipboard_fts` is an FTS5 external-content table (`content='clipboard_entry'`) kept in sync by
three triggers on `clipboard_entry` (`_ai`, `_ad`, `_au` on update of `content` only).
`Data/FtsQuery.FromUserText` builds the `MATCH` expression: every word quoted and prefixed,
implicitly ANDed, so FTS5 operators typed by the user lose their meaning. FTS5 drops punctuation
and matches whole word prefixes only: in `Auto` mode (`SearchMode`), fewer than three exact results
trigger a literal substring pass over the whole history (`ContainsText`:
`instr(lower(e.content), lower(@containsText)) > 0`), then a fuzzy pass on the 200 most recent text
entries (`FuzzySharp`, threshold 60), exact matches staying first. `/r <pattern>` uses the SQL
`regexp` function (`Data/SqliteFunctions`, `Helpers/SearchRegex`: `NonBacktracking` engine, 1 s
timeout). The list itself is loaded by `ClipboardRepository.GetEntriesAsync(EntryCriteria)`, 500
rows at most.

## Workspaces and sharing

A workspace is a silo of entries. The user works in one *active* workspace at a time: captures go
there, and the search window shows that workspace plus the entries shared into it. Settings,
scripts, rules, excluded applications, groups and tags are global.

- `workspace` (migration 0016): `id`, `name` (`UNIQUE COLLATE NOCASE` over all rows, deleted ones
  included: a name stays reserved while its workspace is in the trash), `color`, `deleted_at`. The
  default workspace is row `id = 1` with a `NULL` name (`Workspace.DefaultId`); its label comes from
  the resources (`WorkspaceService.DisplayName`), never from the database, and it cannot be
  renamed, recolored or deleted.
- `clipboard_entry.workspace_id` (`NOT NULL DEFAULT 1 REFERENCES workspace(id)`) owns the entry.
  Moving entries (`MoveToWorkspaceAsync`) keeps their tags, group and pin; the target is not
  checked for duplicates: an entry is moved, never merged.
- `AppSettings.ActiveWorkspaceId` persists the active workspace; at startup
  `WorkspaceService.EnsureActiveIsValidAsync` falls back to the default if it is unknown or
  deleted, and `SwitchToAsync` raises `ActiveWorkspaceChanged`. The indicator
  (`WorkspaceIndicator`) is a banner on the search window and the tray tooltip, colored with one
  of the eight accents of `WorkspaceColors.Palette`; the default workspace shows nothing.

### Scope

One predicate, `EntrySharing.VisibleInWorkspace`, gates everything limited to the active
workspace: the entry is filed in that workspace, **or** belongs to a group with
`clip_group.is_shared = 1`, **or** carries a tag with `tag.is_shared = 1` (migration 0018).
Sharing is a visibility, not a move: the entry keeps its `workspace_id` and carries no visual mark.
`EntrySharing.IsShared` is the sharing-only fragment; its `COALESCE` keeps the predicate total, so
that its negation in `TrimAsync` behaves.

- **Capture**: `ClipboardService.AddEntryAsync` sets `entry.WorkspaceId` from the active workspace
  before the duplicate lookup.
- **Deduplication**: `FindDuplicateIdAsync` searches the active history of the entry's workspace
  and the shared entries (text byte for byte, collation `BINARY`; images by `length(image_data)`,
  then bytes). A duplicate inserts nothing: the existing entry is brought back to the top
  (`TouchCapturedAtAsync`) and takes the HTML of the last copy unless HTML capture is off.
- **Search** (FTS, substring, fuzzy, regex), filters, pins, the trash view, restore, undo of a
  deletion and the palette commands on entries apply it. The application filter
  (`GetDistinctSourceAppsAsync`) is limited to the active workspace; the Tags tab counts all.
- **Deleting a workspace** (`WorkspaceRepository.SoftDeleteAsync`) is one transaction with a single
  timestamp `T`: entries of protected groups (`is_deletable = 0`) and shared entries move to the
  default workspace unharmed; the other active entries and the workspace take `deleted_at = T`.
  Restoring brings back only the entries whose `deleted_at` equals `T` exactly. If the deleted
  workspace was active, the default becomes active.

### Trimming and purging

- `TrimAsync(MaxHistorySize)` trims the **default workspace only**: its oldest active, unpinned,
  unprotected, unshared entries beyond the limit are soft deleted. Other workspaces are never
  trimmed.
- `PurgeDeletedAsync(DeletedEntriesRetentionDays)` (0 disables it) runs at startup and every 24 h
  in every workspace: trashed entries older than the threshold are deleted for real, then a
  workspace in the trash beyond the same threshold is deleted once empty (its name is released
  then). `EmptyTrashAsync` is the same purge without the age condition, followed by `VacuumAsync`;
  `CountTrashAsync` returns exactly what it would delete (`TrashContents`).
- Import and export keep the workspaces: the JSON file names them, and the default workspace has
  no name in it, so an export in one language re-imports in another. The Ditto import and export
  (`DittoImportService`, `DittoExportService`) are flat: everything lands in the default workspace.

## Capture and paste

### Capture

`App` creates a hidden top-level window (`HwndSource`, `InstanceNames.ListenerWindow`) registered
with `AddClipboardFormatListener`. On `WM_CLIPBOARDUPDATE` the handler ignores Clypher's own writes
(the `Clypher.InternalPaste` format, `Services/ClipboardMarker`) and the exclusion formats, then
restarts a 300 ms `DispatcherTimer` (`ClipboardDebounceMs`). The debounce only merges the messages
an application sends when it publishes its formats one by one; it is not a duplicate protection
(the Windows screenshot tool writes the clipboard twice, with an irregular gap): deduplication is
the database's job. `OnClipboardUpdated` reads the file drop list (`Files`), else the image
(`Image`, PNG, thumbnail by `ThumbnailGenerator`), else the text (`Text`); the source application
is the foreground window's process. The text is stored exactly as copied: rules and scripts apply
on paste only, and a Semgrep rule rejects any transformation on the capture path.

Three nets decide whether a copy enters the database (`ClipboardService.AddEntryAsync`,
`IsAdmitted`):

1. **By source format** (`ClipboardExclusionDetector`, option `RespectClipboardExclusionFormats`):
   `Clipboard Viewer Ignore`, `ExcludeClipboardContentFromMonitorProcessing`, or
   `CanIncludeInClipboardHistory` set to 0 or unreadable. Unreadable refuses the copy on purpose:
   that is the locked-clipboard case, and a refused copy costs less than a recorded password.
2. **By application and type**: `AppSettings.ExcludedApps` (process name, case-insensitive) and the
   captured types `CaptureText`, `CaptureImages`, `CaptureFiles`.
3. **By content** (`SensitiveContentDetector`, option `DetectSensitiveContent`, on by default):
   access tokens (SonarQube, GitHub, GitLab, AWS), private keys, IBAN and payment card numbers, the
   last two confirmed by their check digits (mod 97, Luhn). The patterns are fixed in the code
   (`[GeneratedRegex]`), not user-editable: a too-wide pattern loses copies without a word, and a
   user-supplied one would open a ReDoS risk on texts of a million characters. A detected copy is
   ignored, not marked or hidden: nothing enters the database.

`AddEntryAsync` is serialized end to end by a `SemaphoreSlim` (`_addGate`): its caller is `async
void`, and without the gate the duplicate lookup of a second copy would read the database before
the insert of the first.

### HTML

A rich entry stays `Text` with its plain text in `content`; the `CF_HTML` fragment is stored as is,
header included, in `clipboard_entry.html_data` (migration 0017), without parsing: an unchanged
byte-for-byte round trip keeps its offsets valid. `HtmlClipboardContent.Normalize` cuts the fragment
at the first `\0` (WPF decodes the whole `HGLOBAL`, padding included). The text is the entry:

- `Enter` pastes text and HTML and lets the target choose; `Shift+Enter` pastes the text alone.
  The multiple paste, the transformation palette and any paste whose text a transformation has
  changed (`HtmlClipboardContent.CanPasteWith`) paste text alone. Editing the text
  (`EditEntryWindow`, `UpdateContentAsync`) clears the HTML.
- A duplicate keeps one entry, which takes the HTML of the last copy. An unreadable HTML never
  costs the text; one longer than `MaxContentLength` is dropped and the entry kept as text only.
- RTF is not stored: .NET has no maintained RTF tree, and one entry carries one rich format.

### Paste

1. The search window hides itself; on opening, it had remembered the focused window
   (`_previousForegroundWindow`).
2. On a pool thread, `ForegroundActivator.ActivateAndWait` reactivates that target: foreground lock
   cleared for the call (`SPI_SETFOREGROUNDLOCKTIMEOUT`), thread input attached
   (`AttachThreadInput`), `BringWindowToTop` and `SetForegroundWindow`, settings restored, then a
   **poll** of `GetForegroundWindow` for up to 500 ms instead of a fixed delay. If the target does
   not come back, the search window reappears with its state intact: that is the failure signal,
   and the user retries with `Enter`.
3. `SendPasteAsync` first releases the modifiers still held (`ReleaseModifierKeys`: the user keeps
   `Alt` down after `Alt+Enter`, and the target would receive `Ctrl+Alt+V`), puts the `DataObject`
   on the clipboard with the `Clypher.InternalPaste` marker, then sends `Ctrl+V` with a single
   `SendInput` call. Written once, shared by the single and the multiple paste.
4. The usage counters (`paste_count`, `last_pasted_at`) are updated after `SendInput`; a failure
   there is logged, never shown: it must not break a paste that succeeded.

## Search window and keyboard

One window for everyday use, `Views/QuickSearchWindow`: search, navigation, filters, groups, tags,
editing, deletion and paste; `SettingsWindow` and the small windows (`EditEntryWindow`,
`ImagePreviewWindow`, `TagsWindow`, `ConfirmationDialog`) open from it or from the tray. It is
built once — on the first shortcut, or during the idle warm-up three seconds after startup
(`WarmUp`) — and lives for the whole session: hidden on deactivation, never closed.

**Focus model.** The keyboard focus is on the list (`EntriesList`), not on the search box: arrows
navigate, `Del` deletes, `Shift+Up` and `Shift+Down` extend the selection. Typing a printable
character sends it to the search box and moves the focus there (`PreviewTextInput`). `Esc` is a
cascade: close the overlay or popup that is open, else clear the search and give the focus back to
the list, else hide the window.

**Key routing.** `OnPreviewKeyDown` tries `HandleOverlayKey` (help and palettes: an open palette
absorbs the whole keyboard), `HandleInlineKey` (suggestion popup, `Ctrl+1…9`), `HandleListKey`
(navigation, delete and paste keys) then `HandleShortcutKey` (the `Ctrl+…` shortcuts), and stops
at the first that handles the key. Modifier tests are strict equalities
(`Keyboard.Modifiers == ModifierKeys.Control`), never `HasFlag`: on a French keyboard, `AltGr` is
reported as `Ctrl+Alt`.

**Selection.** `QuickSearchViewModel.SelectedEntries` is the single source of truth, pushed by the
code-behind on every `SelectionChanged` (`SyncSelectionToViewModel`) and after every block that
touches `SelectedItems` under `_suppressSelectionSync`. Commands read `EffectiveSelection` (the
selected entries, or the current one alone), never `EntriesList.SelectedItems`.

**Shortcuts** exist in four copies that change together: the dispatch code, the F1 help catalog
(`ViewModels/ShortcutCatalog`, displayed by `ShortcutsHelpView`), the README (section *Keyboard
shortcuts*) and the tests of the catalog. The list is in the README. MVVM is the rule, except that
code-behind is fuller than the ideal wherever the focus model and the key routing are involved.

## Theming

WPF's Fluent theme (`PresentationFramework.Fluent`) is the base; Clypher adds twenty themes, light
and dark, and a *System* preference that follows Windows.

- `App.xaml` merges `Fluent.xaml` **before** `Themes/Theme.xaml`: the implicit styles of
  `Theme.xaml` are `BasedOn` the Fluent ones, resolved at parse time. `Theme.xaml` holds styles
  only, no `ControlTemplate`; `WPF0001` is suppressed to set `Application.ThemeMode` in code.
- **A `StaticResource` does not cross a file boundary.** Fluent is two layers — raw colors, then
  brushes referencing them — and each brush is built lazily, with its own file as its only
  context: merging a color dictionary next to Fluent recolors nothing. The only form that works is
  Fluent's own, colors and brushes in **one** document: `ThemePalette.Composer` concatenates three
  fragments (`Overlays.<Light|Dark>.xml`, `Colors.<ThemeId>.xml`, `Fluent.Brushes.<Light|Dark>.xml`,
  embedded resources without a root element, never `Page` items) and parses them with one
  `XamlReader.Parse`.
- `Themes/Fragments/Fluent.Brushes.*.xml` and `Overlays.*.xml` are generated by
  `outils/Extraire-Fluent.ps1` from the `dotnet/wpf` sources (MIT). Never edit them: rerun the
  script, which fails if an upstream key it expects has disappeared.
- Fluent's accent ramp (bound to the Windows accent) is replaced by three keys each theme provides,
  `ClypherAccent`, `ClypherAccentFill` and `ClypherAccentText`: the whole Fluent chrome follows.
- `ThemeService` composes the palette and appends it **after** the Fluent dictionary in
  `Application.Resources.MergedDictionaries`: `ThemeMode` swaps the Fluent dictionary in place, and
  the palette must stay behind it to win. Views use `DynamicResource` only: a `StaticResource` is
  frozen at load and misses the palette. Before changing a control style, read the real Fluent
  template in `dotnet/wpf` instead of guessing it.
- `AppSettings.ThemePreference` is `"System"` or a theme identifier of `ThemePalette.Themes`
  (`"Light"` and `"Dark"` are the historical ones, so no setting needed a migration); the selector
  applies and saves immediately. In *System* mode, `ThemeHelper.ThemeChanged` (a relay of
  `SystemEvents.UserPreferenceChanged`) recomposes the palette. `Interop/WindowCaption` colors the
  native title bars through DWM (`DWMWA_CAPTION_COLOR`, `DWMWA_TEXT_COLOR`,
  `DWMWA_USE_IMMERSIVE_DARK_MODE`) on every window `Loaded` and theme change. The executable icon is
  fixed at compile time (`<ApplicationIcon>`); the tray and the windows follow `AppSettings.AppIcon`
  through `AppIconService`. The icons come from `outils/Generer-Icones.ps1`.

## Localization

Hub-and-spoke .NET resources: English is the neutral language, compiled into the executable
(`[assembly: NeutralResourcesLanguage("en")]` in `AssemblyInfo.cs`); French is a satellite
assembly (`Resources/Strings.fr.resx`). A language without a satellite falls back on English. The
`Strings` class is generated at build time: a change touches the `.resx` only.

**Adding a language** means adding `Clypher/Resources/Strings.<code>.resx`: nothing to wire, no
satellite language is ever filtered. The invariants (`RessourcesInvariantesTests`) discover the
`Strings*.resx` files on their own, so a new language is checked without touching the tests
(restart the test run after adding a file). Checked on every language: access keys unique per
scope, no character in the Unicode private use area (U+E000–U+F8FF), no duplicate key. Strict
parity with English applies to `en` and `fr` only: another language may be incomplete, a missing
key falling back on English.

**Language selection** follows `CurrentUICulture` (the Windows display language), never
`CurrentCulture` and never a setting: there is no language selector. The only lever is the
`CLYPHER_UI_CULTURE` environment variable, for development and tests; it has no effect if an
instance is already running, so testing another language needs an isolated one (`--data-dir`).
`App.PinCultures` captures both cultures as the very first statement of `OnStartup` (the UI
thread's ambient cultures are rewritten afterwards) and pins them: `Strings.Culture` for the
resources, `FrameworkElement.Language` through one global `OverrideMetadata` for the XAML
`StringFormat`s, and `Helpers/AppCulture.Formatting` for the formatting done in C#. Never read
`CultureInfo.CurrentCulture` at run time to format something for display, never hard-code a
`CultureInfo` or a date format.

**Conventions.** In XAML, `{x:Static res:Strings.<Key>}`; the language is frozen at startup. Keys
are named *View_Element_Role* (`QuickSearch_Help_Title`): the prefix scopes the access keys. The
`Comment` column is written in English: the only context a non-French translator gets. Access keys
(`_`) are translated too, unique per scope (one scope is one XAML file, except
`SettingsWindow.xaml`: one per tab). Plurals are two complete strings, never a concatenated suffix.
Tests never assert a displayable string: they assert a key, a code, or call the overload that
takes an explicit `CultureInfo`.

**Not translated:** log, `Debug.WriteLine` and exception messages (English literals for the
developer); theme names (proper names); the `/t`, `/g` and `/r` command prefixes; group, rule and
script names, which are data, including the default set seeded in the database; the product name
`Clypher`; XAML values without any letter (`+`, `↑`, emojis): icons, not labels; private-use
glyphs (Segoe MDL2 Assets, Segoe Fluent Icons), which never enter a `.resx` value (WPF applies no
font fallback there: the glyph would show as an empty square) and stay in XAML, in an element
carrying the font.

## Window placement

`Services/WindowPlacer` owns the placement, because WPF's own is single-monitor
(`SystemParameters.WorkArea` only knows the primary screen). Win32 rectangles, in pixels, are
converted to DIP with the monitor's effective DPI (`GetDpiForMonitor`): a WPF `Left` or `Top` is a
DIP, not a pixel. All three methods are called before `Show()` or `ShowDialog()`.

- `CenterOnActiveMonitor`: the reference is the foreground window, else the mouse cursor, else the
  primary monitor; the window is centered on that monitor's work area and clamped to it.
- `RestoreOrCenter`: the windows opened from the tray (`QuickSearchWindow`, `SettingsWindow`). The
  remembered position if a screen still shows it, brought back into that screen's work area; else
  centered on the active monitor.
- `PlaceOnOwnerMonitor`: the windows owned by the search window (`EditEntryWindow`, with or without
  HTML, `ImagePreviewWindow`). The owner's monitor, at the remembered bounds carried over to the
  same relative position; else centered at the XAML size. Each kind has its own `AppSettings`
  bounds, saved on `Closing` through `NormalBounds` (normal bounds even when maximized).

## WPF and Win32 pitfalls

Each of these cost a silent failure: no exception, no log. The rule that follows each one is
already in the code; keep it there.

- **`SetForegroundWindow` can be deferred silently**: the Windows foreground lock lets the call
  succeed without switching. Rule: clear the lock, attach the thread input, then poll
  `GetForegroundWindow` (`ForegroundActivator`), never trust a fixed delay.
- **`SendInput` fails silently on a wrong `cbSize`**: `NativeMethods.INPUT` must declare the full
  union (`MOUSEINPUT`, `KEYBDINPUT`, `HARDWAREINPUT`); `KEYBDINPUT` alone gives 32 bytes instead of
  40 on x64, and the call is refused with no C# exception.
- **A modifier still held at `SendInput`**: the user keeps `Alt` down after `Alt+Enter`, the target
  receives `Ctrl+Alt+V` and pastes nothing. Rule: `ReleaseModifierKeys` opens `SendPasteAsync`.
- **The clipboard echoes back**: the paste put on the clipboard fires our own `WM_CLIPBOARDUPDATE`.
  Rule: the `Clypher.InternalPaste` format is set with the content and checked by the listener.
- **A broadcast reaches no hidden window**: for the single instance, `FindWindow` on the known
  window name, then `PostMessage`. The listener is a hidden top-level `HwndSource`, not an
  `HWND_MESSAGE` window, precisely so that `FindWindow` finds it.
- **With `Alt` down, WPF reports `Key.System`** and puts the real key in `SystemKey`: a
  `case Key.Enter` guarded on `Alt` never matches, and an unhandled `Key.System` opens the WPF
  menu mode with a system beep. Rule: `case Key.System when e.SystemKey == …`, `e.Handled = true`.
- **Menu key and `Shift+F10`: a menu opened on `KeyDown` closes immediately**, the key release
  being a menu-close signal. Rule: open on `PreviewKeyUp`.
- **A `ContextMenu` lives in a popup outside the window's visual tree**: `RelativeSource
  AncestorType=Window` does not resolve from a `MenuItem`. It takes the keyboard focus (a `ToolTip`
  does not) and fires `Deactivated`. Rule: set its `DataContext` in the `Opened` handler, guard
  `Deactivated` with `_contextMenuOpen`, add no guard for tooltips.
- **`ToolTipOpening` is a routed event**: `e.Handled = true` on a container also cancels the
  tooltips of its children. Rule: start with `if (!ReferenceEquals(e.Source, sender)) return;`.
- **`DragMove()` swallows the `MouseLeftButtonUp` that follows**: a clickable surface that is
  neither a `Button` nor a `ListBoxItem` must handle `MouseLeftButtonDown` itself, with
  `e.Handled = true` in the bubbling phase, not `Preview` (a child `Button` must still get its
  press). The filter chips do (`OnChipPress`).
- **`ItemsSource.Clear()` rewrites `null` into a two-way `SelectedItem`**: the
  `CollectionChanged.Reset` makes the `Selector` drop its selection and push `null` back to the
  source, firing whatever the setter does. Rule: a suppression flag around the rebuild, checked in
  the setter (`_suppressGroupSearch`, `_suppressAppSearch`).
- **A sentinel that is removed leaves a `ComboBox` empty forever**: if the setter renormalizes
  `null` to a value already current, `SetProperty` returns false, nothing is notified. Rule: the
  sentinel is never removed; a refresh removes only the other items (`FilterApps`).
- **`ListBoxItem Focusable="False"` breaks click selection silently**: `SelectionChanged` never
  fires. Rule: `Focusable="True"` plus `FocusVisualStyle="{x:Null}"`, which hides only the dotted
  rectangle (`QuickSearchListBoxItemStyle`).
- **Fluent paints states in its templates, not in its styles**: a `Style.Trigger` on `IsSelected`
  or `IsMouseOver` has no effect, and a `Setter` on a `ComboBox` `Background` or `Foreground`
  desynchronizes the closed box from its popup. Rule: override the theme resource
  (`ListBoxItemSelectedBackgroundThemeBrush`, `ComboBoxDropDownBackground`…), as the generated
  brush fragments do for the accent.
- **`Setter TargetName` is valid only in the triggers of a `ControlTemplate` or a `DataTemplate`**;
  in `Style.Triggers` it throws a XAML parse exception. Rule: `DataTemplate.Triggers`, reading the
  ViewModel through `RelativeSource AncestorType=Window`.
- **A `Button.Content` that is not a string loses the implicit `AccessText`**: the `_` shows
  literally and the access key is gone. Rule: an explicit `<AccessText Text="…"/>` in the content.
- **A Fluent `MenuItem` shows no check mark without `IsCheckable`**, which toggles on every click,
  the active item included. Rule: rebuild the items at each opening (the tray Workspaces submenu).
- **The Fluent `ScrollViewer` scrollbar is an overlay**; right-aligned text is truncated. Rule:
  reserve the gutter with the `ScrollViewer` `Padding` (`Padding="0,0,14,0"`), never a custom
  template nor a global `ScrollBar` style.

## Conventions and security checks

- **Code**: nullable reference types on; `async`/`await` for every I/O; business logic in
  ViewModels and services, code-behind limited to pure WPF interaction; a comment only for a
  non-obvious *why* (a decision, an external constraint, a trap); a failure is logged
  (`ErrorLog.Write`), never swallowed.
- **Analyzers, blocking at compile time** (`Directory.Build.props`, the three projects):
  `AnalysisModeSecurity=All`, `CodeAnalysisTreatWarningsAsErrors=true`, `NuGetAudit` with
  `NuGetAuditMode=all`, `NU1903` and `NU1904` as errors. `CodeAnalysisTreatWarningsAsErrors` is
  what makes it bite: the SDK sets each CA rule to "warning" by identifier, which beats any
  category severity, and the property makes the compiler pick its `*_warnaserror` files. Strict
  build: `dotnet build Clypher.slnx -c Release -warnaserror`.
- **SQL**: every external value is a bound parameter, `ORDER BY` comes from an enum whitelist,
  and CA2100 and Semgrep's S2077 are errors. A `#pragma warning disable S2077, CA2100` is allowed
  only next to an interpolation of constant text (SQL fragments, parameter names, counts,
  migration scripts): external data in SQL is a vulnerability, not an exception.
- **P/Invoke**: `[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]` in
  `Clypher/AssemblyInfo.cs` and `Clypher.UiTests/NativeMethods.cs`. Every called DLL is a system
  DLL, resolved from `System32` only, never from the executable's folder or the `PATH`.
- **Regular expressions** built at run time always take a timeout (`TextTransformService.RegexTimeout`,
  `SearchRegex.MatchTimeout`): a catastrophically backtracking pattern on a content of up to
  `MaxContentLength` freezes the UI thread. The Semgrep rule `clypher-regex-sans-timeout` rejects
  the overloads without a `TimeSpan`. The fixed `[GeneratedRegex]` patterns have none.
- **Executables** are started by absolute path, arguments through `ProcessStartInfo.ArgumentList`
  (`Services/FolderOpener`): a bare name would be resolved by `ShellExecuteEx` from the current
  directory (Semgrep rule `clypher-executable-non-qualifie`). Copied content never changes: a
  transformation on the capture path is rejected (`clypher-transformation-a-la-capture`).
- **Semgrep** runs `p/csharp`, `p/security-audit`, `p/secrets` and the house rules of
  `.semgrep/clypher.yml` on the application and `outils` (`semgrep scan --config p/csharp
  --config p/security-audit --config p/secrets --config .semgrep/clypher.yml --metrics=off
  --exclude-rule csharp.lang.security.sqli.csharp-sqli.csharp-sqli Clypher outils`); the test
  projects are excluded through `.semgrepignore`, and `csharp-sqli` because CA2100 covers it.
- **gitleaks** scans the whole history. `.gitleaksignore` lists exact fingerprints
  (`file:rule:line`) of the dummy values used by the sensitive-content tests, never a path
  allowlist: a real secret added to those files later is still reported.
- **Tests**: `dotnet test Clypher.Tests`. One xUnit test per significant public behavior, mocks
  with Moq, for every pure logic (model, persistence, classifier, paths, referential integrity,
  resource invariants); the interface itself is verified by hand on an isolated instance. A test
  database (`DbTestHelper.CreateInMemoryDatabase`) replays every migration; `Clypher.Tests` reaches
  the internals of `Clypher` through `InternalsVisibleTo`. No test asserts a displayable string.
- **Commits** follow Conventional Commits; the changelog is generated by git-cliff (`cliff.toml`),
  never written by hand. `README.md` changes with any observable behavior, in the same commit.

## Out of scope

- Cloud or multi-machine synchronization; platforms other than Windows 11.
- Pasting into a window running as administrator: the UIPI wall is known, there is no elevation
  helper.
- RTF as a rich format; a rendered preview of the HTML in the edit window.
- Per-workspace settings, scripts, rules, excluded applications, groups or tags; a trim or purge
  policy per workspace.
- Switching the workspace automatically from the context (an RDP or virtual-machine window in the
  foreground); exporting a workspace before deleting it.
- A language selector: the language follows Windows.
