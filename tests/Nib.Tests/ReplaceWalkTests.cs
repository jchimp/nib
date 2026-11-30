using Nib.Commands;
using Nib.Model;
using Xunit;

namespace Nib.Tests;

/// <summary>
/// The ^R loop, driven by a scripted list of answers instead of a keyboard. Before
/// <see cref="ReplaceWalk"/> was pulled out of the editor this was the most intricate
/// code in nib and the only part of it with no test.
/// </summary>
public class ReplaceWalkTests
{
    private sealed class NoClipboard : IClipboard
    {
        public string GetText() => "";
        public bool SetText(string text) => true;
    }

    private static (EditorCommands Cmd, TextBuffer Buf) Setup(params string[] lines)
    {
        var list = new List<Line>();
        for (int i = 0; i < lines.Length; i++)
            list.Add(new Line(lines[i], i == lines.Length - 1 ? LineEnding.None : LineEnding.Lf));
        var buffer = new TextBuffer(list, DocumentEncoding.Utf8NoBom, null);
        return (new EditorCommands(buffer, new Cursor(buffer), new NoClipboard()), buffer);
    }

    // What the editor does before the walk: the prompt stores the term on Search.
    private static SearchQuery Term(EditorCommands cmd, string text)
    {
        cmd.Search.Text = text;
        return cmd.Search.Query;
    }

    // Answers in order; asking past the end of the script is a test bug.
    private static Func<ReplaceAnswer> Script(params ReplaceAnswer[] answers)
    {
        var queue = new Queue<ReplaceAnswer>(answers);
        return () => queue.Dequeue();
    }

    private static string Text(TextBuffer buf) => buf.ToText();

    private static void Select(EditorCommands cmd, int r0, int c0, int r1, int c1) =>
        cmd.SelectRange(new TextPosition(r0, c0), new TextPosition(r1, c1));

    [Fact]
    public void Yes_and_no_replace_only_the_answered_hits()
    {
        var (cmd, buf) = Setup("a x a x a");
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "B", null,
            Script(ReplaceAnswer.Yes, ReplaceAnswer.No, ReplaceAnswer.Yes));
        Assert.Equal(new ReplaceResult(2, false), result);
        Assert.Equal("B x a x B", Text(buf));
    }

    [Fact]
    public void All_replaces_this_hit_and_every_later_one_in_one_undo_step()
    {
        var (cmd, buf) = Setup("a a a a");
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "B", null,
            Script(ReplaceAnswer.No, ReplaceAnswer.All));
        Assert.Equal(new ReplaceResult(3, false), result);
        Assert.Equal("a B B B", Text(buf));
        cmd.Undo();
        Assert.Equal("a a a a", Text(buf));
    }

    [Fact]
    public void Cancel_after_a_replacement_keeps_it_and_reports_cancelled()
    {
        var (cmd, buf) = Setup("a a a");
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "B", null,
            Script(ReplaceAnswer.Yes, ReplaceAnswer.Cancel));
        Assert.Equal(new ReplaceResult(1, true), result);
        Assert.Equal("B a a", Text(buf));
    }

    [Fact]
    public void Starts_at_the_top_even_with_the_caret_below_the_first_hit()
    {
        var (cmd, buf) = Setup("a", "a", "a");
        cmd.Cursor.MoveTo(2, 1);
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "B", null,
            Script(ReplaceAnswer.Yes, ReplaceAnswer.Yes, ReplaceAnswer.Yes));
        Assert.Equal(3, result.Replaced);
        Assert.Equal("B\nB\nB", Text(buf));
    }

    [Fact]
    public void Stops_at_the_wrap_instead_of_offering_a_hit_twice()
    {
        var (cmd, buf) = Setup("a b a");
        // Two No answers cover both hits; a third ask would throw on the empty script.
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "B", null,
            Script(ReplaceAnswer.No, ReplaceAnswer.No));
        Assert.Equal(new ReplaceResult(0, false), result);
        Assert.Equal("a b a", Text(buf));
    }

    [Fact]
    public void A_selection_bounds_the_pass()
    {
        var (cmd, buf) = Setup("a a a a");
        Select(cmd, 0, 2, 0, 5); // covers the second and third "a"
        ReplaceScope? scope = cmd.CurrentSelection();
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "B", scope,
            Script(ReplaceAnswer.Yes, ReplaceAnswer.Yes));
        Assert.Equal(2, result.Replaced);
        Assert.Equal("a B B a", Text(buf));
    }

    [Fact]
    public void A_growing_replacement_does_not_walk_the_last_hit_out_of_the_selection()
    {
        // Without AfterReplacing, the first "aaa" pushes the third "a" past the old end.
        var (cmd, buf) = Setup("a a a a");
        Select(cmd, 0, 0, 0, 5);
        ReplaceScope? scope = cmd.CurrentSelection();
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "aaa", scope,
            Script(ReplaceAnswer.Yes, ReplaceAnswer.Yes, ReplaceAnswer.Yes));
        Assert.Equal(3, result.Replaced);
        Assert.Equal("aaa aaa aaa a", Text(buf));
    }

    [Fact]
    public void All_inside_a_selection_stops_at_its_end()
    {
        var (cmd, buf) = Setup("a a a a");
        Select(cmd, 0, 0, 0, 3);
        ReplaceScope? scope = cmd.CurrentSelection();
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "B", scope, Script(ReplaceAnswer.All));
        Assert.Equal(2, result.Replaced);
        Assert.Equal("B B a a", Text(buf));
    }

    [Fact]
    public void Nothing_replaced_puts_the_caret_back()
    {
        var (cmd, _) = Setup("a", "b", "a");
        cmd.Cursor.MoveTo(1, 1);
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "B", null, Script(ReplaceAnswer.Cancel));
        Assert.Equal(new ReplaceResult(0, true), result);
        Assert.Equal((1, 1), (cmd.Cursor.Row, cmd.Cursor.Col));
        Assert.False(cmd.HasSelection);
    }

    [Fact]
    public void Nothing_replaced_puts_the_selection_back()
    {
        var (cmd, _) = Setup("a a a");
        Select(cmd, 0, 2, 0, 5);
        ReplaceScope? scope = cmd.CurrentSelection();
        ReplaceWalk.Run(cmd, Term(cmd, "a"), "B", scope, Script(ReplaceAnswer.Cancel));
        Assert.Equal(scope, cmd.CurrentSelection());
    }

    [Fact]
    public void A_term_that_is_not_there_asks_nothing()
    {
        var (cmd, buf) = Setup("abc");
        var result = ReplaceWalk.Run(cmd, Term(cmd, "zz"), "B", null, Script());
        Assert.Equal(new ReplaceResult(0, false), result);
        Assert.Equal("abc", Text(buf));
    }

    [Fact]
    public void Replacement_containing_the_term_terminates()
    {
        // "a" -> "aa": resuming from the match start would find the replacement forever.
        var (cmd, buf) = Setup("a a");
        var result = ReplaceWalk.Run(cmd, Term(cmd, "a"), "aa", null,
            Script(ReplaceAnswer.Yes, ReplaceAnswer.Yes));
        Assert.Equal(2, result.Replaced);
        Assert.Equal("aa aa", Text(buf));
    }
}
