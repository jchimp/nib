using Nib.Model;
using Xunit;

namespace Nib.Tests;

/// <summary>
/// <see cref="FileIo.ChangedOnDisk"/> is what stops ^S from silently overwriting a
/// file that a sync client, a script or another editor changed after nib read it.
/// Times are set explicitly rather than by sleeping, so the tests do not depend on
/// the file system's timestamp resolution.
/// </summary>
public sealed class ChangedOnDiskTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"nib-stale-{Guid.NewGuid():N}.conf");
    private static readonly DateTime Earlier = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Later = Earlier.AddMinutes(5);

    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    private TextBuffer LoadAt(DateTime stamp)
    {
        File.WriteAllText(_path, "port = 8080\n");
        File.SetLastWriteTimeUtc(_path, stamp);
        return FileIo.Load(_path);
    }

    [Fact]
    public void Untouched_file_is_not_changed()
    {
        TextBuffer buffer = LoadAt(Earlier);
        Assert.False(FileIo.ChangedOnDisk(buffer));
    }

    [Fact]
    public void File_written_after_load_is_changed()
    {
        TextBuffer buffer = LoadAt(Earlier);
        File.WriteAllText(_path, "port = 9090\n");
        File.SetLastWriteTimeUtc(_path, Later);
        Assert.True(FileIo.ChangedOnDisk(buffer));
    }

    [Fact]
    public void Saving_takes_a_new_stamp()
    {
        TextBuffer buffer = LoadAt(Earlier);
        File.SetLastWriteTimeUtc(_path, Later);
        FileIo.Save(buffer, _path);
        Assert.False(FileIo.ChangedOnDisk(buffer));
    }

    [Fact]
    public void Deleted_file_is_not_changed()
    {
        // Saving recreates it; there is nothing on disk to lose.
        TextBuffer buffer = LoadAt(Earlier);
        File.Delete(_path);
        Assert.False(FileIo.ChangedOnDisk(buffer));
    }

    [Fact]
    public void New_buffer_whose_file_appeared_is_changed()
    {
        // `nib newfile.conf`, then something else creates newfile.conf.
        TextBuffer buffer = TextBuffer.Empty(_path);
        File.WriteAllText(_path, "made elsewhere\n");
        Assert.True(FileIo.ChangedOnDisk(buffer));
    }

    [Fact]
    public void New_buffer_whose_file_is_still_absent_is_not_changed()
    {
        TextBuffer buffer = TextBuffer.Empty(_path);
        Assert.False(FileIo.ChangedOnDisk(buffer));
    }

    [Fact]
    public void Pathless_buffer_is_not_changed()
    {
        Assert.False(FileIo.ChangedOnDisk(TextBuffer.Empty()));
    }
}
