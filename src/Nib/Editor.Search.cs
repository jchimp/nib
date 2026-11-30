using Nib.Commands;
using Nib.Highlight;
using Nib.Model;
using Nib.Terminal;
using Nib.Ui;

namespace Nib;

/// <summary>Find, find again and replace: the prompts and messages around <see cref="EditorCommands"/>'s search.</summary>
internal sealed partial class Editor
{
    // ---- search and replace -------------------------------------------------

    // Ctrl+F. A mode, not a one-shot: the prompt stays up and every Enter advances to
    // the next match, wrapping round the file. Esc leaves it, and leaves the caret on
    // the match reached — so the common "find it, then edit it" is Esc and type,
    // rather than Esc and navigate back to where the search had already put you.
    //
    // The term and the toggles are remembered, so the prompt opens pre-filled and F3
    // repeats the walk from outside the prompt.
    private void DoFind()
    {
        SearchState state = _commands.Search;

        // The query as last submitted. Comparing the whole SearchQuery — a record
        // struct — is what makes Alt+C mid-walk restart the search under the new rules
        // instead of advancing under the old ones: the toggles are part of the value,
        // so an edited term and a flipped toggle are the same case and need no separate
        // bookkeeping.
        SearchQuery? submitted = null;
        string status = "";
        MessageKind kind = MessageKind.Info;

        RunSearchPrompt("Search", prompt =>
        {
            if (prompt.Input.Length == 0)
            {
                status = "";
                prompt.SetStatus("");
                return true;
            }

            var query = new SearchQuery(prompt.Input, state.MatchCase, state.WholeWord);
            SearchOutcome outcome = query == submitted
                ? _commands.FindAgain(backwards: false)
                : _commands.Find(query, backwards: false);
            submitted = query;

            (status, kind) = Describe(outcome, query.Text);
            prompt.SetStatus(status, kind);
            return true; // stay open
        });

        // Carry the last thing the prompt said onto the message row, so Esc-ing out of
        // a failed search still leaves the reason on screen.
        _view.SetMessage(status, kind);
    }

    // F3 / Shift+F3. No prompt at all — direction is the key, not a mode, so there is
    // never a toggle to be caught on the wrong side of.
    private void DoFindAgain(bool backwards)
        => Report(_commands.FindAgain(backwards), _commands.Search.Text);

    // Ctrl+R. The prompts and the messages; the walk itself is ReplaceWalk, which
    // explains the scoping rules.
    private void DoReplace()
    {
        // Before any prompt, and before any search: a hit calls SelectRange, which
        // overwrites the very selection this pass is supposed to be bounded by.
        ReplaceScope? original = _commands.CurrentSelection();

        if (PromptForQuery("Replace") is not { } query) return;

        string? with = RunPrompt("Replace with: ", _commands.Search.Replacement);
        if (with is null) return;
        _commands.Search.Replacement = with;

        (int replaced, bool cancelled) = ReplaceWalk.Run(_commands, query, with, original, ConfirmReplace);

        if (replaced == 0)
            _view.SetMessage(cancelled ? "Cancelled" : $"Not found: {query.Text}",
                             cancelled ? MessageKind.Info : MessageKind.Error);
        else
            _view.Message = $"Replaced {replaced} occurrence{(replaced == 1 ? "" : "s")}"
                          + (original is null ? "" : " in selection")
                          + (cancelled ? " (cancelled)" : "");
    }

    // The prompt both ^F and ^R type their term into: it carries the case and
    // whole-word toggles in its own label and lets Alt+C / Alt+W flip them mid-term.
    // `onSubmit` is what separates the two — ^F stays open and searches on each Enter,
    // ^R passes null and accepts, because a second prompt follows immediately.
    private string? RunSearchPrompt(string verb, Func<Prompt, bool>? onSubmit)
    {
        SearchState state = _commands.Search;
        string Label() => $"{verb}{Badges(state)}: ";

        return RunPrompt(Label(), state.Text, (ev, prompt) =>
        {
            if (!ev.Alt) return false;
            switch (ev.Key)
            {
                case ConsoleKey.C: state.MatchCase = !state.MatchCase; break;
                case ConsoleKey.W: state.WholeWord = !state.WholeWord; break;
                default: return false;
            }
            prompt.Label = Label(); // the badges are the only place this state shows
            return true;
        }, onSubmit);
    }

    // The accept-on-Enter form, for ^R. Null on Esc or an empty term.
    private SearchQuery? PromptForQuery(string verb)
    {
        SearchState state = _commands.Search;
        string? entered = RunSearchPrompt(verb, onSubmit: null);

        if (string.IsNullOrEmpty(entered)) return null;
        return new SearchQuery(entered, state.MatchCase, state.WholeWord);
    }

    private static string Badges(SearchState state)
        => (state.MatchCase ? " [Aa]" : "") + (state.WholeWord ? " [W]" : "");

    // A found match needs no message: the highlight is the answer. The other three
    // outcomes do, and "not found" says so without the caret having moved.
    //
    // One mapping, two destinations — the message row for F3, the prompt's own status
    // run for the ^F walk. They said different things about the same outcome while it
    // was written out twice.
    private static (string Text, MessageKind Kind) Describe(SearchOutcome outcome, string term) => outcome switch
    {
        SearchOutcome.FoundWrapped => ("Search wrapped", MessageKind.Info),
        SearchOutcome.NotFound => ($"Not found: {term}", MessageKind.Error),
        SearchOutcome.NoQuery => ("Nothing to search for — ^F first", MessageKind.Error),
        _ => ("", MessageKind.Info),
    };

    private void Report(SearchOutcome outcome, string term)
    {
        (string text, MessageKind kind) = Describe(outcome, term);
        if (text.Length > 0) _view.SetMessage(text, kind);
    }
}
