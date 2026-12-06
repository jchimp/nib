# Project Progress

## Current Focus
Phase 6 (polish). 6a/6b/6c all landed 2026-08-23; a senior review pass over 0.6.2 the same day found and
fixed a real rendering bug (tabs painted over the line-number gutter). 6d (mouse) landed 2026-09-19, verified on hardware,
and flipped `mouse` back on by default. A second review pass over 0.8.0 (2026-11-28) found the installer
deleting folders it did not own; that, the frame-flicker fix, CI and pinned packages landed 2026-11-29.
The save-over-a-changed-file check landed the same day. 2026-11-29 also: rescue `.save` on a dying console,
fsync before replace, the Up/Down column fix, the `Program.cs` split with `ReplaceWalk` under test, and CLI
errors that exit 2. 2026-12-05: YAML highlighting fixed for nested maps and `---`. 458 tests green. All review findings are closed or deferred; what is left is the hardware
passes below.


## Open Todos
- [x] Phase 1 — terminal foundation (verified 2026-07-26)
- [x] Phase 2 — renderer: Screen diff, viewport/scroll, tab expansion, resize, debug frame timer
- [x] Phase 3 — editing core: TextBuffer, Cursor, FileIo (byte-for-byte round trip covered first), nano chrome, Keymap
- [x] Phase 4 — selection, clipboard, undo: unified edit model, coalescing undo/redo, selection, CUA + ^K/^U clipboard
- [x] Phase 5 — syntax highlighting: vendored grammars/themes, lazy GrammarStore, ThemeMap, language detection, convergence-cached incremental tokenization, `--theme` + Alt+T
- [x] Replaced throwaway `Ui/FileDocument` with `Model/TextBuffer` + `Model/FileIo`
- [x] Phase-3/4/5 interactive acceptance — answered by field use rather than a scripted run: daily editing of real config and code files at home and work, no data loss, no shell left broken, selection/clipboard/undo and colour all behaving
- [ ] The three checks daily use does *not* cover, worth one five-minute sitting: (1) colour in legacy `conhost` as well as Windows Terminal, and clean degradation if VT processing cannot be set; (2) copy → Notepad/browser → back round-trips line endings; (3) a save interrupted mid-write leaves the original intact
- [ ] Phase 6a hardware pass: `nib newfile.conf` then ^S; `nib +500 <file>`; ^G with a junk value and with Esc; ^H; the 80-column help rows; a real `.ts`/`.tsx` file coloured
- [ ] Phase 6c hardware pass: `^F` then `F3` through a wrap and `Shift+F3` back out; `Alt+C`/`Alt+W`
      inside the prompt (the label badges change and so do the hits); a term that is not there reports in
      red with the caret unmoved; `^R` answering Y, N and then A, with one `^Z` undoing the whole A run;
      `^H` at 80 columns and on a 24-row window; `^W` with and without a selection
- [x] Phase 6d hardware pass: click, drag, Shift+click, double-click, right-click paste, wheel all work
      in Windows Terminal (2026-09-19)
- [x] Selection flickers on double-click and at the end of a drag: frames now hide the cursor and are
      bracketed in DECSET 2026 synchronized output (2026-11-29)
- [ ] Hardware check of that fix: double-click a word and end a drag in Windows Terminal, no flicker; wheel
      the caret out of view, no cursor on screen; any key brings both back. If the flicker survives, teach
      `--probe` to log button-carrying moves and capture the real event sequence
- [ ] Phase 6b hardware pass, on the back of 6a:
 a config with all six keys non-default takes effect; `--theme` overrides it and `--no-config` ignores it; `mouse = false` gives the terminal its drag-select back and `mouse = true` takes it away; a corrupt line reports in red on the message row and the editor still opens
- [x] Keep the committed `tests/fixtures/sample-10k.txt` (decided 2026-11-29: it never changes, a generator would be more code)
- [ ] Consider re-running `nib --soak` on any TextMateSharp or .NET upgrade — it is the only thing standing between us and the Onigwrap heap report

