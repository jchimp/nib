using Nib.Commands;
using Nib.Highlight;
using Nib.Model;
using Nib.Terminal;
using Nib.Ui;

namespace Nib;

/// <summary>Save, Save As, the write they share, and quit.</summary>
internal sealed partial class Editor
{
    // Ctrl+S. Save to the buffer's path, prompting for one if it is new. Returns
    // whether a write actually happened (the quit-then-save path needs to know).
    private bool DoSave()
    {
        string? path = _buffer.Path;
        if (path is null)
        {
            path = RunPrompt("Save as: ");
            if (string.IsNullOrEmpty(path)) { _view.Message = "Cancelled"; return false; }
        }
        return WriteTo(path);
    }

    // Ctrl+O. Always asks, pre-filled with the current name so a rename is an edit
    // rather than a retype. Writing over a *different* existing file gets a yes/no
    // first, as nano does; saving back to the file's own path is what ^S already
    // does silently and needs no ceremony here either.
    private void DoSaveAs()
    {
        string? path = RunPrompt("Save as: ", _buffer.Path ?? "");
        if (string.IsNullOrEmpty(path)) { _view.Message = "Cancelled"; return; }

        bool samePath = _buffer.Path is not null
            && string.Equals(Path.GetFullPath(path), Path.GetFullPath(_buffer.Path), StringComparison.OrdinalIgnoreCase);
        if (!samePath && File.Exists(path)
            && Confirm("File exists, overwrite?   Y: yes   N: no") != 'y')
        {
            _view.Message = "Cancelled";
            return;
        }

        WriteTo(path);
    }

    // The write itself, shared by ^S and ^O. FileIo.Save rebinds the buffer to the
    // path on success, so after a save-as the title row and the next ^S both follow.
    private bool WriteTo(string path)
    {
        // Only for the buffer's own file. Save As to a different path has already
        // asked about overwriting whatever is there.
        bool ownFile = _buffer.Path is not null
            && string.Equals(Path.GetFullPath(path), Path.GetFullPath(_buffer.Path), StringComparison.OrdinalIgnoreCase);
        if (ownFile && FileIo.ChangedOnDisk(_buffer)
            && Confirm("File changed on disk since nib read it. Overwrite?   Y: yes   N: no") != 'y')
        {
            // ^O to another name keeps both versions.
            _view.Message = "Not saved; ^O saves under another name";
            return false;
        }

        try
        {
            FileIo.Save(_buffer, path);
            _view.Message = $"Wrote {LinesWritten()} lines";
            return true;
        }
        catch (Exception ex)
        {
            _view.SetMessage($"Error: {ex.Message}", MessageKind.Error);
            return false;
        }
    }

    // nano-style line count: the trailing empty, unterminated line (from a file that
    // ended with a newline) is not a line the user thinks of as written. Shared with
    // ^W so the two can never report different totals for the same buffer.
    private int LinesWritten() => TextStats.LineCount(_buffer);

    // Ctrl+X. Clean buffer quits immediately; a modified one asks first.
    private bool TryQuit()
    {
        if (!_buffer.IsModified) return true;

        char? answer = Confirm("Save modified buffer?   Y: yes   N: no   Esc: cancel");
        return answer switch
        {
            'y' => DoSave(),   // only quit if the save succeeded
            'n' => true,       // discard changes
            _ => false,        // Esc / cancel
        };
    }
}
