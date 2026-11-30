using Nib.Model;

namespace Nib.Commands;

/// <summary>The four answers to "Replace this one?".</summary>
public enum ReplaceAnswer { Yes, No, All, Cancel }

/// <summary>How a ^R pass ended: how many hits were replaced, and whether Esc stopped it.</summary>
public readonly record struct ReplaceResult(int Replaced, bool Cancelled);

/// <summary>
/// The ^R loop: walk the hits, ask about each, replace or skip, and hand the rest to
/// one undo-step <see cref="EditorCommands.ReplaceAll"/> on A. It lives here rather
/// than in the editor because it is the most intricate control flow in nib, and in
/// the editor it read keys straight from the console and could not be tested. The
/// question is a function, so a test passes a scripted list of answers.
///
/// With a selection the pass is confined to it, which is the answer to "replace
/// these three, not the ninety elsewhere in the file" without a regex. With nothing
/// selected it starts at the top rather than at the caret. nano replaces from the
/// cursor, but "Replaced 3" on a file containing 11 hits, because the other 8 were
/// above where you happened to be sitting, is a bug report waiting to happen; and
/// starting at the top gives the walk a natural end.
/// </summary>
public static class ReplaceWalk
{
    /// <param name="commands">The editor's commands; the walk moves its caret and selection.</param>
    /// <param name="query">The term and its case and whole-word rules.</param>
    /// <param name="with">The replacement text.</param>
    /// <param name="original">
    /// The selection as it was <em>before</em> any prompt or search: a hit calls
    /// <c>SelectRange</c>, which overwrites the very selection the pass is bounded by,
    /// so the caller has to capture it first. Null for a whole-file pass.
    /// </param>
    /// <param name="ask">Asked once per hit, with that hit selected.</param>
    public static ReplaceResult Run(
        EditorCommands commands, SearchQuery query, string with,
        ReplaceScope? original, Func<ReplaceAnswer> ask)
    {
        // Where the user was, in case the pass changes nothing. Walking from the top
        // means even a cancelled replace has already moved them, and being dumped at
        // line 1 for answering Esc is exactly the "lost my place" that search itself
        // is careful not to do.
        int homeRow = commands.Cursor.Row;
        int homeCol = commands.Cursor.Col;

        ReplaceScope? scope = original;
        if (scope is { } start)
            commands.Move(() => commands.Cursor.MoveTo(start.Start.Row, start.Start.Col), extend: false);
        else
            commands.Move(commands.Cursor.DocumentStart, extend: false);

        int replaced = 0;
        bool cancelled = false;
        while (true)
        {
            // Only Found continues: FoundWrapped means the scan has come back round
            // to the top and every hit has already been offered once.
            if (commands.FindAgain(backwards: false) != SearchOutcome.Found) break;
            if (commands.LastMatch is not { } match) break;

            // Past the selection, but still inside the file. Wrapping cannot catch this
            // one — the scan has simply walked out the far end of the scope.
            if (scope is { } bound && !bound.Contains(match)) break;

            ReplaceAnswer answer = ask();
            if (answer == ReplaceAnswer.Cancel) { cancelled = true; break; }

            if (answer == ReplaceAnswer.All)
            {
                replaced += commands.ReplaceAll(query, with, match.Start, scope?.End);
                break;
            }

            if (answer == ReplaceAnswer.Yes)
            {
                commands.ReplaceMatch(match, with);
                replaced++;

                // The scope's end moves with the text: a longer replacement pushes it
                // right, a shorter one pulls it left. Skip the adjustment and a growing
                // replacement walks the last match of a selection out of bounds.
                scope = scope?.AfterReplacing(match, with.Length);
            }
            else
            {
                // Skipped. The caret already sits past the match — FindAgain left it
                // on the far end — so dropping the highlight is all that is needed for
                // the next search to resume beyond it rather than offering it again.
                commands.ClearSelection();
            }
        }

        if (replaced == 0)
        {
            // Nothing changed, so put the user back exactly as they were — including
            // the selection, which a cancelled replace has no business eating.
            if (original is { } restore)
                commands.SelectRange(restore.Start, restore.End);
            else
                commands.Move(() => commands.Cursor.MoveTo(homeRow, homeCol), extend: false);
        }

        return new ReplaceResult(replaced, cancelled);
    }
}
