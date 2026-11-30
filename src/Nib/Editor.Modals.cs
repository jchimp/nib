using Nib.Commands;
using Nib.Highlight;
using Nib.Model;
using Nib.Terminal;
using Nib.Ui;

namespace Nib;

/// <summary>
/// The loops that read their own input: the message-row prompt, the yes/no and
/// replace questions, go-to-line, the ^W banner and the ^H help screen.
/// </summary>
internal sealed partial class Editor
{
    // Ctrl+G. Reuses the save-as prompt rather than growing a second modal editor.
    // An unparseable or out-of-range line says so and leaves the caret alone; Esc
    // cancels without a message, because the user already knows they cancelled.
    private void DoGoToLine()
    {
        string? entered = RunPrompt("Go to line: ");
        if (entered is null) return;

        entered = entered.Trim();
        if (entered.Length == 0) return;

        if (!int.TryParse(entered, out int line))
        {
            _view.SetMessage($"Not a line number: {entered}", MessageKind.Error);
            return;
        }

        if (!_commands.TryGoToLine(line))
            _view.SetMessage($"No line {line} (buffer has {_buffer.LineCount})", MessageKind.Error);
    }

    // ^W. Reports the selection when there is one and the whole buffer when there is
    // not, which is the question you are actually asking in each case — nobody
    // highlights a paragraph and then wants the file's total.
    //
    // A one-shot message rather than a permanent corner of the title row: the count
    // is O(buffer) and the title row is redrawn every frame, so a persistent version
    // would want a cache invalidated off LinesChanged to earn its place. This answers
    // the same question for none of that.
    private void ShowStats()
    {
        bool selected = _commands.HasSelection;
        TextStats stats = selected ? _commands.CountSelection() : TextStats.Of(_buffer);

        _view.Message = (selected ? "Selected: " : "")
            + $"{stats.Lines:N0} line{Plural(stats.Lines)}"
            + $"   {stats.Words:N0} word{Plural(stats.Words)}"
            + $"   {stats.Chars:N0} char{Plural(stats.Chars)}";
    }

    private static string Plural(int count) => count == 1 ? "" : "s";

    // A modal line editor on the message row. Returns the entered text, or null on Esc.
    //
    // `onChord` gets first refusal on Ctrl/Alt combinations and returns whether it
    // consumed one. Without it the prompt swallows every chord (see the filter near
    // the bottom), which is right for Save-as and go-to-line and wrong for search,
    // where Alt+C and Alt+W have to toggle case and whole word mid-term.
    // `onSubmit` gets Enter when it is supplied, and returns whether to stay open. That
    // is what makes ^F a mode rather than a one-shot: the find prompt searches on every
    // Enter and keeps the row, so walking a file is one key rather than Esc-then-F3.
    // With it null Enter accepts as before, which is what Save-as, go-to-line and both
    // halves of ^R still want.
    private string? RunPrompt(string label, string initial = "",
                              Func<InputEvent, Prompt, bool>? onChord = null,
                              Func<Prompt, bool>? onSubmit = null)
    {
        var prompt = new Prompt(label, initial);
        _view.ActivePrompt = prompt;
        try
        {
            while (true)
            {
                Draw();
                _modalBatch.Clear();
                if (_reader.ReadBatch(_modalBatch) == 0) continue;

                foreach (InputEvent ev in _modalBatch)
                {
                    if (ev.Kind == InputEventKind.Resize) { _screen.Resize(ev.Width, ev.Height); continue; }
                    if (ev.Kind != InputEventKind.Key) continue;

                    switch (ev.Key)
                    {
                        case ConsoleKey.Escape: return null;
                        case ConsoleKey.Enter:
                            if (onSubmit is null || !onSubmit(prompt)) return prompt.Input;
                            continue;
                        case ConsoleKey.Backspace: prompt.Backspace(); continue;
                        case ConsoleKey.Delete: prompt.Delete(); continue;
                        case ConsoleKey.LeftArrow: prompt.Left(); continue;
                        case ConsoleKey.RightArrow: prompt.Right(); continue;
                        case ConsoleKey.Home: prompt.Home(); continue;
                        case ConsoleKey.End: prompt.End(); continue;
                    }

                    if (ev.Ctrl || ev.Alt)
                    {
                        onChord?.Invoke(ev, prompt);
                        continue;
                    }

                    if (ev.Text is { Length: > 0 }) prompt.InsertText(ev.Text);
                    else if (ev.Char >= ' ' && ev.Char != '\x7f') prompt.InsertText(ev.Char.ToString());
                }
            }
        }
        finally
        {
            _view.ActivePrompt = null;
        }
    }

    // A yes/no/cancel question on the message row. 'y'/'n' or null (Esc).
    private char? Confirm(string message)
    {
        _view.SetMessage(message, MessageKind.Prompt);
        try
        {
            while (true)
            {
                Draw();
                _modalBatch.Clear();
                if (_reader.ReadBatch(_modalBatch) == 0) continue;

                foreach (InputEvent ev in _modalBatch)
                {
                    if (ev.Kind == InputEventKind.Resize) { _screen.Resize(ev.Width, ev.Height); continue; }
                    if (ev.Kind != InputEventKind.Key) continue;

                    if (ev.Key == ConsoleKey.Escape) return null;
                    char c = char.ToLowerInvariant(ev.Char);
                    if (c == 'y') return 'y';
                    if (c == 'n') return 'n';
                }
            }
        }
        finally
        {
            _view.Message = "";
        }
    }

    // Confirm's four-answer sibling, for replace. Like the other modal loops it draws
    // every iteration, so the match the question is about is highlighted and scrolled
    // into view before the question is asked — a "replace this one?" you cannot see
    // is not a question.
    private ReplaceAnswer ConfirmReplace()
    {
        _view.SetMessage("Replace this one?   Y: yes   N: skip   A: all   Esc: stop", MessageKind.Prompt);
        try
        {
            while (true)
            {
                Draw();
                _modalBatch.Clear();
                if (_reader.ReadBatch(_modalBatch) == 0) continue;

                foreach (InputEvent ev in _modalBatch)
                {
                    if (ev.Kind == InputEventKind.Resize) { _screen.Resize(ev.Width, ev.Height); continue; }
                    if (ev.Kind != InputEventKind.Key) continue;

                    if (ev.Key == ConsoleKey.Escape) return ReplaceAnswer.Cancel;
                    switch (char.ToLowerInvariant(ev.Char))
                    {
                        case 'y': return ReplaceAnswer.Yes;
                        case 'n': return ReplaceAnswer.No;
                        case 'a': return ReplaceAnswer.All;
                    }
                }
            }
        }
        finally
        {
            _view.Message = "";
        }
    }

    // ^H. The full keymap over the buffer until any key dismisses it. Painted through
    // the same Screen diff as everything else, so leaving it costs one ordinary frame
    // and there is nothing to restore by hand.
    private void ShowHelp()
    {
        while (true)
        {
            _view.RenderOverlay(HelpScreen.Title, HelpScreen.Lines, HelpScreen.Footer);
            Present();

            _modalBatch.Clear();
            if (_reader.ReadBatch(_modalBatch) == 0) continue;

            foreach (InputEvent ev in _modalBatch)
            {
                if (ev.Kind == InputEventKind.Resize) { _screen.Resize(ev.Width, ev.Height); continue; }
                if (ev.Kind == InputEventKind.Key) return;
            }
        }
    }
}
