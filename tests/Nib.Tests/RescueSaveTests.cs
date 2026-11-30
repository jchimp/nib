using System.Text;
using Nib.Model;
using Xunit;

namespace Nib.Tests;

/// <summary>
/// <see cref="FileIo.WriteRescue"/>: when the console dies under a modified buffer,
/// the text goes to a <c>.save</c> file beside the original, as nano does. It must
/// never touch the original and never overwrite an earlier rescue.
/// </summary>
public sealed class RescueSaveTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("nib-rescue-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Original(string text)
    {
        string path = Path.Combine(_dir, "app.conf");
        File.WriteAllText(path, text);
        return path;
    }

    private static void Type(TextBuffer buffer, string text) =>
        buffer.InsertMultiline(new TextPosition(0, 0), text);

    [Fact]
    public void Writes_beside_the_file_and_leaves_the_original_alone()
    {
        string path = Original("port = 8080\n");
        TextBuffer buffer = FileIo.Load(path);
        Type(buffer, "# edited\n");

        string written = FileIo.WriteRescue(buffer, _dir);

        Assert.Equal(path + ".save", written);
        Assert.Equal("# edited\nport = 8080\n", File.ReadAllText(written));
        Assert.Equal("port = 8080\n", File.ReadAllText(path));
        Assert.True(buffer.IsModified); // a rescue is not a save
    }

    [Fact]
    public void Never_overwrites_an_earlier_rescue()
    {
        string path = Original("a\n");
        File.WriteAllText(path + ".save", "older rescue");
        TextBuffer buffer = FileIo.Load(path);

        string written = FileIo.WriteRescue(buffer, _dir);

        Assert.Equal(path + ".save.1", written);
        Assert.Equal("older rescue", File.ReadAllText(path + ".save"));
    }

    [Fact]
    public void Unnamed_buffer_goes_to_nib_save_in_the_fallback_directory()
    {
        TextBuffer buffer = TextBuffer.Empty();
        Type(buffer, "scratch");

        string written = FileIo.WriteRescue(buffer, _dir);

        Assert.Equal(Path.Combine(_dir, "nib.save"), written);
        Assert.Equal("scratch", File.ReadAllText(written));
    }

    [Fact]
    public void Keeps_the_encoding_and_bom()
    {
        string path = Path.Combine(_dir, "bom.txt");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, (byte)'x', (byte)'\r', (byte)'\n']);
        TextBuffer buffer = FileIo.Load(path);

        byte[] rescued = File.ReadAllBytes(FileIo.WriteRescue(buffer, _dir));

        Assert.Equal(File.ReadAllBytes(path), rescued);
    }
}
