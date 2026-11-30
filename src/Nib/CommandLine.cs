using Nib.Model;

namespace Nib;

/// <summary>Turns <c>args</c> into a <see cref="ParsedArgs"/>. Nothing here touches the console.</summary>
internal static class CommandLine
{
    /// <summary>
    /// The command line, with the four config-backed settings left null when their
    /// flag was not passed so <c>Program.Main</c> can layer the config file under
    /// them.
    ///
    /// Anything wrong goes on <see cref="ParsedArgs.Problems"/> rather than being
    /// dropped, and <c>Main</c> refuses to open the editor while the list is not
    /// empty. Before, <c>--tab-width 0</c>, an unknown flag and a second file name
    /// were silently ignored, and <c>nib --tab-width a.conf</c> took the file name as
    /// the value and opened an empty buffer, which reads as "nib lost my file".
    /// </summary>
    /// <param name="args">The raw arguments.</param>
    /// <param name="themeIds">
    /// The theme names <c>--theme</c> may take. Passed in rather than looked up so
    /// this stays testable without the embedded manifest; null skips the check.
    /// </param>
    internal static ParsedArgs Parse(string[] args, IReadOnlyCollection<string>? themeIds = null)
    {
        var result = new ParsedArgs();
        bool optionsEnded = false;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];

            // `--` ends the options, so a file whose name starts with '-' can still
            // be opened now that an unknown '-name' is an error.
            if (optionsEnded || (a.Length > 0 && a[0] != '-' && a[0] != '+'))
            {
                result.Positional.Add(a);
                continue;
            }

            switch (a)
            {
                case "--": optionsEnded = true; break;
                case "--probe": result.Probe = true; break;
                case "--soak": result.Soak = true; break;
                case "--theme":
                    if (i + 1 >= args.Length)
                        result.Problems.Add("--theme needs a theme name");
                    else if (themeIds is not null && !themeIds.Contains(args[i + 1], StringComparer.Ordinal))
                        result.Problems.Add($"unknown theme '{args[++i]}' (one of: {string.Join(", ", themeIds)})");
                    else
                        result.Theme = args[++i];
                    break;
                case "--tab-width":
                    // The value is consumed only if it is a number, so `--tab-width
                    // a.conf` reports the missing number and does not swallow the file.
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out int w))
                    {
                        i++;
                        if (w >= Config.MinTabWidth && w <= Config.MaxTabWidth) result.TabWidth = w;
                        else result.Problems.Add(
                            $"--tab-width must be {Config.MinTabWidth} to {Config.MaxTabWidth}, got {w}");
                    }
                    else
                    {
                        result.Problems.Add(
                            $"--tab-width needs a number from {Config.MinTabWidth} to {Config.MaxTabWidth}");
                    }
                    break;
                case "--mouse": result.Mouse = true; break;
                case "--no-mouse": result.Mouse = false; break;
                case "--no-config": result.NoConfig = true; break;
                case "--line-numbers" or "-l": result.LineNumbers = true; break;
                case "--no-line-numbers": result.LineNumbers = false; break;
                case "--help" or "-h": result.Help = true; break;
                case "--version" or "-v": result.Version = true; break;
                default:
                    // `+123` opens at a line, as nano does. Anything else starting with
                    // '+' is a file name, which is how it always behaved.
                    if (a.Length > 1 && a[0] == '+' && int.TryParse(a[1..], out int n) && n > 0)
                        result.StartLine = n;
                    else if (a.StartsWith('-'))
                        result.Problems.Add($"unknown option {a}");
                    else
                        result.Positional.Add(a);
                    break;
            }
        }

        // --soak takes a directory and a pass count; the editor takes one file.
        if (result.Soak)
        {
            if (result.Positional.Count > 2)
                result.Problems.Add($"--soak takes at most a directory and a pass count, also got {result.Positional[2]}");
        }
        else
        {
            if (result.Positional.Count > 0) result.File = result.Positional[0];
            if (result.Positional.Count > 1)
                result.Problems.Add(
                    $"one file at a time; also got {string.Join(" ", result.Positional.Skip(1))}");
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

    /// <summary>What was wrong with the command line, one line each. Empty when nothing was.</summary>
    public List<string> Problems { get; } = new();

    public string? Theme { get; set; }
    public int? TabWidth { get; set; }
    public bool? Mouse { get; set; }
    public bool? LineNumbers { get; set; }
}
