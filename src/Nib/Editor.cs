using Nib.Commands;
using Nib.Highlight;
using Nib.Model;
using Nib.Terminal;
using Nib.Ui;

namespace Nib;

/// <summary>
/// Owns the interactive editing session: the render/input loop, the modal prompt
/// and confirm lines, and save/quit. Everything editing-related lives in
/// <see cref="TextBuffer"/>/<see cref="Cursor"/>; this class only wires them to the
/// console.
/// </summary>
internal sealed partial class Editor
{
    private readonly ConsoleHost _host;
    private readonly TextBuffer _buffer;
    private readonly Screen _screen;
    private readonly Viewport _viewport;
    private readonly Cursor _cursor;
    private readonly EditorView _view;
    private readonly EditorCommands _commands;
    private readonly InputReader _reader;
    private readonly IHighlighter _highlighter;
    private readonly MouseHandler _mouse;
    // Whether Draw() scrolls the view to the caret. Normally yes, and every
    // keystroke or click sets it back; only a wheel scroll clears it, because that
    // is the one gesture that legitimately parts the view from the caret — the user
    // is looking, not moving.
    private bool _followCaret = true;

    private readonly List<InputEvent> _batch = new(256);
    // Modal prompts (Save-as, quit confirm) read input while the main loop is
    // still enumerating _batch. They must not touch it, or the outer foreach
    // throws "Collection was modified". Separate buffer, never nested modally.
    private readonly List<InputEvent> _modalBatch = new(64);

    public Editor(
        ConsoleHost host,
        TextBuffer buffer,
        string? themeId,
        string? openingMessage = null,
        int startLine = 0,
        bool lineNumbers = false,
        int tabWidth = TabStops.DefaultTabWidth,
        MessageKind openingKind = MessageKind.Info,
        bool autoIndent = false,
        bool tabsToSpaces = false)
    {
        _host = host;
        _buffer = buffer;
        (int w, int h) = host.GetWindowSize();
        _screen = new Screen(w, h);
        _viewport = new Viewport(tabWidth);
        _cursor = new Cursor(buffer, _viewport.TabWidth);
        _view = new EditorView(_screen, _viewport, buffer, _cursor);
        _commands = new EditorCommands(buffer, _cursor, new SystemClipboard())
        {
            AutoIndent = autoIndent,
            TabsToSpaces = tabsToSpaces,
        };
        _view.Selection = _commands.Selection; // the view paints the live selection
        _reader = new InputReader(host);
        _mouse = new MouseHandler(_view, _viewport, _commands);


        // Falls back to NullHighlighter for an unknown file type or a bad resource:
        // no colour, no error, no reason for the user to care.
        _highlighter = TextMateHighlighter.Create(buffer, themeId);
        _view.Highlighter = _highlighter;
        _view.ShowLineNumbers = lineNumbers;

        // `+LINE` past the end of the file lands on the last line rather than
        // refusing — the prompt reports out-of-range, but a command line is not a
        // conversation and silently doing the nearest sensible thing is nano's habit.
        if (startLine > 0) _commands.TryGoToLine(Math.Min(startLine, buffer.LineCount));

        // Cleared by the next keystroke, which is the right lifetime for "New File"
        // and for a config complaint the user will go and fix in another session.
        _view.SetMessage(openingMessage ?? "", openingKind);
    }

