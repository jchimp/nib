using System.Text;

namespace Nib.Model;

/// <summary>
/// Load and save that preserve the file's bytes: its encoding, its BOM (or
/// absence of one), and each line's own terminator. Console-free by rule.
///
/// The single most important behaviour in the project is that loading a file and
/// saving it with no edits produces identical bytes — that is what keeps Nib from
/// quietly corrupting a config. Detection order and the atomic write below both
/// exist to protect it.
/// </summary>
public static class FileIo
{
    // Strict UTF-8: throw on invalid bytes so we can tell a real UTF-8 file from a
    // legacy single-byte one, instead of silently substituting U+FFFD (which would
    // make a save lossy).
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static TextBuffer Load(string path)
    {
        // Stamped *before* the read: a write landing between the two then leaves the
        // stamp older than the file, and the next save asks. Stamped after, that
        // write would be lost without a word.
        DateTime stamp = WriteTimeOf(path);
        byte[] bytes = File.ReadAllBytes(path);
        (DocumentEncoding enc, int bomLen) = DetectEncoding(bytes);
        string text = enc.Encoding.GetString(bytes, bomLen, bytes.Length - bomLen);
        return new TextBuffer(SplitLines(text), enc, path) { DiskWriteTimeUtc = stamp };
    }

    /// <summary>
    /// True when the file at the buffer's path is not the one nib last read or wrote:
    /// its last-write time moved, or a file now stands where there was none. A sync
    /// client, a deploy script or a second editor did that, and saving now would throw
    /// their change away. False with no path, or when the file is gone (a save just
    /// recreates it, and there is nothing on disk to lose).
    /// </summary>
    public static bool ChangedOnDisk(TextBuffer buffer)
    {
        if (buffer.Path is null) return false;
        string target = ResolveLinkTarget(buffer.Path);
        if (!File.Exists(target)) return false;
        return buffer.DiskWriteTimeUtc is not { } stamp || File.GetLastWriteTimeUtc(target) != stamp;
    }

    /// <summary>
    /// nano's emergency save: when the console dies under a modified buffer, write it
    /// to <c>&lt;path&gt;.save</c> (or <c>nib.save</c> in <paramref name="fallbackDirectory"/>
    /// for a buffer with no name), then <c>.save.1</c>, <c>.save.2</c>... if those exist.
    /// Never touches the real file and never overwrites anything: the user decides
    /// later which version wins. Does not mark the buffer saved. Returns the path
    /// written.
    /// </summary>
    public static string WriteRescue(TextBuffer buffer, string fallbackDirectory)
    {
        string stem = buffer.Path is { } p
            ? Path.GetFullPath(p) + ".save"
            : Path.Combine(fallbackDirectory, "nib.save");

        byte[] body = buffer.Encoding.Encoding.GetBytes(buffer.ToText());
        for (int n = 0; n < 1000; n++)
        {
            string candidate = n == 0 ? stem : $"{stem}.{n}";
            try
            {
                // CreateNew is the no-overwrite rule, and it holds even against a file
                // that appeared between a check and the open.
                using var stream = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(buffer.Encoding.Bom);
                stream.Write(body);
                stream.Flush(flushToDisk: true);
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // Taken; try the next number.
            }
        }
        throw new IOException($"No free name for a rescue copy next to {stem}.");
    }

    // The target's time, not the link's: a symlink's own timestamp does not move when
    // the file it points at is edited.
    private static DateTime WriteTimeOf(string path) =>
        File.GetLastWriteTimeUtc(ResolveLinkTarget(path));

    /// <summary>
    /// Write <paramref name="buffer"/> to <paramref name="path"/> atomically: a temp
    /// file in the same directory, then a replace. An interrupted or failed write
    /// leaves the original file untouched — never a truncated config.
    /// </summary>
    public static void Save(TextBuffer buffer, string path)
    {
        DocumentEncoding enc = buffer.Encoding;
        byte[] body = enc.Encoding.GetBytes(buffer.ToText());

        byte[] output;
        if (enc.HasBom)
        {
            output = new byte[enc.Bom.Length + body.Length];
            Array.Copy(enc.Bom, output, enc.Bom.Length);
            Array.Copy(body, 0, output, enc.Bom.Length, body.Length);
        }
        else
        {
            output = body;
        }

        // A symlink is written *through*, not replaced: ReplaceFile refuses a reparse
        // point (Win32 1464, "does not support the current operation on symbolic
        // links"), and swapping the link for a plain file would quietly detach a
        // dotfiles checkout. So the temp-and-replace happens at the final target.
        string target = ResolveLinkTarget(path);

        // Same directory as the *target* so File.Replace stays on one volume (a
        // cross-volume replace is a copy, which defeats atomicity). The link and its
        // target need not share a volume, so this cannot be derived from `path`.
        string dir = Path.GetDirectoryName(target) ?? ".";
        string temp = Path.Combine(dir, $".{Path.GetFileName(target)}.nib-tmp");

        try
        {
            // Flushed to the disk, not only to the OS cache, before the replace. Without
            // it a power cut after the rename can leave the file pointing at data that
            // was never written: the truncated config the summary above rules out.
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(output);
                stream.Flush(flushToDisk: true);
            }

            // A dangling link takes the Move branch and creates its target, which is
            // what writing through a link means.
            if (File.Exists(target))
                File.Replace(temp, target, destinationBackupFileName: null);
            else
                File.Move(temp, target);
        }
        catch
        {
            // Best-effort cleanup; leave the original intact regardless.
            try { File.Delete(temp); } catch { /* ignore */ }
            throw;
        }

