namespace Nib.Terminal;

/// <summary>
/// The console input handle stopped working: the window or tab went away, or the
/// console was detached. Thrown rather than returned because every input loop
/// (the editor's and each modal's) would otherwise read "no events", call again,
/// fail again, and spin a core. An exception unwinds all of them at once.
/// </summary>
public sealed class ConsoleLostException : IOException
{
    public ConsoleLostException(int win32Error)
        : base($"Console input failed (Win32 error {win32Error}).") =>
        Win32Error = win32Error;

    public int Win32Error { get; }
}