From the 2026-08-23 review (`docs/private/review/2026-08-23/01-findings.md`, local only), in the order it recommends. Done ones
are checked so the list stays a record of the whole pass rather than only what is left:
- [x] **H-1** Tab cells painted without the gutter offset, erasing the line number and shifting the selection highlight
- [x] **H-2** Mouse captured by default while every event is discarded; message row also wiped by pointer movement
- [x] **L-4** `src/Nib/UI` renamed to `src/Nib/Ui` to match the namespace and the docs
- [x] **M-2** Pin `xunit`/`xunit.runner.visualstudio`/`Microsoft.NET.Test.Sdk` off `2.*`/`3.*`/`17.*` — the release gate runs on packages that can drift. Pinned exactly; lock files tried and dropped (see 2026-11-29)
- [x] **M-3** A `windows-latest` build+test workflow, so 352 tests and `ScriptEncodingTests` run at push rather than only at release
- [x] **H-3** Save silently clobbers a file changed on disk since load — stash the mtime and route a mismatch through the existing `Confirm`. The one real data-loss path
- [x] **M-5 / L-1** Bad `--tab-width`/`--theme` values, unknown flags and extra positional args are all silently ignored. Done 2026-11-29, but not via the message row: they print and exit 2 (decided: a typed command line wants an immediate error; config.toml persists, so it still opens and reports)
- [x] **M-6** `FileIo.Save` does not flush to disk before `File.Replace`, so the "never a truncated config" comment overstates the guarantee
- [x] **M-4** `ReadBatch` returns 0 both for "nothing decoded" and for a failed `ReadConsoleInputW`, so a dead console handle busy-spins the loop instead of blocking
- [x] **M-7** Extract `Editor` from the 863-line `Program.cs` and get `DoReplace`'s walk under test (2026-11-29)
- [ ] **M-1 (deferred 2026-11-29, Jeremy's call: leave it for now)** The unbudgeted `Walk(windowEnd, null)` in
      `TextMateHighlighter.TokenizeWindow`: the first far jump into a region (Ctrl+End, `^G 20000`) tokenizes
      every line between the frontier and the window before the frame shows. ~15 ms per 1,000 lines:
      ~60 ms at 6k, ~300 ms at 18-20k (table in the 2026-11-29 log). Invisible on normal config files.
      If it is ever worth cleaning up: a budget on that walk alone is *not* the fix, because the loop only
      draws when input arrives and the window would stay uncoloured until the next key. It needs
      `InputReader` to wait with a timeout (`WaitForSingleObject` on the input handle) while the
      highlighter has work left, so idle frames keep colouring; then budget the window walk and let the
      first frame paint partly plain. `HighlightBudgetTests.Jumping_to_the_end_of_a_20k_line_file_completes`
      is the measurement to rerun before and after
- [x] **L-2** `Cursor.Up()` at row 0 and `Down()` at the last row reset the desired column the class exists to preserve
- [x] **L-3** A line clipped at the right edge loses its trailing selection cell. *Not a bug* (2026-11-29): the
      skipped cell would land at `sx >= width`, the same test that stops it being drawn, so it is never visible

From the 2026-11-28 review (`docs/private/review/2026-11-28-2255/01-findings.md`, local only). The items it
carried over from August are tracked above, not repeated here:
- [x] **H-1** `install.ps1`/`uninstall.ps1` treated any folder holding `nib.exe` as theirs and emptied or
      deleted it; now a `.nib-install` manifest says which files are nib's
- [x] **M-1** Frames painted with the cursor visible and unsynchronized; cursor shown on the wrong line after
      a wheel scroll
- [x] **L-1** `--help` said the mouse is off by default
- [x] **L-2** Four comments with double-encoded em dashes
- [x] **L-6** This file pointed at the old `.review/` path and said the config had four keys
- [x] `scripts/old/` removed; the pre-0.8 release script is at `git show e42123c:scripts/old/release.ps1`
- [x] **L-5** `release.settings.psd1` names the NAS `\\CONAS01` in a public repo. Closed 2026-11-29: it is a
      home NAS

## Progress Log

### 2026-12-05 (README screenshot)

- The README shows `docs/images/nib-yaml.png`: `nib -l demo/demo.yaml` at 90x30, Dark+. It replaces
  the `demo.py` shot from #16, which was used only because YAML highlighting was broken until #17.
- Made without a visible window: nib runs in a hidden ConPTY (`pywinpty`), its output is replayed into
  `pyte`, and the grid is drawn to PNG in Cascadia Mono. The colours are nib's own output. The capture
  scripts were not committed; redo it the same way after a visible change.

### 2026-12-05 (YAML highlighting after `---` and empty-value keys)

- Found while taking the README screenshot: in `demo/demo.yaml` every line after `---` was one plain
  string, keys orange and colons red. Same after any `key:` with nothing after it, so every nested map.
- Cause: the Oniguruma in Onigwrap 1.0.6 evaluates `[\x{85}[^\p{Cntrl}]]` as matching `\n`. YAML 1.2's
  plain-scalar start uses that class (19 times across yaml-1.2 and yaml-embedded), so the scalar opened
  on the end-of-line. Isolated with direct `OnigScanner` probes; the intersection forms are correct.
- Fix: `RawGrammarFixup` rewrites `[A[^B]]` to `(?:[A]|[^B])` at load. Vendored `.gz` files untouched.
  TextMateSharp 1.0.70 has the same bug; 2.x/3.x break `StateEquivalence`, so no upgrade.
- New `GrammarStoreTests`: a key after `---` and after an empty-value key is `entity.name.tag.yaml`, and
  `sample.yaml` has no `invalid` token. All four fail without the rewrite. 458 tests green.

### 2026-11-29 (far-jump measurement, timing tests run alone)

- Far jump, first time into a region (Ctrl+End from the top, nothing tokenized below the window), on the
  workstation, three runs each:

  | File | Lines | Jump to end |
  |---|---|---|
  | `HighlightBudgetTests` synthetic YAML | 20,000 | 274 ms |
  | TSX grammar JSON, x3 | 18,004 | 280-377 ms |
  | TSX grammar JSON | 6,001 | ~61 ms |

  Linear in the distance, about 15 ms per 1,000 lines. Paid once per region: the cache keeps the states, so
  a second jump there is a window's worth. Invisible on the few-hundred-line configs nib is for.
- The fix, if wanted, is not a budget on `Walk(windowEnd, null)` alone: the loop only draws when input
  arrives, so a budgeted window would stay uncoloured until the next key. It needs `InputReader` to wait
  with a timeout while the highlighter has work, so idle frames keep colouring.
- `HighlightBudgetTests` now runs in a non-parallel `Timing` collection. The edit test takes ~2.1 ms alone
  (five runs) against its 5 ms limit; its one failure was under load from the parallel suite.

### 2026-11-29 (command-line errors)

- `ParsedArgs.Problems`: unknown option, `--tab-width` missing/non-numeric/out of range, `--theme` missing or
  not in the manifest's theme ids, a second file, a third `--soak` positional. `Main` prints each as
  `nib: ...`, then "Run nib --help for usage.", and returns 2 before the console is acquired.
- `--tab-width` consumes its value only if it parses as a number, so `nib --tab-width a.conf` keeps the file.
- `--` ends options, needed now that an unknown `-name` is an error. `Parse` takes the theme ids as a
  parameter so it stays testable without the embedded manifest; `Main` loads the manifest once for both.
- Checked against the built exe: five bad command lines, each printed its problem and exited 2. 454 tests.

### 2026-11-29 (Program.cs split, ReplaceWalk)

- `Program.cs` (964 lines) is now `Program.cs` (Main, help, version, 212), `CommandLine.cs` (`ParsedArgs`,
  `Parse`) and `Editor` as a partial class over `Editor.cs` (loop, draw), `Editor.Files.cs` (save, quit),
  `Editor.Search.cs` and `Editor.Modals.cs`. Bodies moved byte for byte by line range; no behaviour change.
- The ^R loop moved to `Commands/ReplaceWalk.cs`, with the per-hit question as `Func<ReplaceAnswer>`.
  `ReplaceWalkTests`: 12 cases (Y/N/A/Esc, top start, wrap stop, selection bound, growing replacement, A in a
  selection, caret and selection put back, absent term, `a` -> `aa`). 443 tests.
- Seen while testing: `HighlightBudgetTests.An_edit_in_a_20k_line_file_re_tokenizes_within_the_frame_budget`
  failed once (5 ms wall-clock limit, first run after a build) and passed on three reruns. Flaky, not caused
  by this change; it can fail CI the same way.

### 2026-11-29 (rescue save, fsync, cursor column)

- **Dying console.** `ReadBatch` returned 0 on a failed read, the same as "nothing decoded", so all five input
  loops spun. It now throws `ConsoleLostException`; the per-keystroke catch excludes it so it unwinds every
  loop, and `Main` writes a rescue copy and exits 1. Closing the window is the more common way to lose the
  console and arrives as `CTRL_CLOSE_EVENT` on the handler thread, not as a failed read, so
  `ConsoleHost.Closing` runs the same rescue from there before `Restore()`. Ctrl+Break is excluded on
  purpose. Once-only via `Interlocked`.
- `FileIo.WriteRescue`: `<path>.save`, then `.save.1`..., `FileMode.CreateNew` so nothing is ever overwritten,
  encoding and BOM kept, buffer stays modified. `nib.save` in the current directory for an unnamed buffer.
- `FileIo.Save` writes the temp file through a `FileStream` and `Flush(flushToDisk: true)` before the replace.
- `Cursor.Up`/`Down` at the buffer edges no longer call `RememberColumn`.
- Not verified on hardware: closing a window over a modified buffer. 431 tests.

### 2026-11-29 (save asks when the file changed on disk)

- Closes August's H-3, the one data-loss path. `TextBuffer.DiskWriteTimeUtc` is stamped by `FileIo.Load`
  (before the read, so a write landing during it errs toward asking) and by `FileIo.Save`; both use the
  symlink target's time. `FileIo.ChangedOnDisk` is true when the time moved or a file appeared where there
  was none; false when the file is gone. `Editor.WriteTo` checks it only for the buffer's own path, since
  Save As to another path already asks. N answers "Not saved; ^O saves under another name". Seven tests.
  420 tests.

### 2026-11-29 (review fixes over 0.8.0)

- **Installer ownership.** Both scripts used "the folder has `nib.exe`" as proof the folder was nib's, then
  removed everything in it. `install.ps1` now writes `.nib-install` listing the names it copied; upgrade and
  uninstall delete only those, and uninstall removes the folder only if it is then empty. A folder without a
  manifest passes only if it holds nothing but what 0.7.x/0.8.0 installed. Install also refuses when a
  release file would overwrite a file that is not nib's. Verified under both Windows PowerShell 5.1 and
  PowerShell 7 against scratch folders: fresh install and uninstall, a shared `tools` folder (install and
  uninstall both refuse, decoy kept), a manifest install with a user file (kept through upgrade and
  uninstall), a manifest-less 0.8.0 layout (upgrades), a clash (refused), and `-DryRun` (creates nothing).
  The real Settings > Apps entry was exported first and restored after.
- **Frames.** `Editor.Present` wraps each frame in DECSET 2026 with the cursor hidden, and shows it only when
  `EditorView.CursorVisible`, which is false while a wheel scroll has the caret out of the window. Four tests.
  Not yet checked on hardware.
- `--help` mouse line corrected; four mangled em dashes fixed; `scripts/old/` removed.
- Test packages pinned exactly (`17.14.2`, `2.9.3`, `3.1.5`). CI (`.github/workflows/ci.yml`) runs the suite
  on `windows-latest`. 413 tests.
- **No lock files, on purpose.** `PublishSingleFile` makes the SDK add an implicit
  `Microsoft.NET.ILLink.Tasks` reference whose version is the SDK's own runtime patch (10.0.8 here, 10.0.15
  on the runner), so a committed `packages.lock.json` fails `--locked-mode` on any machine with a different
  SDK patch and gets rewritten on every SDK update. With every explicit version pinned, NuGet's
  lowest-applicable resolution already gives the same graph on every clone; the lock files added nothing
  but that churn.

