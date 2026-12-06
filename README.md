# nib

A nano-style console text editor for Windows. Single binary, TextMate syntax
highlighting, CUA clipboard bindings over nano muscle memory.

Notepad is worse than nothing, and `notepad.exe` breaks flow by leaving the
terminal. nano over WSL doesn't see Windows paths cleanly. nib is a fast, colored,
console-native editor for config files that opens immediately and closes without
ceremony.

It is deliberately not an IDE: no LSP, no completion, no project tree, no plugins,
no multiple buffers.

![nib editing a docker-compose YAML file with the dark-plus theme and line numbers on](docs/images/nib-yaml.png)

*`nib -l demo/demo.yaml`: title row, line-number gutter, VS Code Dark+ colours, and
the two-row key bar. More sample files are in [`demo/`](demo/).*

## Install

Download `nib-<version>.zip` from the
[latest release](https://github.com/jchimp/nib/releases/latest), extract it, and run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

That copies nib to `%LOCALAPPDATA%\Programs\nib`, adds it to your user PATH, and
lists it in Settings > Apps. No admin rights. Open a new terminal, then:

```powershell
nib --version
nib config.toml
```

To see what it will do first, add `-DryRun`. To remove it, use Settings > Apps >
nib, or run `uninstall.ps1` in the install folder. Your
`%APPDATA%\nib\config.toml` is kept.

If you'd rather skip the script, `nib.exe` is self-contained — drop it anywhere on
your PATH and it works. There are no prerequisites; the .NET runtime is inside the
exe.

## Usage

```
usage: nib [options] [+LINE] [file]

  --theme <id>   dark-plus | light-plus | monokai | solarized-dark | high-contrast
  -l, --line-numbers, --no-line-numbers
  --tab-width <n>          1-16, default 8
  --mouse, --no-mouse
  --no-config              ignore config.toml
  --                       end of options, for a file name that starts with -
  -h, --help
  -v, --version
```

A file that does not exist opens as a new, empty buffer already named for it, so
`nib newthing.conf` then Ctrl+S writes the file. `+LINE` opens at a line:
`nib +200 app.log`.

## Settings

Optional, at `%APPDATA%\nib\config.toml`. Nib reads this file and never writes it;
if it isn't there you get the defaults shown.

```toml
[editor]
theme = "dark-plus"
tab_width = 8
mouse = true
line_numbers = false

auto_indent = false
tabs_to_spaces = false
```

A command-line flag beats the file. A line nib can't read is reported on the
message row and skipped — the rest of the file still applies, and a bad setting
can never stop the editor opening.

`auto_indent` makes Enter carry the current line's leading whitespace onto the new
line, as nano's `set autoindent` does. `tabs_to_spaces` makes the Tab key insert
spaces up to the next `tab_width` stop instead of a tab character. Both are off by
default: a Makefile or `.gitconfig` wants a real tab, and nib never rewrites the
tabs a file already has either way.

`mouse` is on by default: click places the caret, drag selects, Shift+click extends,
double-click selects a word, the wheel scrolls without moving the caret, and
right-click pastes. `mouse = false` (or `--no-mouse`) hands the terminal back its own
drag-select-and-copy instead.


| Keys | |
|---|---|
| Arrows / Home / End / PgUp / PgDn | Move |
| Ctrl+arrows | Move by word |
| Shift+move | Select |
| Esc | Clear the selection |
| Ctrl+A | Select all |
| Ctrl+C / Ctrl+X / Ctrl+V | Copy / cut / paste |
| Ctrl+K / Ctrl+U | Cut line / paste line |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Ctrl+S | Save (asks first if the file changed on disk since nib read it) |
| Ctrl+O | Save as (prompts for the name, pre-filled with the current one) |
| Ctrl+Q | Quit |
| Ctrl+X | Cut, or quit with no selection |
| Ctrl+G | Go to line |
| Ctrl+H | Help |
| Alt+T | Cycle theme |
| Alt+N | Toggle line numbers |
| Click / drag / double-click | Place the caret / select / select a word |
| Wheel | Scroll (the caret stays put; the next key brings the view back) |
| Right-click | Paste |


Ctrl+Q is the exit key; Ctrl+X keeps nano's context-dependent meaning so both
habits work. Copying collapses the selection rather than leaving it painted.

Highlighting covers 16 languages using real VS Code grammars — JSON, YAML, TOML,
INI, XML, Markdown, SQL, Python, JavaScript, TypeScript, TSX, Rust, Go, Bash,
PowerShell and Batch. Language is detected from the extension, the filename, or a
shebang.

## Building from source

See [docs/BUILD.md](docs/BUILD.md). Requires the .NET 10 SDK and Windows.

## Docs

- [BUILD.md](docs/BUILD.md) — building, testing, releasing
- [ARCHITECTURE.md](docs/ARCHITECTURE.md) — how it's put together
- [ROADMAP.md](docs/ROADMAP.md) — phases and what's left
- [CLAUDE.md](CLAUDE.md) — design decisions and the Win32 landmines behind them

## License

MIT. See [LICENSE](LICENSE).
