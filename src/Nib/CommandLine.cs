using Nib.Model;

namespace Nib;

/// <summary>Turns <c>args</c> into a <see cref="ParsedArgs"/>. Nothing here touches the console.</summary>
internal static class CommandLine
{
    /// <summary>
    /// The command line, with the four config-backed settings left null when their
    /// flag was not passed so <c>Program.Main</c> can layer the config file under
    /// them. Unrecognised <c>-flags</c> are ignored, as they always have been.
    /// </summary>
    internal static ParsedArgs Parse(string[] args)
    {
        var result = new ParsedArgs();

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            switch (a)
            {
                case "--probe": result.Probe = true; break;
                case "--soak": result.Soak = true; break;
                case "--theme": result.Theme = i + 1 < args.Length ? args[++i] : null; break;
                case "--tab-width":
                    if (i + 1 < args.Length && int.TryParse(args[++i], out int w)
                        && w >= Config.MinTabWidth && w <= Config.MaxTabWidth)
                        result.TabWidth = w;
                    break;
                case "--mouse": result.Mouse = true; break;
                case "--no-mouse": result.Mouse = false; break;
                case "--no-config": result.NoConfig = true; break;
                case "--line-numbers" or "-l": result.LineNumbers = true; break;
                case "--no-line-numbers": result.LineNumbers = false; break;
                case "--help" or "-h": result.Help = true; break;
                case "--version" or "-v": result.Version = true; break;
                default:
                    // `+123` opens at a line, as nano does. It does not start with '-',
                    // so without this it would be taken for the filename.
                    if (a.Length > 1 && a[0] == '+' && int.TryParse(a[1..], out int n) && n > 0)
                        result.StartLine = n;
                    else if (!a.StartsWith('-'))
                    {
                        result.Positional.Add(a);
                        result.File ??= a;
                    }
                    break;
            }
        }

        return result;
    }
}

/// <summary>
/// What <see cref="CommandLine.Parse"/> found on the command line. The four settings
/// that <c>config.toml</c> also carries are nullable: null means "the flag was not
/// passed", which is what lets the config file supply a value without a flag that
/// defaults to the same thing overriding it.
/// </summary>
internal sealed class ParsedArgs
{
    public bool Probe { get; set; }
    public bool Soak { get; set; }
    public bool Help { get; set; }
    public bool Version { get; set; }
    public bool NoConfig { get; set; }

    public string? File { get; set; }
    public int StartLine { get; set; } // 0 = unset; nano's +LINE
    public List<string> Positional { get; } = new();

    public string? Theme { get; set; }
    public int? TabWidth { get; set; }
    public bool? Mouse { get; set; }
    public bool? LineNumbers { get; set; }
}