### 2026-09-19 (phase 6d: mouse)

- Click places the caret, drag selects, Shift+click extends, double-click selects a whitespace-delimited
  word, wheel scrolls the view only (caret stays; next key snaps back), right-click pastes at the caret.
  `mouse` defaults to true again; `--no-mouse` / `mouse = false` hands quick-edit back.
- `InputEvent.Buttons` rides on every mouse event — Windows reports a drag as `MOUSE_MOVED` with the
  button bit set, and the old decode threw it away. `DecodeMouse` is `internal` and tested.
- `Ui/MouseHandler` is the `Keymap` of the mouse; every caret move goes through `EditorCommands.Move`
  with the Shift+arrow `extend` flag, so mouse selection matches keyboard selection by construction.
- `Editor._followCaret` lets a wheel part the view from the caret; one `CancelDrag()` after any
  `EditorAction` covers all modals. Help screen has its mouse line. 409 tests.
- Hardware pass (Windows Terminal): all gestures work. One defect: the selection flickers briefly on
  double-click and at the end of a drag. Not a model bug — the diff emits nothing for an unchanged
  selection — the frame is painted with the cursor visible and without DECSET 2026 bracketing.
- Next: hide the cursor per frame and wrap frames in synchronized output; if the flicker survives that,
  teach `--probe` to log button-carrying moves and capture the real event sequence.

### 2026-09-13 (save through a symlink)

- `nib ~\.claude\CLAUDE.md` loaded but would not save: Win32 1464 from `ReplaceFile`, which refuses a
  reparse point. `FileIo.Save` now resolves the link (`ResolveLinkTarget`, final target) and does the
  temp-and-replace in the *target's* directory; the link stands and `buffer.Path` stays as typed.
- The symlink unit test soft-skips without link privilege; verified instead by a no-edit round trip
  through the real link (bytes identical, link intact, no temp left). 373 tests.

### 2026-09-12 (Save As fix, auto_indent, tabs_to_spaces)

- **`^O` overwrote instead of prompting.** `Keymap` mapped `^S` and `^O` to the same `EditorAction.Save`,
  and `DoSave` only prompts on a pathless buffer. New `EditorAction.SaveAs` → `DoSaveAs()`: always prompts,
  pre-filled with the current path, asks before writing over a *different* existing file, then goes through
  the shared `WriteTo()`. `FileIo.Save` already rebinds `buffer.Path`, so the title and the next `^S` follow.
