# CLAUDE.md — Nib

A nano-style console text editor for Windows. C#, single binary, TextMate syntax
highlighting, CUA clipboard bindings over nano muscle memory.

Personal project. Not Simkins work.

---

## Why this exists

Notepad is worse than nothing and `notepad.exe` breaks flow by leaving the
terminal. nano over WSL doesn't see Windows paths cleanly. The gap is a fast,
colored, console-native editor for config files that opens in under a tenth of a
second and closes without ceremony.

Scope discipline: **this is an editor for config files and short scripts.** It is
not an IDE. No LSP, no completion, no project tree, no plugins, no multiple
buffers. Every feature request gets measured against "would nano have this?"

---

## Stack

| Decision | Choice | Why |
|---|---|---|
| Language | C# / .NET 10 | Short P/Invoke story for the two hard parts; fast enough |
| Distribution | Framework-dependent single file, ReadyToRun | Needs .NET runtime installed; Jeremy has it |
| Rendering | Hand-rolled VT sequences over `WriteConsoleW` | No TUI framework. Full control, no dependency |
| Input | `ReadConsoleInputW` (INPUT_RECORD) | Structured records; sees resize and mouse, which `Console.ReadKey` cannot |
| Highlighting | TextMateSharp engine + our own vendored grammars | Real VS Code grammars and themes, curated file set |
| Buffer | `List<Line>`, whole file in memory | Target files are a few MB. Anything cleverer is unjustified |

`net8.0` also works if `net10.0` isn't installed. Change one line in the csproj.

---

## Layout

```
src/Nib/
  Program.cs     Main, --help, --version
  CommandLine.cs ParsedArgs and Parse
  Editor.cs      the loop: Run, Draw, Present (partial class; also
                 Editor.Files.cs, Editor.Search.cs, Editor.Modals.cs)
  Terminal/      NativeMethods, ConsoleHost, TerminalWriter, InputReader,
                 InputEvents, Clipboard, Screen (phase 2)
  Model/         TextBuffer, Line, Cursor, Selection, Undo/, FileIo   (phase 3)
                 Config (phase 6b), TextSearch, SearchState, TextStats (phase 6c)
  Highlight/     IHighlighter, TextMateHighlighter, GrammarStore,
                 GrammarManifest, ThemeMap, LanguageDetector,
                 RawGrammarFixup, StateEquivalence, Soak            (phase 5)
  Ui/            EditorView, StatusBar, HelpBar, Prompt               (phase 3+)
                 HelpScreen                                           (phase 6c)
  Commands/      Keymap, EditorCommands                               (phase 3+)
                 ReplaceWalk (the ^R loop, testable)
  Resources/     Grammars/*.json.gz, Themes/*.json.gz  (generated, committed)
grammars/manifest.json
scripts/        fetch-grammars.ps1, release.ps1 + release.settings.psd1,
                install.ps1, uninstall.ps1
tests/Nib.Tests/
CHANGELOG.md
```

### The one architectural rule

**`Model/` must never reference `Terminal/`.**

The entire editing core — buffer, cursor, selection, undo — has to be testable
without a console. Undo and selection interact in ways that produce subtle bugs,
and finding those through a TUI is miserable. If you find yourself wanting a
console handle inside `Model/`, the design is wrong.

`Ui/` depends on both. `Terminal/` depends on nothing.

---

## Build

```powershell
dotnet build src/Nib/Nib.csproj
dotnet run   --project src/Nib/Nib.csproj
dotnet test  tests/Nib.Tests/Nib.Tests.csproj

dotnet publish src/Nib/Nib.csproj -c Release
# -> src/Nib/bin/Release/net10.0/win-x64/publish/nib.exe
```

**Fast dev loop.** `dotnet run` pays ~2–4 s of build-orchestration overhead
(restore + up-to-date check) on *every* launch. That is the dev harness, not the
editor: the compiled binary starts in ~150 ms and the startup path is trivial
(parse args → `FileIo.Load` → `ConsoleHost.Acquire` → first render). To test at
real speed, build once and run the exe directly:

```powershell
dotnet build src/Nib/Nib.csproj          # once, after code changes
./src/Nib/bin/Debug/net10.0/win-x64/nib.exe [file]

# --no-build skips the rebuild but still pays ~1.5 s of MSBuild target
# resolution — better than a full `dotnet run`, but the direct exe is the win:
dotnet run --no-build --project src/Nib/Nib.csproj -- [file]
```

Refresh vendored grammars (not part of the build; the `.gz` files are committed):

```powershell
./scripts/fetch-grammars.ps1 -Force
```

**Releasing.** `./scripts/release.ps1 -Version x.y.z -Apply`, commit, push, then
`./scripts/release.ps1 -Publish -Apply` → `release/nib-x.y.z.zip` (exe +
`install.ps1` + `uninstall.ps1` + README, LICENSE, CHANGELOG + SHA256), tagged and on
GitHub with the CHANGELOG section as notes. Flow and refusals in `docs/RELEASE.md`,
build details in `docs/BUILD.md`.