    public void Run()
    {
        Draw();

        while (true)
        {
            _batch.Clear();
            if (_reader.ReadBatch(_batch) == 0) continue;

            // Stale feedback clears on the next keystroke or click — not on any
            // batch. With the mouse captured the console emits a record for every
            // pointer *move*, so clearing on any non-empty batch meant dragging
            // across the window wiped "Wrote 42 lines" (or an error) for a gesture
            // that is not user intent. Scanned up front rather than tracked inside
            // the loop, because the clear has to land before the first command runs
            // or it eats that command's own message.
            if (ClearsMessage(_batch)) _view.Message = "";
            int pageRows = Math.Max(1, _view.TextRows - 1);

            foreach (InputEvent ev in _batch)
            {
                if (ev.Kind == InputEventKind.Resize) { _screen.Resize(ev.Width, ev.Height); continue; }

                // A bug in a command must not cost the user their buffer. Before
                // this, any exception escaping a keystroke unwound out of Main, and
                // because ConsoleHost restores the terminal on every exit path it
                // looked like a clean quit rather than a crash — the editor simply
                // vanished with everything unsaved. Report it on the message row and
                // keep going: whatever is broken, the buffer is still in memory and
                // the user can still save it.
                try
                {
                    if (ev.Kind == InputEventKind.Mouse)
                    {
                        if (_mouse.Handle(ev, _buffer.LineCount)) _followCaret = true;
                        else if (ev.MouseAction == MouseAction.Wheel) _followCaret = false;
                        continue;
                    }

                    _followCaret = true;
                    EditorAction action = Keymap.Handle(ev, _commands, pageRows);
                    // Every modal (prompt, confirm, help, stats) is reached through
                    // this switch and reads its own input, so a button-up released
                    // inside one never reaches the handler. Forget the drag rather
                    // than let the next hover select.
                    if (action != EditorAction.None) _mouse.CancelDrag();
                    switch (action)
                    {

                        case EditorAction.Save: DoSave(); break;
                        case EditorAction.SaveAs: DoSaveAs(); break;
                        case EditorAction.Quit: if (TryQuit()) return; break;
                        // A full screen rather than a one-line hint. The hint could
                        // not hold the keymap once search arrived, and the last time
                        // it was asked to, half of it was clipped off the right edge.
                        case EditorAction.Help: ShowHelp(); break;
                        case EditorAction.GoToLine: DoGoToLine(); break;
                        case EditorAction.CycleTheme: CycleTheme(); break;
                        case EditorAction.ToggleLineNumbers: ToggleLineNumbers(); break;
                        case EditorAction.Find: DoFind(); break;
                        case EditorAction.Replace: DoReplace(); break;
                        case EditorAction.FindNext: DoFindAgain(backwards: false); break;
                        case EditorAction.FindPrevious: DoFindAgain(backwards: true); break;
                        case EditorAction.Stats: ShowStats(); break;
                    }
                }
                // Not ConsoleLostException: a modal's read failing lands here, and
                // recovering would loop straight back into the dead handle.
                catch (Exception ex) when (ex is not OutOfMemoryException and not ConsoleLostException)
                {
                    Recover(ex);
                }
            }

            Draw();
        }
    }

    // A keystroke or a press is intent; a pointer move, a release or a wheel
    // detent is not, and must leave the message alone.
    private static bool ClearsMessage(List<InputEvent> batch)
    {
        foreach (InputEvent ev in batch)
        {
            if (ev.Kind == InputEventKind.Key) return true;
            if (ev.Kind == InputEventKind.Mouse &&
                ev.MouseAction is MouseAction.ButtonDown or MouseAction.DoubleClick)
                return true;
        }
        return false;
    }


    // A command threw. Put the cursor somewhere legal — MoveTo clamps, and a cursor
    // left pointing outside the buffer would throw again on the very next frame and
    // turn one bad keystroke into an unusable editor — then say what happened.
    // Deliberately not caught around Draw(): if painting is what is broken, there is
    // nowhere left to report it and looping on it would only hang.
    private void Recover(Exception ex)
    {
        _cursor.MoveTo(_cursor.Row, _cursor.Col);
        _view.SetMessage(
            $"Internal error ({ex.GetType().Name}: {ex.Message}) — your text is intact, ^S to save",
            MessageKind.Error);
    }

    // Alt+N. Says which way it went, because on a short file the gutter is narrow
    // enough that the change is easy to miss.
    private void ToggleLineNumbers()
    {
        _view.ShowLineNumbers = !_view.ShowLineNumbers;
        _view.Message = _view.ShowLineNumbers ? "Line numbers on" : "Line numbers off";
    }

    // Alt+T. A theme the grammar-less path can't honour just says so rather than
    // silently doing nothing.
    private void CycleTheme()
    {
        _view.Message = _highlighter is TextMateHighlighter tm
            ? $"Theme: {tm.CycleTheme()}"
            : "No highlighting for this file type";
    }

    // One frame: clamp/scroll to the caret, bring the visible rows' tokens up to
    // date, paint, then place the hardware cursor where the view computed it, and
    // flush once. Tokenizing here rather than inside the painter is deliberate —
    // the render path itself never runs a regex.
    private void Draw()
    {
        _viewport.ClampVertical(_buffer.LineCount);
        // TextColumns, not the screen width: the line-number gutter takes columns off
        // the left, and scrolling calibrated to the full width slides the caret under
        // it on a long line and strands the rightmost columns.
        if (_followCaret)
            _viewport.EnsureVisible(_cursor.Row, _cursor.DisplayColumn, _view.TextRows, _view.TextColumns);

        _highlighter.Pump();
        _highlighter.TokenizeWindow(_viewport.FirstLine, _view.TextRows);
        _view.Render();
        Present();
    }

    // Write the frame the view just built: the Screen diff, then the cursor, inside
    // one synchronized-output bracket and one flush.
    private void Present()
    {
        _host.BeginFrame();
        _screen.Render(_host.Out);
        _host.Out.MoveTo(_view.CursorY + 1, _view.CursorX + 1);
        _host.EndFrame(_view.CursorVisible);
        _host.Out.Flush();
    }
}