- `auto_indent` (config key, default false, nano's default): Enter carries the leading whitespace left of the
  caret in the same `ApplyReplace` as the line break — one undo step. `EditorCommands.IndentToCarry`.
- `tabs_to_spaces` (config key, default false): `EditorCommands.Tab()` inserts spaces to the next stop,
  measured from the selection start when there is one, using the new `Cursor.TabWidth`. `Keymap`'s Tab
  case routes through it. Existing tabs in the file are untouched.
- Neither new key has a CLI flag; config-only. 371 tests.

### 2026-08-23 (review pass — gutter, mouse default, Ui rename)

- Senior review over 0.6.2, written to `.review/2026-08-23/`. No criticals; three high, seven medium,
  four low. The layering rule and the incremental tokenizer came out well; ship-readiness did not (no CI,
  no lockfile, no tags).
- **H-1**, the one worth the pass: `EditorView.DrawLine` wrote a tab's expanded cells to `sx` while every
  other glyph goes to `gutter + sx`. With `-l` on, a tab painted over its own line number and carried the
  selection background two columns left. Invisible in the text — the glyphs after a tab land correctly
  either way — and every case in `LineNumberGutterTests` used tab-free strings. Two tests added, both
  confirmed failing before the fix.
- **H-2**: `Config.Mouse` defaulted true while the loop discards every mouse event, so the default cost
  the terminal its quick-edit for nothing. Also meant a pointer crossing the window cleared the message
  row, since `ENABLE_MOUSE_INPUT` emits a record per move and `Run` read any non-empty batch as a
  keystroke. Default off, and the clear now guarded on the batch holding a key so `mouse = true` does not
  inherit the symptom.
- Four `ConfigTests` fixtures flipped to `mouse = true`: with the default now false, `mouse = false` as a
  test *input* asserts nothing, and one of those tests states in its own comment that every unnamed key is
  set to a non-default.
- `src/Nib/UI` → `src/Nib/Ui` (case-only, via a temp name). 371 tests green, build still 0 warnings.
- Next: unchanged — mouse. The remaining findings are in Open Todos above; M-2 and M-3 are the cheap ones
  and neither touches editor code.

### 2026-08-23 (^W counts)

- `^W` reports lines, words and characters — the selection's when there is one, the file's when there
  is not. Cleared the last actionable item in `docs/private/JPC-TODO.md`.
- The todo offered two designs ("top right corner, or Ctrl+W"). Took `^W`. A persistent corner count is
  O(buffer) against a title row redrawn every frame, so it would want a cache invalidated off
  `LinesChanged` to earn its place, plus `DrawTitle` reworked to right-align — it left-aligns and clips
  the right edge today, which is exactly where the counts would have gone. The banner answers the same
  question for none of that.
- `Model/TextStats.cs`, console-free like the rest of `Model/`: `Of(TextBuffer)` and `Of(string)`, the
  second for a span as `GetRange` hands it over.
- **A word is a run of non-whitespace** — `wc -w`'s rule, nano's, and the one `Cursor.WordLeft`/
  `WordRight` already use for `^arrow` movement. It deliberately disagrees with the whole-word *search*
  boundary added an hour earlier, which counts letters, digits and underscore: `foo,bar` is one word to
  move through and two to match. Both are right for what they do, and the divergence is commented at
  both ends so neither reads as the other one's bug.
- **Chars counts terminators**, so a CRLF line costs two. They are characters the file holds, and not
  counting them under-reports every config file on this machine. It is a character count and not a byte
  count; the two part company the moment a file is UTF-16.
- `TextStats.LineCount` is now the single definition of the nano-style "trailing empty unterminated line
  doesn't count" rule, and `Editor.LinesWritten` delegates to it. `^W` reporting 1,284 lines a keystroke
  after `^S` said it wrote 1,283 is the sort of small disagreement that costs you trust in both numbers.
- `^W` went on the help *screen* rather than the rows — the rows are at 75 and 69 columns against 80 and
  have no room. It shares the Display line as a third column, so the page stayed at 22 lines against the
  22 a 24-row window has.
- Tests: 327 green (was 305). New `TextStatsTests` (the trailing-line rule in both directions including
  the one-empty-line buffer it must not zero, CRLF as one line and two chars, a theory over the word
  rule) plus selection-count cases in `EditorCommandsTests` — including the stale-anchor one, since the
  count goes through the same clamping `SelectionRange` as everything else — and `^W` in `KeymapTests`
  and `HelpScreenTests`.
- Not verified here: the banner on a real console.

### 2026-08-23 (phase 6c — search, replace, help screen)

- `^F` find, `^R` replace confirming each hit, `F3`/`Shift+F3` to repeat forward and backward, `Alt+C`
  and `Alt+W` toggling case and whole word from inside the prompt. `Model/TextSearch.cs` +
  `Model/SearchState.cs` are console-free like the rest of `Model/`, so all of the scanning and all of
  the wrap arithmetic is testable with nothing but the BCL.
- **Direction is keys, not a mode.** Jeremy asked for backward and forward search without a toggle, and
  that is the better design anyway: a direction toggle is a mode you can be on the wrong side of without
  knowing, and `F3`/`Shift+F3` is CUA muscle memory that costs no Ctrl chord. It also costs no keymap
  work — `InputReader` casts `wVirtualKeyCode` straight to `ConsoleKey`, so VK_F3 already arrived as
  `ConsoleKey.F3` carrying a zero `UnicodeChar` and was falling harmlessly through to the printable-text
  fallback. `KeymapTests` pins that it now dispatches and still types nothing.
- **Replace-all is one undo step and needed no new undo machinery.** `Edit` is already "at Start, Removed
  became Inserted", so the entire run is expressible as a *single* Edit spanning the first hit to the
  last, with the replacements baked into the inserted text — one `ApplyReplace`, one `LinesChanged`, one
  `^Z`. The span is stitched together out of `GetRange` calls over the gaps between matches, which is
  what keeps mixed line endings intact through a multi-line replacement. The cost is that the undo entry
  holds the span twice over; at this editor's few-MB target that is cheaper than a second kind of undo
  record, and undo is not where this project wants more moving parts. Confirm-each stays one step *per*
  hit, deliberately: it is a per-hit gesture and per-hit undo is what matches it.
- **The rule that stops `a` → `aa` looping forever**: always resume scanning from the end of the
  *inserted* text, never from the match start. It applies to `ReplaceMatch`'s caret placement and to
  `FindAll`'s advance, and it is the kind of thing that works fine on every test term that isn't a
  substring of its own replacement.
- Backwards search needed the one piece of special handling. After a hit the caret sits on the far end of
  it, so a naive backwards search finds the same match again and `Shift+F3` never moves. `Seek` starts
  from the near end of the selection when going backwards.
- Nothing found leaves the caret exactly where it was, and `wrapped` is false on a miss so "not found"
  can never also claim to have wrapped. Both are ROADMAP acceptance criteria and both are pinned.
- Whole-word is letters, digits and underscore — deliberately **not** the whitespace-delimited definition
  `Cursor.WordLeft`/`WordRight` use for `^arrow` movement. Under that rule `foo,` is one word, so a
  whole-word search for `foo` would refuse to match it. Commented at the predicate, because the
  divergence reads as an oversight.
- `LastIndexIn` walks forward keeping the best rather than calling `string.LastIndexOf`: that overload's
  `startIndex`/`count` semantics run the opposite way from `IndexOf`'s. Lines are short and the scan is
  cheap; being obviously right was worth more.
- **The full `^H` help screen landed here rather than after mouse**, which is ahead of the ROADMAP's
  ordering and was a deliberate call. Search is the point where the one-line hint provably stopped
  fitting: `Row1` was 72 columns, `Row2` 74, `Hint` 77 against a budget of 80, and `^F` plus `^R` fit on
  none of the three. The alternative was a hint that silently dropped `Alt+T`/`Alt+N` — the exact failure
  the hint entry exists to record. `HelpBar.Hint` is gone, the rows carry the hourly keys plus `^F`/`^R`,
  and `^A`/`^U` moved onto the screen. It wants one more pass once mouse keys exist.
- `RunPrompt` grew an optional `onChord` first-refusal hook. It swallowed *every* Ctrl/Alt combination
  before, which is right for Save-as and go-to-line and wrong for search, where `Alt+C`/`Alt+W` have to
  toggle mid-term. `Prompt.Label` became settable for the same reason: the `[Aa]`/`[W]` badges in the
  label are the only place that state is visible while you are typing.
- Replace walks from the top of the file rather than from the caret. nano replaces from the cursor, but
  "Replaced 3" on a file with 11 hits — because the other 8 were above where you happened to be sitting —
  is a bug report waiting to happen, and starting at the top gives the walk a natural end (it stops on
  the first `FoundWrapped`).
- Tests: 305 green (was 249). New `TextSearchTests` (wrap in both directions, the rejected-boundary hit
  that must not hide a real one behind it, overlapping terms, a clamped out-of-range caret) and
  `HelpScreenTests` (every line against 80 columns, the whole page against a 24-row window, and a theory
  asserting every bound chord is documented somewhere on it). Plus search/replace cases in
  `EditorCommandsTests`, four in `KeymapTests`, and `HelpBarTests` rewritten for the rows' new job.
- Not verified here: anything needing a live console — the two prompt loops, the confirm-each loop and
  the help screen are all modal and all console-bound. See the phase-6c hardware pass in Open Todos.
- Next: mouse.

### 2026-08-23 (config.toml)

- `%APPDATA%\nib\config.toml`, four keys under `[editor]`: `theme`, `tab_width`, `mouse`, `line_numbers`.
  ROADMAP listed the first three; the fourth was promised by the gutter entry below. Nib reads this file
  and never writes it — no `--write-config`, no directory creation. A missing file is the normal case.
- `Model/Config.cs`, not `Ui/` or `Terminal/`: console-free, which is what makes the parser and all its
  failure cases testable. It is also why `Load` takes the valid theme ids as an argument instead of asking
  `GrammarManifest` for them — `Model/` does not reach upward, and `Program` is already holding both.
- Hand-rolled parser, ~90 lines, no TOML package. The grammar is one table header, four keys, integers,
  lowercase booleans and quoted strings; a real TOML library would be a dependency and 99% dead code.
- **Nullable `ParsedArgs` is what makes precedence work.** The arg loop came out of `Main` into
  `Program.Parse`, and its four settings fields are `string?`/`int?`/`bool?` rather than defaulted. With
  plain values there is no way to tell "`--no-mouse` was not passed" from "mouse is false", so a config
  key could never win over a flag nobody typed. `--tab-width`, `--mouse`/`--no-mouse`,
  `--no-line-numbers` and `--no-config` came along with it so every key has an override.
- **`mouse = false` had to earn its keep.** The obvious implementation is to thread the bool into the
  `ConsoleHost.Acquire(enableMouse:)` parameter that has sat unused since phase 1 — and it would have
  done nothing observable, because mouse events are still discarded in the loop until phase 6's mouse
  work. So the `ENABLE_QUICK_EDIT_MODE` clear is now conditional on it: with the mouse off, quick-edit is
  left exactly as found and the user keeps Windows Terminal's own drag-select-and-copy. That is the whole
  point of the key today. `ENABLE_EXTENDED_FLAGS` still goes in either way — it is what makes the
  preserved quick-edit bit mean anything. Written up in CLAUDE.md's Win32 landmines.
- The flag arithmetic came out of `Acquire` into `ConsoleHost.InputMode(origIn, enableMouse)` so it could
  be pinned without a console, the same trick `ConsoleCtrlHandlerTests` plays on the control handler.
- A bad line is never fatal: it is ignored, its key keeps the default, and the message row reports it in
  the error style. `tab_width = 0` is a problem rather than a silent clamp — it is a typo, and honouring
  it divides by zero in `TabStops.NextTabStop`. An unknown theme resolves to null here rather than being
  passed down, because one layer further on it becomes "no match" with nobody left to report it.
- Found while writing the tests: `StripComment` cut at `#` only for unquoted values, so
  `theme = "monokai"  # the pink one` failed as "must be a quoted string". The scan is quote-aware now.
  Cutting at neither or both is exactly how this goes wrong.
- Tests: 249 green (was 212). New `ConfigTests` (the theory that matters brackets each bad line with
  every *other* key set to a non-default, so a parser that stops at the first problem fails rather than
  quietly dropping the rest of the file), `StartupArgsTests` — the arg loop had never been tested at all —
  and `ConsoleInputModeTests`.
- Not verified here: anything needing a live console. See the phase-6b hardware pass in Open Todos.
- Next: search and replace.

### 2026-08-23 (message row styling)
- The message row painted in `Color.Default` on `Color.Default` - identical to body text, which is why "Save modified buffer?" never caught the eye. It now has three tiers: info (pale on slate), error (pale on dark red), prompt (dark on amber, inverted against the other two on purpose - a row waiting on a keystroke should not look like a row reporting one).
- The background hugs the text with one space either side rather than filling the row. A full-width band sits directly above the two teal help bars and reads as a third bar; hugging keeps it a notice. Nothing is painted at all when there is no message, so the colour appearing is itself the signal.
- `Message` stays a plain string setter and resets the kind to Info on assignment. That is the interesting bit: the loop clears the row every batch, and without the reset a failure's red would outlive its text and paint the next success. `SetMessage(text, kind)` is the deliberate path.
- The prompt caret has to clear the same pad, or it lands one cell left of its character. `MessagePad` is used by both `DrawMessage` and `PlaceCursor` so they cannot drift.
- Found while doing it: the `^H` hint had grown to **137 characters** and was clipped at 80, so its second half - including the Alt+T and Alt+N it had just been given - was never visible. It restated the two help bars anyway. Rewritten as `HelpBar.Hint` to carry only what the rows have no room for (Shift+arrows, Ctrl+arrows, Esc, Alt+T, Alt+N), at 77 characters.
- Tests: 212 green (was 201). New `MessageRowTests` (padding, three distinguishable styles, the Info reset, a prompt overriding the kind, caret offset, clipping) and `HelpBarTests`, which pins all three strings to 80 columns so the next key added fails a test instead of silently vanishing off the right edge.

### 2026-08-23 (line-number gutter)
- `Alt+N` toggles a line-number gutter; `-l` / `--line-numbers` turns it on at startup. Default off, as nano's is. Alt rather than Ctrl for the same reason Alt+T is: every Ctrl chord is spoken for. Alt+N rather than nano's M-# because a mnemonic beats a symbol you have to reach for.
- `EditorView` owns it: `GutterWidth` (digits in `LineCount`, plus a one-space separator) and `TextColumns` (`Width - GutterWidth`). Recomputed per frame rather than cached - a buffer crossing 999 to 1000 lines needs a wider gutter on the very next frame, and a stale width would paint digits over the first column of text.
- The part that would have shipped as a bug: `Editor.Draw` passed `_screen.Width` to `Viewport.EnsureVisible`. With a gutter that leaves the horizontal scroll calibrated to a window wider than the one being drawn, so on a long line the caret slides under the gutter and the rightmost columns cannot be reached - and it reads as a scrolling bug, not a gutter one. It now passes `_view.TextColumns`. Written up in CLAUDE.md's rendering section.
- Under 20 columns of text the gutter is dropped rather than drawn, so a narrow terminal loses the index instead of the content.
- Gutter colour is a fixed dim grey, deliberately theme-independent: it is chrome, and has to stay quieter than the least important token on screen. A theme hook (`editorLineNumber.foreground`) can come later.
- Tests: 201 green (was 188). New `LineNumberGutterTests` - width against 9/10/99/100/1000 lines, right-alignment and the blank separator, the narrow-terminal fallback, caret offset, blank gutter past EOF, and the one that matters most: horizontally scrolled text still starting after the gutter. `Screen.CellAt` added as an internal test affordance, alongside `TerminalWriter.DebugSnapshot`. Plus an Alt-chord case in `KeymapTests` covering both toggles and an unbound Alt chord not typing its letter.
- The persistent setting is deliberately not here: it is one key in `config.toml`, which is the next item.

### 2026-08-23 (phase 6a — keymap, new-file, TypeScript)
- Cleared the six todos in `docs/private/JPC-TODO.md`, all of them things daily use surfaced and none of them visible from reading the code.
- **`nib <new-name>`** now opens an empty buffer already bound to that path — nano's behaviour — so Ctrl+S writes it with no Save-as prompt. `FileIo.Save` already had the `File.Move` branch for a destination that does not exist, so this is a `TextBuffer.Empty(path)` and a "New File" message, not new I/O. The directory is still checked: a typo'd *directory* is an error on the ordinary shell as before, because a buffer that can never be saved is worse than an error, and the user would only find out after typing into it.
- **Ctrl+Q exits.** Ctrl+X keeps its context-dependent meaning (cut a selection, quit without one) so nano and CUA habits both work. Ctrl+C needed no change — it has been copy-only since phase 4; the todo was really asking for a dedicated exit key, and the phrasing suggests ^X-as-exit had been read as ^C-as-exit.
- **Ctrl+G is go to line, Ctrl+H is help.** Ctrl+H does *not* collide with Backspace: `InputReader` keys off `wVirtualKeyCode`, so Ctrl+H is `ConsoleKey.H` (0x48) and Backspace is `ConsoleKey.Backspace` (0x08), and the 0x08 that Ctrl+H also puts in `UnicodeChar` is blanked there. Commented at the binding, because it reads like a bug and is not one. `KeymapTests` pins it.
- Go-to-line reuses the Save-as modal (`RunPrompt`) rather than growing a second line editor; the clamp lives in `EditorCommands.TryGoToLine`, which is console-free and therefore testable. Out of range reports and does not move; Esc cancels silently.
- **`+LINE file` now exists.** ROADMAP said it was done and it was not — `+123` does not start with `-`, so it was being taken for the filename. Past the end of the file it clamps to the last line rather than refusing: a command line is not a conversation.
- **Copy collapses the selection**, matching Cut. Diverges from Notepad/VS Code deliberately — a highlight left standing after a copy reads as still-armed. Esc now clears a selection too: until now only an unshifted move did, so the very key the todo said shouldn't be *needed* didn't actually *work*.
- **TypeScript and TSX.** Two grammars, not one: VS Code generates JavaScript's grammar *from* TypeScript's, and ships `source.ts`/`source.tsx` as separate files, so `.tsx` gets nothing from `source.ts`. 231 KB + 228 KB raw → 19.1 KB + 19.6 KB gzipped; embedded payload 95 KB → 134 KB, published exe 1.31 MB against a 10 MB budget. Both loaded and tokenized clean on the first try, which is not this set's usual behaviour — no `RawGrammarFixup` work needed.
- Tests: 188 green (was 167 after the count assertion, 158 at phase 5). New `KeymapTests` — the chord table had only ever been tested through its effects, which is fine for the verbs and useless for "which key exits" and "is Ctrl+H Backspace". Plus copy-collapses-selection and go-to-line cases in `EditorCommandsTests`, `.ts`/`.tsx`/`.js` in `LanguageDetectorTests`, and `sample.ts`/`sample.tsx` fixtures. Clean build, warnings-as-errors.
- Not verified here: anything needing a live console. See the phase-6a hardware pass in Open Todos.
- Next: `%APPDATA%\nib\config.toml` (theme, tab width, mouse on/off — three keys, a missing-file default, no schema), then search and replace.

### 2026-07-27 (stale selection anchor — crash fix)
- Jeremy hit the editor exiting once while selecting and pressing ^C, and could not repeat it. Reproduced and fixed; it is a phase-4 bug, not a phase-5 one.
- `Selection` stores a raw anchor position and nothing invalidated it when the buffer shrank. `IsActive` is false when the anchor equals the cursor, so a Shift+Right/Shift+Left gesture the user backed out of left an anchor behind that `Backspace`/`Delete` did not clear — they saw "no selection" and took the plain path. Backspacing at column 0 then joined two lines, dropping `LineCount` while the anchor stayed put; a later Shift+move re-extended from it and `Copy` called `GetRange` with a row the buffer no longer had. `ArgumentOutOfRangeException`, unhandled, straight out of the input loop — `ConsoleHost` restores the terminal on the way down, so it reads as the editor quietly vanishing with the unsaved buffer.
- Fix at the choke point: `ApplyReplace` now clears the anchor, since no selection should survive an edit. Second line of defence: every use of the selection as buffer coordinates goes through a clamping `SelectionRange()` rather than `Selection.Range` directly, so a stale anchor that ever gets through again is a wrong highlight and not a crash.
- Tests: 161 green (was 158). Three regressions in `EditorCommandsTests` covering the collapsed anchor, the exact join-then-copy sequence, and an anchor forced past the end of the buffer.
- Two hardening fixes on the back of it, both aimed at the same thing — a bug should never cost the user their buffer:
  1. `ConsoleHost.OnConsoleCtrl` now returns true for `CTRL_C_EVENT`. Dead code in normal operation, since clearing `ENABLE_PROCESSED_INPUT` means the event is never generated; the point is that the input mode was the only thing preventing a stray Ctrl+C from killing the editor, and a single point of failure with no backstop is not a plan. Ctrl+Break stays fatal so there is always a way out. `ConsoleCtrlHandlerTests` pins the dispatch table.
  2. The input loop catches per keystroke, clamps the cursor (an out-of-range cursor would throw again on the next frame and turn one bad keystroke into an unusable editor) and reports on the message row instead of unwinding. Deliberately not wrapped around `Draw()`: if painting is what is broken there is nowhere to report it and looping would hang.
- Not covered by tests: the recovery path itself, which needs a live `ConsoleHost` and so falls on the wrong side of the console/no-console line the architecture draws. Verified by construction and by the suite staying green, not by exercising it. Worth triggering by hand during the interactive acceptance run.

### 2026-07-27 (phase 5)
- Syntax highlighting landed. `Highlight/` (may reference `Terminal/`, never the reverse): `IHighlighter` + `StyledSpan` + `NullHighlighter`; `GrammarStore` (`IRegistryOptions` over gzipped embedded resources, lazy per scope, negative results cached); `GrammarManifest` (the vendoring manifest re-read at runtime as a 25th resource, so detection tables and vendored files can't drift); `ThemeMap` (wraps TextMateSharp's own `Theme.Match` rather than reimplementing selector specificity); `LanguageDetector`; `TextMateHighlighter`.
- Vendored 19 grammars + 5 themes, 777 KB raw → 107 KB gzipped. `grammers/` → `grammars/` and `Fetch-Grammers.ps1` → `fetch-grammars.ps1` (the script's own default `-ManifestPath` had always pointed at the correctly-spelled path, so it could never have run). Two fixes to the script: `Invoke-WebRequest -UseBasicParsing` returns `Content` as a string on PowerShell 5.1 and bytes on 7; and VS Code ships its themes as JSONC, which `ConvertFrom-Json` rejects — added a string-aware comment stripper.
- **Soak test first, per ROADMAP.** `nib --soak <dir> <passes>` against the *published* single-file build: 2,295,460 lines / 18,515,540 tokens over 20 passes, 40 separate process launches, 0 errors, flat 87 MB. The Onigwrap + `PublishSingleFile` heap report (dotnet/runtime#65443) does not reproduce. Kill criterion not triggered; the hand-rolled-tokenizer fallback stays unbuilt.
- Three TextMateSharp incompatibilities found, all of which fail silently or misleadingly (written up in CLAUDE.md):
  1. `GrammarReader` does not survive a non-seekable stream — a `StreamReader` over a live `GZipStream` loses characters on the larger grammars. Python and JavaScript came back null; XML and YAML failed much later as a cast error inside rule compilation. Fix: inflate to a `MemoryStream` first.
  2. Upstream grammars are malformed in ways VS Code tolerates: all three YAML variants put a `"comment"` string inside a `captures` map, and XML's JSP comment rule has `"end"`/`"name"` nested inside `captures` plus a sibling `begin` with no `end`. `RawGrammarFixup` lifts the misplaced keys out and rewrites an end-less `begin` to `match`. Markdown was collateral — compiling it resolves its fenced-code include of `text.xml`. Fixed at load time, so the vendored `.gz` stay byte-identical to upstream.
  3. `StateStack.Equals` is not structural. It hides because a line that leaves the state untouched gets the *same* object back, so reference equality carries JSON/INI/TOML/PowerShell/Python. YAML rebuilds its stack per line and so never converged: every keystroke re-tokenized the whole visible window. `StateEquivalence` compares the chain properly. YAML went from 37 lines per edit to 2.
- `Model/TextBuffer` gained `LinesChanged(row, removed, inserted)` — on the buffer, not the command layer, because undo/redo mutate it directly. The highlighter splices its `List<LineState>` to match rather than discarding it; keeping the rows below an edit is exactly what makes convergence detectable.
- Deviation from plan: **no worker thread.** Visible window is synchronous; the rest fills in on the loop thread under a 1.5 ms per-frame budget. A worker would read `TextBuffer` while the loop edits it — marshalling results back fixes the output side of that race, not the input side. `Pump()` kept as a no-op on the interface.
- `Ui/EditorView.DrawLine` walks spans alongside characters with one cursor (spans are ordered and non-overlapping), so tab expansion and horizontal scroll are untouched; selection background still wins over token colour, and the hardcoded selection blue now defers to the theme's `editor.selectionBackground` where one exists (Dark+ and Light+ declare none — VS Code supplies those from built-ins we don't vendor).
- `--theme <id>` at startup, Alt+T to cycle. Alt rather than Ctrl: every Ctrl chord is spoken for by the nano/CUA bindings.
- Measurements: edit on a 20k-line YAML = 1.7 ms (repair itself is 2 lines); open + colour first screen of 20k lines = 23–44 ms; jump to EOF of an untokenized 20k-line file = 0.4–0.9 s once, then cached (the sequential walk is the tradeoff for not having provisional state); published exe 1.33 MB (was 324 KB), budget 10 MB.
- Startup is **135 ms**, against 138 ms for a pre-phase-5 build measured in a worktree on the same machine. The ROADMAP's sub-100 ms criterion is not met and never was — it is .NET runtime start, not highlighting. Sub-100 ms needs NativeAOT, which Onigwrap precludes.
- Tests: 158 green (was 88). New: `GrammarStoreTests` (every grammar loads *and tokenizes* — compilation is lazy, so loading proves nothing), `ThemeMapTests`, `LanguageDetectorTests`, `HighlightCacheTests` (convergence and cache alignment), `HighlightFixtureTests` (14 committed sample files under `tests/fixtures/highlight/`), `HighlightBudgetTests`. Clean build, warnings-as-errors.
- Next: interactive hardware acceptance for phases 3–5 (see Open Todos), then phase 6.

### 2026-07-27 (phase 4)
- Selection / clipboard / undo landed. `Model/` stays console-free: `TextPosition` (ordered row/col), `Selection` (anchor + live-cursor head, per-row spans for the view), `Model/Undo/Edit` + `Model/Undo/UndoStack`. `TextBuffer` gained the three ranged verbs everything reduces to — `GetRange` / `DeleteRange` / `InsertMultiline` — plus a static `Advance`. `InsertMultiline` preserves the endings embedded in its text (that is what makes undo byte-exact); paste stays consistent by normalizing the clipboard to the buffer's dominant ending first.
- Unified edit model: every mutation is "replace [start,end) with text", recorded as one `Edit`. `EditorCommands.ApplyReplace` is the single choke point; typing and delete runs coalesce (same line, contiguous, 300 ms, injected clock for deterministic tests). Paste/cut/Enter/select-delete force an undo boundary.
- `Commands/`: new `IClipboard` seam (`SystemClipboard` wraps `Terminal.Clipboard`; a fake drives the tests). `EditorCommands` reworked — selection-aware typing/backspace/delete, `Move(extend:)`, Copy/Cut/Paste, SelectAll, `^K`/`^U` line register, Undo/Redo. `Keymap` wires Shift+move, Ctrl+Shift+word, CUA `^C/^X/^V`, `^Z`/`^Y`, `^K`/`^U`, `^A`; `^X` cuts a selection else returns Quit.
- `Ui/`: `EditorView.DrawLine` paints the selection span (fixed blue bg until phase-5 themes; one trailing cell marks a selected line break). `HelpBar` refreshed; `Program` injects `SystemClipboard` and hands the selection to the view.
- Decisions (confirmed with Jeremy): redo = Ctrl+Y; clipboard normalizes CRLF out / dominant-ending in; coalesce both typing and delete runs. `^K` replaces the line register (no nano-style accumulation — not in acceptance).
- Tests: 88 green (was 59). New: `TextBufferRangeTests`, `UndoStackTests` (the undo/redo byte-exact round trip — the phase's most important test), `SelectionTests`, `EditorCommandsTests` (fake clipboard). Clean build, warnings-as-errors.
- Next: run the interactive phase-4 acceptance on hardware (see Open Todos), then phase 5.

### 2026-07-27 (phase 3)
- Editing core landed. `Model/` (console-free by rule): `TabStops` (tab math extracted from `Ui/Viewport`, which now delegates), `Line`/`LineEnding`/`DocumentEncoding`, `TextBuffer` (insert/split/join/delete, per-line ending preservation, dominant-ending choice for new breaks), `Cursor` (display-column desired-column memory), `FileIo` (BOM sniff UTF-8/16/32 → strict UTF-8 → `Encoding.Latin1` fallback; atomic temp-file-then-`File.Replace` save).
- `Ui/`: `EditorView` rebuilt to the nano layout (title row + text + message/prompt row + two help rows, `TextRows = Height-4`), hardware-cursor placement, `StatusBar`, `HelpBar`, `Prompt`. `Viewport.EnsureVisible` scroll-to-cursor. `FileDocument`/`IDocumentSource` retired.
- `Commands/`: `Keymap` + `EditorCommands` — typing, Enter/Backspace/Delete, arrows/Home/End/PgUp/PgDn, Ctrl+arrows by word, Ctrl+S/^O save, Ctrl+X quit-with-modified-prompt, Ctrl+G brief help. Selection/clipboard/undo deliberately deferred to phase 4 (Ctrl+X always quits for now).
- `Program.cs`: `Editor` class with the render/input loop, modal save-as prompt and quit-confirm.
- Encoding decision: Latin1 (not Windows-1252) as the no-BOM fallback — byte-lossless and dependency-free (1252 would need the CodePages package, against the no-deps rule). No effect on the acceptance encodings.
- Tests: 59 green (was 23). New: `FileIoRoundTripTests` (LF/CRLF/mixed/no-trailing/empty/UTF-8-BOM/UTF-16-LE+BE/Latin1 all byte-identical), `TextBufferTests`, `CursorTests`, `TabStopsTests`, `ViewportScrollTests`. Clean build (warnings-as-errors); Release single-file publish 285 KB.
- Next: run the interactive ROADMAP phase-3 acceptance on hardware, then phase 4.

### 2026-07-27
- Phase 2 renderer shipped: `Terminal/Screen` (front/back diff, cross-frame SGR persistence so idle frames emit nothing), `Ui/Viewport` (pure tab-stop + char↔display-column math), `Ui/EditorView`, throwaway `Ui/FileDocument`.
- Probe moved to `nib --probe`; `nib <file>` is the read-only viewer; `--debug`/`NIB_DEBUG` shows per-frame ms.
- Stood up `tests/Nib.Tests` (xUnit) — 23 tests green; build clean warnings-as-errors; Release single-file publish 250 KB.
- All 5 ROADMAP phase-2 acceptance checks pass on hardware; committed `tests/fixtures/sample-10k.txt`.
- Deliberate: non-tab control chars render as single `?` (keeps tab-only column math exact; caret notation deferred).
- Next: phase 3 editing core — write the byte-for-byte round-trip test before any edit op exists.
