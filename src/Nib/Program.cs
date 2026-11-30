using System.Reflection;
using Nib.Commands;
using Nib.Highlight;
using Nib.Model;
using Nib.Terminal;
using Nib.Ui;

namespace Nib;

/// <summary>
/// Entry point: parse the command line (<see cref="CommandLine"/>), layer the config
/// file under it, load the file, then hand the console to <see cref="Editor"/>.
/// <c>nib &lt;file&gt;</c> opens a file for editing — or, if it does not exist yet,
/// an empty buffer already named for it, so a save
/// needs no prompt. <c>+LINE</c> opens at a line; <c>nib --probe</c> runs the
/// phase-1 terminal probe. Loading and saving go through <see cref="FileIo"/>, so
/// bytes, encoding, and line endings are preserved.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        GrammarManifest manifest = GrammarManifest.Load();
        ParsedArgs cli = CommandLine.Parse(args, manifest.ThemeIds);
        if (cli.Help) { PrintHelp(); return 0; }
        if (cli.Version) { PrintVersion(); return 0; }

        // A bad command line stops here, before the console is touched: the user is
        // typing it right now, so the error belongs in their shell, and exit code 2 is
        // the usual "usage error". config.toml problems are different: the file
        // persists, so those open the editor anyway and report on the message row.
        if (cli.Problems.Count > 0)
        {
            foreach (string problem in cli.Problems) Console.Error.WriteLine($"nib: {problem}");
            Console.Error.WriteLine("Run nib --help for usage.");
            return 2;
        }

        // Diagnostic path: no console acquisition, no config, ordinary stdout. See Soak.
        if (cli.Soak)
        {
            string? dir = cli.Positional.Count > 0 ? cli.Positional[0] : null;
            int passes = cli.Positional.Count > 1 && int.TryParse(cli.Positional[1], out int p) ? p : 3;
            return Highlight.Soak.Run(dir, passes);
        }

        // Command line beats config file beats built-in default. Every settings
        // field on ParsedArgs is nullable for exactly this: "--no-mouse was not
        // passed" and "mouse was set to the default" have to be distinguishable, or
        // a config value could never win over a flag that was never typed.
        Config config = Config.Default;
        string? configProblem = null;
        if (!cli.NoConfig)
        {
            config = Config.Load(
                Config.DefaultPath,
                manifest.ThemeIds,
                out IReadOnlyList<string> problems);
            if (problems.Count > 0) configProblem = Config.DescribeProblems(problems);
        }

        string? theme = cli.Theme ?? config.Theme;
        int tabWidth = cli.TabWidth ?? config.TabWidth;
        bool mouse = cli.Mouse ?? config.Mouse;
        bool lineNumbers = cli.LineNumbers ?? config.LineNumbers;
        bool probe = cli.Probe;
        string? file = cli.File;

        // Load before touching the console: a bad path should print to a normal
        // shell, not from inside the alternate screen.
        TextBuffer? buffer = null;
        string? openingMessage = null;
        if (!probe)
        {
            try
            {
                if (file is null)
                {
                    buffer = TextBuffer.Empty();
                }
                else if (File.Exists(file))
                {
                    buffer = FileIo.Load(file);
                }
                else if (Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(file)) ?? "."))
                {
                    // `nib newfile.conf` starts an empty buffer already bound to that
                    // path, so Ctrl+S writes it without a prompt — nano's behaviour, and
                    // the reason FileIo.Save has a File.Move branch. The directory check
                    // matters: without it a typo'd path opens a buffer that can never be
                    // saved, and the user only finds out after typing into it.
                    buffer = TextBuffer.Empty(file);
                    openingMessage = "New File";
                }
                else
                {
                    Console.Error.WriteLine($"nib: {file}: directory does not exist");
                    return 1;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"nib: {file}: {ex.Message}");
                return 1;
            }
        }

        // A settings error the user can act on outranks "New File", which the title
        // row already says.
        if (configProblem is not null) openingMessage = configProblem;

        ConsoleHost host;
        try
        {
            host = ConsoleHost.Acquire(enableMouse: mouse);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"nib: {ex.Message}");
            return 1;
        }

        // Two ways to get here: the window closing (control-handler thread, process
        // dies right after) and a failed read (loop thread). Once only, whichever
        // comes first.
        int rescued = 0;
        string? rescuedTo = null;
        void Rescue()
        {
            if (Interlocked.Exchange(ref rescued, 1) != 0) return;
            if (buffer is { IsModified: true } b)
                rescuedTo = FileIo.WriteRescue(b, Environment.CurrentDirectory);
        }
        if (!probe) ConsoleHost.Closing = Rescue;

        try
        {
            if (probe) Probe.Run(host);
            else new Editor(
                host, buffer!, theme, openingMessage, cli.StartLine, lineNumbers, tabWidth,
                configProblem is null ? MessageKind.Info : MessageKind.Error,
                config.AutoIndent, config.TabsToSpaces).Run();
            return 0;
        }
        catch (ConsoleLostException ex)
        {
            try { Rescue(); }
            catch (Exception saveEx) { Console.Error.WriteLine($"nib: rescue copy failed: {saveEx.Message}"); }
            Console.Error.WriteLine($"nib: {ex.Message}"
                + (rescuedTo is null ? "" : $" Unsaved text written to {rescuedTo}"));
            return 1;
        }
        finally
        {
            // Primary restore path; ConsoleHost also hooks ProcessExit,
            // UnhandledException and the console control handler.
            host.Dispose();
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("nib — a console text editor");
        Console.WriteLine();
        Console.WriteLine("usage: nib [options] [+LINE] [file]");
        Console.WriteLine();
        Console.WriteLine("  --theme <id>   dark-plus | light-plus | monokai | solarized-dark | high-contrast");
        Console.WriteLine("  -l, --line-numbers, --no-line-numbers");
        Console.WriteLine("                 show the line-number gutter (Alt+N toggles it)");
        Console.WriteLine("  --tab-width <n>");
        Console.WriteLine($"                 tab stop every n columns, {Config.MinTabWidth}-{Config.MaxTabWidth} (default {TabStops.DefaultTabWidth})");
        Console.WriteLine("  --mouse, --no-mouse");
        Console.WriteLine("                 capture the mouse (default on; --no-mouse gives the");
        Console.WriteLine("                 terminal its own drag-select and copy)");
        Console.WriteLine("  --no-config    ignore config.toml");
        Console.WriteLine("  --             end of options, for a file name that starts with -");
        Console.WriteLine("  --probe        run the phase-1 terminal probe");
        Console.WriteLine("  --soak [dir] [passes]");
        Console.WriteLine("                 tokenizer soak test; not part of the editor");
        Console.WriteLine("  -h, --help");
        Console.WriteLine("  -v, --version");
        Console.WriteLine();
        Console.WriteLine("A file that does not exist opens as a new, empty buffer under that name.");
        Console.WriteLine("A bad option or value prints the problem and exits with code 2.");
        Console.WriteLine();
        Console.WriteLine($"config: {Config.DefaultPath}");
        Console.WriteLine("        [editor] theme, tab_width, mouse, line_numbers, auto_indent,");
        Console.WriteLine("        tabs_to_spaces.");
        Console.WriteLine("        Optional; a flag above beats it. nib never writes this file.");
        Console.WriteLine();
        Console.WriteLine("keys: arrows / Home / End / PgUp / PgDn move; Ctrl+arrows by word;");
        Console.WriteLine("      Shift+move selects; Esc clears the selection; Ctrl+A select all;");
        Console.WriteLine("      Ctrl+C/X/V copy/cut/paste; Ctrl+K/U cut/paste line; Ctrl+Z/Y undo/redo;");
        Console.WriteLine("      Ctrl+S save; Ctrl+O save as; Ctrl+Q quit; Ctrl+X cut, or quit with no selection;");
        Console.WriteLine("      Ctrl+G go to line; Ctrl+H full keymap;");
        Console.WriteLine("      Ctrl+F find (Enter for the next match, Esc to finish),");
        Console.WriteLine("      F3 / Shift+F3 next / previous, Ctrl+R replace;");
        Console.WriteLine("      Ctrl+R with a selection replaces only inside it;");
        Console.WriteLine("      Alt+C case, Alt+W whole word, both inside the search prompt;");
        Console.WriteLine("      Ctrl+W line / word / character count, for the selection or the file;");
        Console.WriteLine("      Alt+T cycle theme; Alt+N toggle line numbers.");
    }

    private static void PrintVersion()
    {
        Console.WriteLine($"nib {Version}");
    }

    /// <summary>
    /// The assembly's informational version, which is what &lt;Version&gt; in the
    /// csproj (and <c>-p:Version=</c> on the release publish) actually stamps.
    /// AssemblyVersion is truncated to four numeric parts, so it cannot carry a
    /// prerelease suffix; the informational one can, and the SDK appends
    /// <c>+&lt;commit-sha&gt;</c> to it when SourceLink is active — trim that, the
    /// zip's VERSION.txt records the commit.
    /// </summary>
    internal static string Version
    {
        get
        {
            string? v = typeof(Program).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (string.IsNullOrEmpty(v)) return "0.0.0";
            int plus = v.IndexOf('+', StringComparison.Ordinal);
            return plus < 0 ? v : v[..plus];
        }
    }
}
