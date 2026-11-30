using Nib;
using Nib.Model;
using Xunit;

namespace Nib.Tests;

/// <summary>
/// The command line. Until config.toml there was nothing to layer under it, so the
/// arg loop had never been tested at all; the interesting property now is that an
/// unpassed flag comes back null rather than defaulted, because that is the only
/// thing distinguishing "the user asked for the default" from "the user said
/// nothing", and the second is the case where the config file gets to speak.
/// </summary>
public class StartupArgsTests
{
    [Fact]
    public void An_absent_flag_is_null_not_its_default()
    {
        ParsedArgs args = CommandLine.Parse(new[] { "file.conf" });

        Assert.Null(args.Theme);
        Assert.Null(args.TabWidth);
        Assert.Null(args.Mouse);
        Assert.Null(args.LineNumbers);
    }

    [Fact]
    public void The_flags_that_existed_before_config_still_parse()
    {
        ParsedArgs args = CommandLine.Parse(new[] { "--theme", "monokai", "-l", "+42", "notes.md" });

        Assert.Equal("monokai", args.Theme);
        Assert.True(args.LineNumbers);
        Assert.Equal(42, args.StartLine);
        Assert.Equal("notes.md", args.File);
    }

    [Fact]
    public void Plus_line_is_not_mistaken_for_the_filename()
    {
        ParsedArgs args = CommandLine.Parse(new[] { "+7", "app.yaml" });

        Assert.Equal(7, args.StartLine);
        Assert.Equal("app.yaml", args.File);
        Assert.Equal(new[] { "app.yaml" }, args.Positional);
    }

    [Fact]
    public void The_new_settings_flags_parse_in_both_directions()
    {
        Assert.False(CommandLine.Parse(new[] { "--no-mouse" }).Mouse);
        Assert.True(CommandLine.Parse(new[] { "--mouse" }).Mouse);
        Assert.False(CommandLine.Parse(new[] { "--no-line-numbers" }).LineNumbers);
        Assert.Equal(4, CommandLine.Parse(new[] { "--tab-width", "4" }).TabWidth);
        Assert.True(CommandLine.Parse(new[] { "--no-config" }).NoConfig);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("99")]
    [InlineData("four")]
    public void A_bad_tab_width_is_a_problem_not_a_silent_default(string value)
    {
        // Null rather than clamped, and reported: Main refuses to open on it.
        ParsedArgs args = CommandLine.Parse(new[] { "--tab-width", value });
        Assert.Null(args.TabWidth);
        Assert.Single(args.Problems);
    }

    [Fact]
    public void Tab_width_does_not_swallow_the_file_name()
    {
        // Before, this used "a.conf" as the value and opened an empty unnamed buffer.
        ParsedArgs args = CommandLine.Parse(new[] { "--tab-width", "a.conf" });
        Assert.Equal("a.conf", args.File);
        Assert.Contains(args.Problems, p => p.Contains("--tab-width needs a number", StringComparison.Ordinal));
    }

    [Fact]
    public void Tab_width_at_the_end_is_a_problem()
    {
        Assert.Single(CommandLine.Parse(new[] { "--tab-width" }).Problems);
    }

    private static readonly string[] Themes = ["dark-plus", "monokai"];

    [Fact]
    public void An_unknown_theme_is_a_problem_that_lists_the_real_ones()
    {
        ParsedArgs args = CommandLine.Parse(new[] { "--theme", "nope", "a.conf" }, Themes);
        Assert.Null(args.Theme);
        Assert.Equal("a.conf", args.File);
        string problem = Assert.Single(args.Problems);
        Assert.Contains("nope", problem, StringComparison.Ordinal);
        Assert.Contains("monokai", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_known_theme_parses_when_the_list_is_given()
    {
        ParsedArgs args = CommandLine.Parse(new[] { "--theme", "monokai" }, Themes);
        Assert.Equal("monokai", args.Theme);
        Assert.Empty(args.Problems);
    }

    [Fact]
    public void Theme_with_no_name_is_a_problem()
    {
        Assert.Single(CommandLine.Parse(new[] { "--theme" }, Themes).Problems);
    }

    [Theory]
    [InlineData("--lnie-numbers")]
    [InlineData("-x")]
    public void An_unknown_option_is_a_problem(string flag)
    {
        string problem = Assert.Single(CommandLine.Parse(new[] { flag, "a.conf" }).Problems);
        Assert.Contains(flag, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_file_is_a_problem()
    {
        ParsedArgs args = CommandLine.Parse(new[] { "a.conf", "b.conf" });
        Assert.Equal("a.conf", args.File);
        string problem = Assert.Single(args.Problems);
        Assert.Contains("b.conf", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Double_dash_lets_a_file_name_start_with_a_dash()
    {
        ParsedArgs args = CommandLine.Parse(new[] { "-l", "--", "-notes.md" });
        Assert.True(args.LineNumbers);
        Assert.Equal("-notes.md", args.File);
        Assert.Empty(args.Problems);
    }

    [Fact]
    public void A_clean_command_line_has_no_problems()
    {
        Assert.Empty(CommandLine.Parse(new[] { "--theme", "monokai", "-l", "--tab-width", "4", "+3", "x.yaml" }, Themes).Problems);
    }

    [Fact]
    public void Soak_keeps_its_positional_directory_and_pass_count()
    {
        ParsedArgs args = CommandLine.Parse(new[] { "--soak", "fixtures", "20" });

        Assert.True(args.Soak);
        Assert.Equal(new[] { "fixtures", "20" }, args.Positional);
    }

    [Fact]
    public void Soak_with_a_third_positional_is_a_problem()
    {
        Assert.Single(CommandLine.Parse(new[] { "--soak", "fixtures", "20", "extra" }).Problems);
    }

    [Fact]
    public void Help_and_version_are_flags_now_rather_than_early_returns()
    {
        Assert.True(CommandLine.Parse(new[] { "--help" }).Help);
        Assert.True(CommandLine.Parse(new[] { "-v" }).Version);
    }

    [Fact]
    public void Command_line_beats_config_beats_default()
    {
        // The merge Main performs, spelled out: it is three ?? operators and the
        // whole point of the nullable fields, so it is worth pinning somewhere.
        var config = new Config { TabWidth = 4, Mouse = false, LineNumbers = true };

        ParsedArgs bare = CommandLine.Parse(Array.Empty<string>());
        Assert.Equal(4, bare.TabWidth ?? config.TabWidth);
        Assert.False(bare.Mouse ?? config.Mouse);

        ParsedArgs flagged = CommandLine.Parse(new[] { "--tab-width", "2", "--mouse" });
        Assert.Equal(2, flagged.TabWidth ?? config.TabWidth);
        Assert.True(flagged.Mouse ?? config.Mouse);

        Assert.Equal(TabStops.DefaultTabWidth, bare.TabWidth ?? Config.Default.TabWidth);
    }
}