`release.ps1` is a shared template and must stay **byte-identical** to it; nib's
values live in `scripts/release.settings.psd1`. A fix to the script belongs in the
template, then gets copied here. Run it from `pwsh`: Windows PowerShell 5.1 launched
from a PowerShell 7 window inherits 7's module path and dies on
`Import-PowerShellDataFile` (a template bug, not yet fixed there).

Two things about it are load-bearing:

- The release publish is **self-contained**; the csproj is not. `SelfContained=true`
  in the csproj would make every `dotnet build` copy the runtime into `bin/`, so
  `release.ps1` sets it on the publish command line instead. ~80 MB shipped vs
  ~1.3 MB for a dev build — that is the runtime, and it is what makes the zip work
  on a machine with no .NET.
- **Do not add `PublishTrimmed`.** TextMateSharp resolves grammar rule types
  reflectively; the trimmer strips them and it surfaces as a null grammar at
  runtime, not as a build error. `EnableCompressionInSingleFile` is also left off —
  it would halve the zip but decompresses on every launch, and startup is already
  135 ms against a 100 ms goal.

### PowerShell landmines

Both of these were found by running the thing, not by reading it. Same rule as
`Terminal/`: written down so they cost that time once.

**Editing user PATH corrupts it from both sides if you use the convenient API.**
`install.ps1` and `uninstall.ps1` read from `HKCU:\Environment` with
`DoNotExpandEnvironmentNames` and write back through `RegistryKey.SetValue` with the
value kind preserved. The code is duplicated on purpose (each script runs alone from
the install folder), so a fix goes into both.

- Read side: `[Environment]::GetEnvironmentVariable('Path','User')` *expands*
  `%USERPROFILE%`-style entries. Write that string back and you have silently
  replaced a variable someone wrote deliberately with a literal path.
- Write side: `[Environment]::SetEnvironmentVariable` stores a plain `REG_SZ`. A
  PATH that was `REG_EXPAND_SZ` comes back downgraded, and every surviving `%VAR%`
  in it stops expanding — the same corruption arriving from the other direction.
  This one is easy to miss because the *text* of PATH still looks perfect; only
  `GetValueKind` shows it.

Avoiding `SetEnvironmentVariable` means no `WM_SETTINGCHANGE` broadcast, so the
script sends one itself via `SendMessageTimeout` (not `SendMessage` — a hung
top-level window would block the installer indefinitely).

Jeremy's PATH used to end in `%USERPROFILE%\.dotnet\tools`; as of 2026-11-22 it
holds no `%VAR%` entries, so a round trip on it no longer exercises that case. It
does end in a trailing `;`, which is the third trap: filtering out empty entries
drops it, and the round trip comes back one byte short. `Split-PathList` keeps
empties and `Add-ToUserPath` appends *before* a trailing `;` for that reason.

Verify a change to that code by checking `GetValueKind('Path')` is still
`ExpandString` and the raw value is byte-identical after install-then-uninstall.
Install to a scratch folder with `-InstallDir` so the real install is not touched,
and save the raw value first.

**The install folder is not nib's just because it holds `nib.exe`.** Until 0.8.0
that was the whole guard, so `install.ps1 -InstallDir C:\tools` emptied a shared tools
folder on upgrade and `uninstall.ps1` deleted it. The installer now writes
`.nib-install` (one copied name per line), and both scripts delete only what it lists;
uninstall removes the folder only if it is then empty. A folder with no manifest is
accepted only if it holds nothing but `$LegacyNames` (what 0.7.x and 0.8.0 installed).
`Get-OwnedNames` is duplicated in both scripts like the PATH code; fix both. Do not
widen it back to "has nib.exe" to make an odd upgrade pass.

**Keep `scripts/*.ps1` pure ASCII.** None of them carry a BOM, so Windows PowerShell
5.1 decodes them as CP-1252, not UTF-8. A UTF-8 em dash is three bytes and the last
lands on an ASCII `"` in that code page — which terminates a string literal
mid-line and swallows everything after it. It does **not** raise a parse error: one
function absorbs the next and callers quietly run the wrong body. An em dash inside
a `Write-Host` string made `Add-ToUserPath` execute `Remove-FromUserPath`, and the
only visible symptom was a `-WhatIf` line with the wrong verb.

`ScriptEncodingTests` enforces this, and `release.ps1` runs the suite, so a
regression cannot reach a zip. When a script misbehaves in a way that makes no
sense, check the AST first — `Parser::ParseFile` and print each function's
`Extent.StartLineNumber`/`EndLineNumber`. A function spanning past its closing brace
names the bug immediately.

---

## Win32 landmines

These are all things that cost real time to diagnose. They are written down so
they cost that time once.

**Restore the console on every exit path.** Normal return, unhandled exception,
Ctrl+Break, and the window's close button are four separate paths. `ConsoleHost`
hooks all of them and `Restore()` is idempotent via `Interlocked`. Dying in raw
mode leaves the user's shell with no echo and no line editing — genuinely
hostile. Test this by killing the process mid-run.