        // The path the user typed, not the target: the title row should keep saying
        // what they opened, and the next save resolves again (one stat).
        buffer.Path = path;
        buffer.DiskWriteTimeUtc = File.GetLastWriteTimeUtc(target);
        buffer.MarkSaved();
    }

    /// <summary>
    /// Where a write to <paramref name="path"/> actually lands: the end of a chain of
    /// symlinks, or the path itself for a regular file. Public so the test for the
    /// no-link case can run on a machine that cannot create links.
    /// </summary>
    public static string ResolveLinkTarget(string path)
    {
        string full = Path.GetFullPath(path);
        try
        {
            // Null for anything that is not a link. An unusual reparse point (a cloud
            // placeholder, say) that cannot be resolved falls back to the plain path
            // and reports whatever Replace says about it, as it did before.
            return new FileInfo(full).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? full;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return full;
        }
    }

    // BOM sniffing. UTF-32 LE (FF FE 00 00) must be checked before UTF-16 LE
    // (FF FE) because the shorter mark is a prefix of the longer one.
    private static (DocumentEncoding, int BomLength) DetectEncoding(byte[] b)
    {
        if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xFE && b[2] == 0x00 && b[3] == 0x00)
            return (new DocumentEncoding(new UTF32Encoding(bigEndian: false, byteOrderMark: false), b[..4]) { DisplayName = "UTF-32 LE" }, 4);
        if (b.Length >= 4 && b[0] == 0x00 && b[1] == 0x00 && b[2] == 0xFE && b[3] == 0xFF)
            return (new DocumentEncoding(new UTF32Encoding(bigEndian: true, byteOrderMark: false), b[..4]) { DisplayName = "UTF-32 BE" }, 4);
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
            return (new DocumentEncoding(new UTF8Encoding(false), b[..3]) { DisplayName = "UTF-8 BOM" }, 3);
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE)
            return (new DocumentEncoding(new UnicodeEncoding(bigEndian: false, byteOrderMark: false), b[..2]) { DisplayName = "UTF-16 LE" }, 2);
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF)
            return (new DocumentEncoding(new UnicodeEncoding(bigEndian: true, byteOrderMark: false), b[..2]) { DisplayName = "UTF-16 BE" }, 2);

        // No BOM: assume UTF-8, but fall back to Latin1 if it doesn't decode. Latin1
        // maps every byte 0x00-0xFF reversibly, so a legacy config still round-trips
        // exactly — and it needs no code-page package (see the plan's encoding note).
        try
        {
            _ = StrictUtf8.GetString(b);
            return (new DocumentEncoding(new UTF8Encoding(false), []) { DisplayName = "UTF-8" }, 0);
        }
        catch (DecoderFallbackException)
        {
            return (new DocumentEncoding(Encoding.Latin1, []) { DisplayName = "Latin-1" }, 0);
        }
    }

    // Split into lines, recording each terminator. A trailing terminator yields a
    // final empty line with LineEnding.None (which emits nothing on save), so the
    // byte count is preserved either way.
    private static List<Line> SplitLines(string text)
    {
        var lines = new List<Line>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\n')
            {
                lines.Add(new Line(text[start..i], LineEnding.Lf));
                start = i + 1;
            }
            else if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    lines.Add(new Line(text[start..i], LineEnding.CrLf));
                    i++; // consume the \n of \r\n
                }
                else
                {
                    lines.Add(new Line(text[start..i], LineEnding.Cr));
                }
                start = i + 1;
            }
        }
        lines.Add(new Line(text[start..], LineEnding.None));
        return lines;
    }
}
