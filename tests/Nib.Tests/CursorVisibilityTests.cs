using Nib.Model;
using Nib.Terminal;
using Nib.Ui;
using Xunit;

namespace Nib.Tests;

/// <summary>
/// A wheel scroll parts the view from the caret. The caret's screen cell is then
/// clamped onto the grid, so the hardware cursor must be hidden, or it shows a
/// caret on a line the caret is not on.
/// </summary>
public class CursorVisibilityTests
{
    private static (EditorView View, Cursor Cursor, Viewport Viewport) Setup(int lineCount)
    {
        var list = new List<Line>();
        for (int i = 0; i < lineCount; i++)
            list.Add(new Line($"line {i}", i == lineCount - 1 ? LineEnding.None : LineEnding.Lf));
        var buffer = new TextBuffer(list, DocumentEncoding.Utf8NoBom, null);
        var screen = new Screen(80, 24); // 20 text rows
        var viewport = new Viewport();
        var cursor = new Cursor(buffer, viewport.TabWidth);
        return (new EditorView(screen, viewport, buffer, cursor), cursor, viewport);
    }

    [Fact]
    public void Caret_in_the_window_shows_the_cursor()
    {
        var (view, _, _) = Setup(100);
        view.Render();
        Assert.True(view.CursorVisible);
    }

    [Fact]
    public void Caret_scrolled_above_the_window_hides_the_cursor()
    {
        var (view, _, viewport) = Setup(100);
        viewport.ScrollLines(3);
        viewport.ClampVertical(100);
        view.Render();
        Assert.False(view.CursorVisible);
    }

    [Fact]
    public void Caret_scrolled_below_the_window_hides_the_cursor()
    {
        var (view, cursor, viewport) = Setup(100);
        cursor.MoveTo(50, 0);
        viewport.EnsureVisible(50, 0, view.TextRows, view.TextColumns);
        viewport.ScrollLines(-30);
        viewport.ClampVertical(100);
        view.Render();
        Assert.False(view.CursorVisible);
    }

    [Fact]
    public void An_active_prompt_always_shows_the_cursor()
    {
        var (view, _, viewport) = Setup(100);
        viewport.ScrollLines(3);
        viewport.ClampVertical(100);
        view.ActivePrompt = new Prompt("Find: ");
        view.Render();
        Assert.True(view.CursorVisible);
    }
}