**Root the console control handler delegate.** `SetConsoleCtrlHandler` stores a
raw function pointer. If the delegate is only reachable from a local, the GC
collects it and Windows calls into freed memory when the user closes the window.
It lives in a `static` field for this reason. Do not "tidy" it into an instance
field.

**`ENABLE_VIRTUAL_TERMINAL_INPUT` is deliberately OFF.** It converts keystrokes
into VT escape sequences delivered through `ReadFile`. We use `ReadConsoleInputW`
instead, which gives virtual key codes, modifier state, resize, and mouse in one
structured stream. Turning both on means parsing escape sequences for no gain.
(`ENABLE_VIRTUAL_TERMINAL_PROCESSING` on *output* is required and is on.)

**`ENABLE_PROCESSED_INPUT` off is what frees Ctrl+C.** This is the whole
mechanism. With it cleared, Ctrl+C arrives as an ordinary key event and no
`CTRL_C_EVENT` is generated at all.

The control handler *also* returns `true` for `CTRL_C_EVENT`, which in normal
operation is dead code — the event never fires. It is there because the input mode
was otherwise a single point of failure with nothing behind it: anything that
restored that flag for a moment would have Windows terminate the editor mid-edit
with the buffer unsaved. Ctrl+Break is left fatal on purpose, so there is always a
way out.

**A restore path that works makes a crash look like a clean exit.** `Restore()`
runs on unhandled exceptions too, so an editor that dies on a bug puts the terminal
back neatly and simply vanishes — no stack trace on screen, no clue anything went
wrong. That is what made a real crash in the selection code (a stale anchor
surviving a line join, then Ctrl+C indexing off the end of the buffer) read as "it
escaped once". The input loop now catches per keystroke, clamps the cursor and
reports on the message row, because the buffer is still in memory and the user can
still save it. Do not "clean that up" into a top-level handler — by the time it
unwinds that far, the buffer is gone.

**Clearing `ENABLE_QUICK_EDIT_MODE` requires setting `ENABLE_EXTENDED_FLAGS` in
the same call.** Otherwise the clear is silently ignored and you get no mouse
input with no error.

That clear is **conditional on the mouse setting** (`ConsoleHost.InputMode`). With
`mouse = false` quick-edit is left exactly as found, which is what makes the config
key worth having before the editor consumes mouse events at all: it hands the
terminal back its own drag-select-and-copy. `ENABLE_EXTENDED_FLAGS` is still set
either way — it is what makes the preserved quick-edit bit mean anything. The
arithmetic lives in `InputMode` rather than inline in `Acquire` so it can be tested
without a console; everything else in `Acquire` cannot be.

**AltGr looks exactly like Ctrl+Alt.** European layouts report AltGr as
RightAlt + LeftCtrl. Treating that as a chord means German users cannot type `@`
or `\`. `InputReader` checks for that combination plus a printable character and
treats it as text. Do not remove this because it seems like dead code on a US
layout.

**Open `CONIN$`/`CONOUT$`, not `GetStdHandle`.** Std handles may be redirected
(`nib file | more`, launched from a wrapper). nano does the same.

**A dead console throws; it must not be recovered from.** `InputReader.ReadBatch`
throws `ConsoleLostException` when `ReadConsoleInputW` fails. It used to return 0, the
same as "nothing decoded", and every input loop called it again forever. The
per-keystroke catch in `Editor.Run` excludes that exception on purpose, because modal
loops run inside it and recovering would put them straight back on the dead handle.

**Unsaved text gets a rescue copy when the console goes away, as nano does.** Closing
the window arrives as `CTRL_CLOSE_EVENT` on the control-handler thread, and the process
is killed when the handler returns; a failed read arrives on the loop thread. Both run
the same once-only `Rescue` in `Main` (`ConsoleHost.Closing` is the hook, so
`Terminal/` stays ignorant of buffers). `FileIo.WriteRescue` writes `<path>.save` or
`.save.N` with `FileMode.CreateNew` and never touches the real file. The handler-thread
read races an edit in theory; the loop is blocked in a read almost always, and a torn
copy beside an intact original is still better than nothing. Ctrl+Break is not rescued.

**`DISABLE_NEWLINE_AUTO_RETURN`** stops the console scrolling the whole buffer
when we write the bottom-right cell — which a full-screen renderer does on every
frame.

**`ReplaceFile` refuses a symlink.** Win32 error 1464, "This application does not
support the current operation on symbolic links", is what `File.Replace` throws when the
file being replaced is a reparse point. `~\.claude\CLAUDE.md` is a symlink into a
dotfiles checkout, so it loaded and would not save. `FileIo.Save` resolves the link to
its final target (`FileIo.ResolveLinkTarget`) and does the temp-and-replace *there*, so
the link stands and the checkout sees a normal edit. Two things about it are
load-bearing: the temp file goes in the **target's** directory, because link and target
need not share a volume and a cross-volume replace is a copy; and `buffer.Path` stays
the path the user typed, so the title row says what they opened. Do not "fix" this by
deleting the link and writing a plain file in its place — that silently detaches the
dotfiles setup, which is worse than the error was.

The unit test for this soft-skips when it cannot create a link (Developer Mode or
elevation is needed on Windows, and xunit 2 has no runtime skip), so a green run does
not prove it. Verify against the real `~\.claude\CLAUDE.md`.

**Clipboard ownership transfers on success.** After `SetClipboardData` returns
non-zero, the system owns the `GlobalAlloc` block. Freeing it is a use-after-free
for every other application on the machine.

**Never use per-character `Console.Write`.** One buffered `WriteConsoleW` per
frame. `WriteConsoleW` takes UTF-16 directly, so there is no console code page to
set and no encoding to get wrong.

---

## Rendering model (phase 2)

Front and back grids of cells (`char`, fg, bg). Each frame: draw into the back
grid, diff against the front, emit minimal cursor-move + SGR runs into
`TerminalWriter`, one flush. Swap.

Budget: a full 200×50 redraw well under a millisecond. If it isn't, the diff is
wrong or something is flushing mid-frame.

Every frame goes through `Editor.Present`: `BeginFrame` (DECSET 2026 synchronized
output, cursor hidden), the diff, the cursor move, then `EndFrame`, which shows the
cursor only if `EditorView.CursorVisible`. That flag is false when a wheel scroll has
left the caret outside the window; `CursorX`/`CursorY` are clamped onto the grid, so
showing the cursor there would put it on the wrong line. A new modal that paints its
own frame must call `Present`, not `Screen.Render` + `Flush` directly.

24-bit color via `ESC[38;2;r;g;bm`. Windows Terminal renders it exactly. If
`ENABLE_VIRTUAL_TERMINAL_PROCESSING` fails to set, we're on ancient conhost —
fall back to no highlighting rather than trying to approximate a theme in 16
colors.

**The line-number gutter takes columns off the left, and two places have to agree
about how many.** `EditorView.TextColumns` is the width the text actually gets;
`Editor.Draw` must hand *that* to `Viewport.EnsureVisible`, not `Screen.Width`.
Pass the screen width and the horizontal scroll stays calibrated to a window
wider than the one being drawn — on a long line the caret slides under the gutter
and the rightmost columns become unreachable, which looks like a scrolling bug
rather than a gutter one. `GutterWidth` is recomputed per frame rather than
cached, because a buffer crossing 999 to 1000 lines needs a wider gutter on the
very next frame.

---

## Highlighting model (phase 5)

TextMateSharp's API is line-at-a-time with an explicit carry state:

```csharp
ITokenizeLineResult r = grammar.TokenizeLine(text, stateIn, MaxTokenizeTime);
```

Cache the carry state per line. On edit, re-tokenize forward from the dirty line
and **stop as soon as a line's new carry state matches its cached one** — the rest
of the file is unaffected. In practice that's one or two lines. This is what makes
highlighting free on a 20k-line file.

**The cache is a side table in `Highlight/`, not fields on `Model/Line`.** Earlier
notes showed `line.Tokens` / `line.StateOut`; that would put TextMateSharp types
inside `Model/`, which exists to be testable with nothing but the BCL.
`TextMateHighlighter` keeps a `List<LineState>` index-aligned to buffer rows and
splices it in response to `TextBuffer.LinesChanged` — `(row, removed, inserted)`.
Splicing rather than discarding is the point: the rows below an edit keep their
cached state, and comparing against it is what lets the walk stop.

The event lives on `TextBuffer` rather than `EditorCommands` because undo and redo
mutate the buffer directly and would otherwise bypass it.

**Always pass a real timeout**, not `TimeSpan.MaxValue`. Oniguruma will backtrack
forever on a minified JavaScript line. VS Code does the same thing for the same
reason. Start at 50 ms.

**Never tokenize on the render path.** First paint is uncolored. `Editor.Draw`
brings the visible window up to date before `EditorView.Render`; the painter itself
never runs a regex.

**The rest of the file fills in on the loop thread, not a worker.** Planning notes
said background thread plus a concurrent queue. Marshalling *results* back is easy;
the problem is the input side — a worker would read `TextBuffer` while the loop is
editing it, and `Model/` is not thread-safe. Instead each frame spends a fixed
1.5 ms budget walking further down the file. Same user-visible behaviour, no race.
`IHighlighter.Pump()` is kept on the interface (a no-op today) so a future engine
can background its work without the loop changing.

That budget is the whole per-keystroke cost: repairing an edit converges in a line
or two, and everything else in the frame goes to lookahead. Raise it and the
ROADMAP's 5 ms edit budget goes with it.

**The window walk itself is unbudgeted, knowingly.** A first far jump (Ctrl+End on an
untouched file) tokenizes everything between the frontier and the window in one
frame: ~60 ms at 6k lines, ~300 ms at 20k. Measured and deferred 2026-11-29; the
open item in `docs/PROGRESS.md` says why a plain budget there is the wrong fix (the
loop only redraws on input) and what the right one needs.

### Grammars

21 files, ~1.2 MB raw, ~134 KB gzipped, embedded as resources. Sources and scope
names are in `grammars/manifest.json`, all verified against the live repos.

**We do not reference the `TextMateSharp.Grammars` NuGet package.** It ships 40+
languages and 20 themes we'd never open and is the single biggest contributor to
binary size. Engine only; bring our own grammars.

Two things about the set that will otherwise waste an afternoon:

- **YAML is six files.** `yaml.tmLanguage.json` is a dispatcher that delegates to
  `source.yaml.1.2` and `source.yaml.embedded`, which cross-reference the 1.0,
  1.1 and 1.3 variants. Load the dispatcher alone and you get zero highlighting
  with no error.
- **TOML comes from taplo, not VS Code.** VS Code ships no TOML grammar. The
  obvious alternative, `textmate/toml.tmbundle`, is plist format —
  [TextMateSharp loads JSON grammars only](https://github.com/danipen/TextMateSharp),
  so it cannot be used.

Markdown references 61 external scopes for fenced code blocks. The 16 languages
we ship will highlight inside fences; the rest render as plain text. That is
correct degradation, not a bug.

TypeScript is two grammars, not one. `source.ts` and `source.tsx` are separate
files upstream — VS Code generates JavaScript's grammar *from* TypeScript's rather
than the other way round — so `.tsx` needs its own vendored file and gets nothing
from `source.ts`. Both went through `RawGrammarFixup` and `GrammarStore` clean on
the first try, which is not the norm for this set.

### TextMateSharp landmines

Four things that each looked like a different bug than they were. All four are
covered by `GrammarStoreTests`, which loads every grammar *and makes it tokenize* —
rule compilation is lazy, so loading alone proves nothing.

**Inflate the resource fully before parsing.** `GrammarReader.ReadGrammarSync`
does not survive a non-seekable stream. Handing it a `StreamReader` over a live
`GZipStream` silently loses characters on the larger grammars — Python and
JavaScript came back null, and XML and YAML failed later as a cast error deep in
rule compilation. `GrammarStore.OpenResource` copies to a `MemoryStream` first.

**Some VS Code grammars are malformed in ways VS Code tolerates.** All three YAML
variants park a `"comment"` string inside a `captures` map, and XML's JSP comment
rule has `"end"` and `"name"` nested inside `captures` where they belong beside it,
plus a sibling rule with a `begin` and no `end`. VS Code only reads numbered
capture keys and treats an end-less pattern as a match rule; TextMateSharp casts
every capture value to `IRawRule` and builds a begin/end rule with a null pattern.
`RawGrammarFixup` repairs both on load. Markdown is collateral damage — compiling
it resolves its fenced-code include of `text.xml`.

The fix is at load time, not in `fetch-grammars.ps1`, so the vendored `.gz` files
stay byte-identical to upstream and a re-fetch diff shows real upstream change.

**`StateStack.Equals` is not structural.** It returns false for two stacks
identical in depth, rule id, end rule and scope path. This hides for most grammars:
when a line leaves the state untouched TextMateSharp returns the *same* object, so
reference equality happens to hold and JSON, INI, TOML, PowerShell and Python
converge after two lines. YAML rebuilds its stack every line, so it never converged
and every keystroke re-tokenized the entire visible window. `StateEquivalence`
compares the chain properly — rule identity and scope paths, deliberately not the
enter/anchor positions, which legitimately differ between equivalent states.

Given YAML is most of what this editor is for, do not "simplify" that back to
`Equals`.

**Onigwrap's Oniguruma gets `[A[^B]]` wrong.** A union with a nested negated
class matches nearly anything once the negated part holds a property or a range
past ASCII: `[\x{85}[^\p{Cntrl}]]` matches `\n`. `[x[^\n]]` and the `&&[^...]`
intersections are fine, so it hides. YAML 1.2 starts a plain scalar with exactly
that class, so the scalar opened on the bare newline after `---` or `key:` and its
`while` ate every line below as one string, each `:` flagged invalid. It looked
like a theme bug (orange keys, red colons). `RawGrammarFixup` rewrites the class to
`(?:[A]|[^B])` on load. TextMateSharp 1.0.70 has the same bug; 2.x and 3.x change
the API `StateEquivalence` uses, so an upgrade is its own job. When one lands, drop
the rewrite and see whether the `Yaml_*` tests still pass.

### Native dependency

TextMateSharp wraps Oniguruma through the `Onigwrap` native library. Consequences:

- `IncludeNativeLibrariesForSelfExtract=true` is required for single-file
  publish. First launch extracts to `%TEMP%\.net\nib\<hash>`.
- There was a [historical heap-corruption report](https://github.com/dotnet/runtime/issues/65443)
  combining Onigwrap with `PublishSingleFile`. **It does not reproduce**
  (2026-07-27): `nib --soak` over a published single-file build did 2.3 M lines and
  18.5 M tokens across 20 passes, plus 40 process launches, with zero errors and a
  flat 87 MB working set. Re-run `nib --soak <dir> <passes>` after any TextMateSharp
  or .NET upgrade rather than assuming it stays fixed.

The highlighter is behind `IHighlighter` anyway, so the engine stays swappable if
that ever changes.

---

## Configuration (phase 6b)

`%APPDATA%\nib\config.toml`, six keys, no schema:

```toml
[editor]
theme = "dark-plus"
tab_width = 8
mouse = true
line_numbers = false

auto_indent = false
tabs_to_spaces = false
```

**Precedence is command line > config file > default**, and the thing that makes
that work is that every settings field on `ParsedArgs` is nullable. With plain
values there is no way to distinguish "`--no-mouse` was not passed" from "mouse is
false", so a config key could never beat a flag nobody typed. Don't tidy the `?`
away.

**A bad command line exits 2; a bad config line does not.** `CommandLine.Parse` puts
every problem on `ParsedArgs.Problems` and `Main` prints them and returns 2 before the
console is acquired: the user is typing that line now and wants the error in their
shell. `config.toml` persists, so its problems open the editor and report on the
message row. Do not unify the two. A flag consumes its value only when the value is
valid (`--tab-width a.conf` keeps the file), and `--` ends options, which is what keeps
a file named `-x` openable now that `-x` is an error.

`Model/Config.cs` is console-free like the rest of `Model/`, which is why `Load`
takes the valid theme ids as a parameter instead of asking `GrammarManifest` for
them. The parser is hand-rolled — a TOML package for one table and four keys would
be a dependency and 99% dead code, and the no-third-party rule stands.

**A malformed config never stops the editor opening.** The line is ignored, its key
keeps the default, and the message row reports it in the error style. `tab_width =
0` is a reported problem rather than a silent clamp: it is a typo, and honouring it
divides by zero in `TabStops.NextTabStop`. An unknown theme resolves to null in
`Config` rather than being handed down, because one layer further on it is just
"no match" with nobody left to report it.

Nib never writes this file. There is no `--write-config` and no directory creation.

`auto_indent` and `tabs_to_spaces` are config-only — no CLI flag, so no nullable on
`ParsedArgs` for them. Both live on `EditorCommands` as plain settable bools so the
tests set them after construction. Auto-indent copies only the whitespace left of
the caret (nano's rule) and rides in the *same* `ApplyReplace` as the line break, so
it is one undo step. Tabs-to-spaces measures from the selection start when there is
one, because that is where the spaces land once the selection is typed over; it uses
`Cursor.TabWidth` so the caret and the expansion can never disagree about the stop.

**`^S` asks when the file changed on disk.** `TextBuffer.DiskWriteTimeUtc` is the
target's last-write time at load (taken *before* the read, so a racing write errs toward
asking) and after each save. `FileIo.ChangedOnDisk` compares it; a file that appeared
where there was none counts as changed, a deleted one does not. The check lives in
`Editor.WriteTo` and fires only for the buffer's own path. A sync client that rewrites
the timestamp without changing content gives a false prompt; that is the safe direction,
so do not "fix" it by comparing content.

**`^O` is Save As and must always prompt.** It shared `EditorAction.Save` with `^S`
until 2026-09-12, and `DoSave` only prompts on a pathless buffer — so on any real
file `^O` silently overwrote. `KeymapTests` pins the two actions apart. Save As
pre-fills the current path, asks before writing over a *different* existing file,
and relies on `FileIo.Save` rebinding `buffer.Path` so the title and the next `^S`
follow the new name. The highlighter is not re-detected after a rename to another
extension; reopening is 150 ms and that is the fix.

## Search and replace (phase 6c)

`Model/TextSearch.cs` is console-free like the rest of `Model/`, so the scan and all
the wrap arithmetic are testable with nothing but the BCL. Matches never span a line
break — this is a config editor, nano is line-based for the same reason, and it keeps
the scan a plain `IndexOf` per row.

**Replace-all is one undo step without a compound-edit type.** `Edit` is already "at
`Start`, `Removed` became `Inserted`", so the whole run is a *single* Edit spanning
the first hit to the last, with the replacements baked into the inserted text: one
`ApplyReplace`, one `LinesChanged`, one `^Z`. The new span is stitched out of
`GetRange` calls over the gaps between matches, which is what keeps per-line endings
intact through a multi-line replacement.

The cost is that the undo entry holds that span twice over — on a file where the
first and last hits bracket everything, that is the file twice. At a few MB that is
cheaper than a second kind of undo record. Do not "fix" it by adding an edit-group
stack; undo is the one part of this codebase that does not want more moving parts.

Confirm-each is deliberately one step **per** hit. It is a per-hit gesture, and
per-hit undo is what matches it.

**Always resume scanning from the end of the *inserted* text, never from the match
start.** Otherwise replacing `a` with `aa` finds the replacement inside itself and
never terminates. Applies to `ReplaceMatch`'s caret placement and to `FindAll`'s
advance, and it looks fine under every test term that is not a substring of its own
replacement.

**Backwards search has to start from the near end of the selection.** After a hit the
caret sits on the far end, so searching backwards from the caret finds the same match
again and `Shift+F3` never moves. Forward needs no such handling — the caret being
past the match is exactly what makes `F3` walk.

Whole-word is `IsLetterOrDigit || '_'`, deliberately **not** the whitespace-delimited
words `Cursor.WordLeft`/`WordRight` use for `^arrow` movement: under that rule `foo,`
is one word and a whole-word search for `foo` would refuse to match it.

Direction is keys (`F3` / `Shift+F3`), not a toggle. `InputReader` casts
`wVirtualKeyCode` straight to `ConsoleKey`, so VK_F3 arrives as `ConsoleKey.F3` with
a zero `UnicodeChar` — it displaced nothing and types nothing.

**`^F` is a mode: the prompt stays open and every Enter advances.** `RunPrompt` grew an
`onSubmit` hook that returns whether to stay open; passing null keeps the accept-on-Enter
behaviour that Save-as, `^G` and both halves of `^R` still want. The walk compares the
whole `SearchQuery` — a record struct — against the last submitted one, so an edited term
and an `Alt+C` mid-walk are the same case: both restart the search rather than advancing
under the old rules. Don't decompose that into separate term and toggle checks.

**The status had to move onto `Prompt`, because `ActivePrompt` displaces `Message`.**
`EditorView.DrawMessage` paints one or the other, never both, so with the find prompt up
there was nowhere for "Search wrapped" to appear until it closed — by which time the
answer is stale. `Prompt.Status` is painted as its own run in its own colour after the
input (`DrawPrompt`), which is what lets "Not found" read as an error on a row that is
otherwise the amber of a prompt still waiting. The caret is placed off
`Label.Length + Caret`, so a run appended after the input cannot disturb it. `Describe`
is the single outcome→text mapping shared by that status and by `Report`'s message row;
they said different things about the same outcome while it was written out twice.

**`^R` scopes to the selection, and `CurrentSelection()` must be called before the first
search.** The walk is `Commands/ReplaceWalk.cs`, which takes the per-hit question as a
`Func<ReplaceAnswer>` so `ReplaceWalkTests` drive it with scripted answers; the editor
only prompts and reports. A hit calls `SelectRange`, which overwrites the very selection the pass is
bounded by. `Model/ReplaceScope.cs` holds the bound and its arithmetic, console-free like
the rest of `Model/` — the `Editor` methods around it are untestable, and this is the part
with edge cases. Its whole design rests on **replacements never moving a row**: term and
replacement both come from a one-line prompt and matches never span a line break, so
`AfterReplacing` is a column adjustment on `End.Row` rather than a remap. That adjustment
is load-bearing: skip it and a growing replacement walks the last match of a selection out
of bounds, which looks like a replace that stopped one hit early rather than a bug. `A`
inside a scope goes through `ReplaceAll`'s `to` bound, and a match straddling that bound is
*outside* it — replacing it would rewrite text the user did not select.

**`^W` counts, and its word rule disagrees with search's on purpose.**
`Model/TextStats.cs` calls a word a run of non-whitespace — `wc -w`'s rule, nano's,
and the one `Cursor.WordLeft`/`WordRight` use for `^arrow` movement. Whole-word
*search* counts letters, digits and underscore instead, so `foo,bar` is one word to
move through and two to match. Both are right for what they do; don't "unify" them.

Chars counts line terminators (a CRLF line costs two) because they are characters the
file holds. It is a character count, not a byte count.

`TextStats.LineCount` is the one definition of the nano-style "a trailing empty
unterminated line isn't a line" rule, shared by `^W` and by the "Wrote N lines"
message. Two counts of the same buffer that differ by one make both untrustworthy.

**`HelpBar.Hint` is gone; `^H` opens `Ui/HelpScreen`.** The hint could not hold the
keymap once `^F` and `^R` existed — the rows were at 72 and 74 columns and the hint at
77, against 80. `HelpScreenTests` pins every line against 80 columns *and* the whole
page against a 24-row window, because `RenderOverlay` clips in both directions
without complaint. The page is at that 22-line limit: the mouse line cost the blank
separator before "Display and counts", and the next line added has to pay the same way.

## Mouse (phase 6d)

`Ui/MouseHandler` is the `Keymap` of the mouse: it turns decoded events into caret,
selection and viewport changes, and `Editor.Run` only dispatches to it. It lives in
`Ui/` because it needs `EditorView` for the geometry as well as `EditorCommands`, and
`Commands/` does not reference `Ui/`.

**Every click and drag goes through `EditorCommands.Move` with the same `extend` flag
Shift+arrow uses.** That is what makes a mouse selection the keyboard selection —
same anchor, same range, same clearing — rather than a second implementation that
drifts. Do not have the handler touch `Selection` directly.

**A drag is `MouseAction.Move` with `Buttons.Left` set, never a repeated press.** The
old decode collapsed `dwButtonState` to ButtonDown/ButtonUp and threw the bit away on
moves, so a drag was indistinguishable from a hover. `InputEvent.Buttons` now rides on
every mouse event. The handler also keeps a `Dragging` flag, because a Move with Left
held after a press that landed on the title row must not select; and every modal is
reached through the `EditorAction` switch, so one `CancelDrag()` after any non-`None`
action stops a button-up swallowed by a prompt from leaving that flag stuck on.

**Wheel scrolls the viewport only; the caret stays put.** `Draw()` used to call
`EnsureVisible` unconditionally, which would snap the view straight back. `Editor`
now has `_followCaret`: a wheel clears it, any key or click sets it, and `Draw` skips
`EnsureVisible` while it is off. `ClampVertical` still runs every frame. The nano
alternative — drag the caret along with the scroll — grows a live selection while the
user is only looking, which is why it lost.

**Right-click pastes at the caret, not at the pointer.** Windows Terminal's convention.
Moving the caret first would put the paste wherever the pointer happened to be resting
rather than where the user was working.

`EditorView.HitTest` is the inverse of `PlaceCursor` and has to agree with it about the
title row, the gutter and the horizontal scroll, or a click lands one cell off from
where the caret then paints. `HitTestClamped` pulls an off-area row into the text area
for a drag that has left the window. Both resolve a click inside an expanded tab to the
tab via `TabStops.DisplayToCharColumn`.

The message row clears on a keystroke, a press or a double-click — not on a move, a
release or a wheel detent (`ClearsMessage`). With the mouse captured the console emits
a record per pointer move, and clearing on those wiped "Wrote 42 lines" for a gesture
that is not intent.


## Changelog

`CHANGELOG.md` at the repo root is the release notes. `release.ps1 -Version` rolls
`## Unreleased` into the version section, and `-Tag`/`-Publish` refuse unless the
newest section matches the csproj `<Version>`.

- **Every user-visible change adds a line under `## Unreleased`, in the same commit
  as the change** (or the same PR, if the PR is the unit). A PR that changes
  behaviour without touching the CHANGELOG is not done.
- User-visible means what someone who runs or installs nib would notice: keys,
  config keys, CLI flags, file handling, install/uninstall behaviour, fixed bugs.
  Refactors, tests and internal docs do not get entries.
- Group under `### Added`, `### Changed`, `### Fixed`, `### Removed`. Write for the
  user, not the code: "`^O` now always prompts", not "split `EditorAction.SaveAs`".
- Never edit a released version section, and never write the version heading by
  hand; `-Version` writes it with the date.

## Coding conventions

- File-scoped namespaces, nullable enabled, `TreatWarningsAsErrors`.
- No third-party packages beyond TextMateSharp. If something needs a library,
  first ask whether it needs doing.
- Comments explain *why*, especially in `Terminal/` where the code is a
  transcription of undocumented-feeling Win32 behavior. Don't restate the call.
- Allocation discipline in the render and input paths only. Elsewhere, clarity
  wins — this is a config-file editor, not a database.
- Ordinal string comparison everywhere. `InvariantGlobalization` is on.

---

## Status

- **Phase 1 — terminal foundation: verified on hardware (2026-07-26).**
  `Program.cs` is an interactive probe, not an editor. All five checks confirmed
  on a real console; the foundation is cleared for phase 2.
- **Phases 2–5 implemented and unit-tested.** Phase 5 landed 2026-07-27; daily use
  since has discharged most of the interactive acceptance for phases 3–5.
- **Phase 6 in progress (458 tests, CI on every push and PR).** 6a (keymap/startup papercuts, TypeScript),
  6b (config.toml) and 6c (search, replace, `^H` help screen, `^W` counts) all
  landed 2026-08-23; 6d (mouse) landed 2026-09-19. All four want a hardware pass.
  See `docs/ROADMAP.md` and `docs/PROGRESS.md`.


### Corrections carried forward

Early planning said to enable `ENABLE_VIRTUAL_TERMINAL_INPUT` on stdin *and* use
`ReadConsoleInputW`. Those are contradictory. The INPUT_RECORD path is the right
one, so VT input mode is off. Noted here because the wrong version may appear in
older notes.

Startup is **~135 ms**, not the sub-100 ms the ROADMAP asks for, and that is .NET
runtime start: a pre-phase-5 build measures 138 ms on the same machine and phase 5
measures 135. Highlighting adds nothing to it — grammars load lazily, per scope,
after the console is up. Getting under 100 ms means NativeAOT, which the Onigwrap
dependency currently rules out. Don't go looking for it in the highlighter.
