using System.Runtime.InteropServices;
using System.Text;

namespace PasswordGenerator.App.Services;

public sealed record InfoRow(string Name, string Value);

/// <summary>One line of a simple document: "# heading", "## heading", "- bullet" or plain text.</summary>
public sealed record DocLine(string Text, bool IsH1, bool IsH2, bool IsBullet)
{
    public static IReadOnlyList<DocLine> Parse(string markdown)
    {
        var lines = new List<DocLine>();
        foreach (var raw in markdown.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var clean = line.Replace("**", "").Replace("`", "");
            if (line.StartsWith("## ")) lines.Add(new DocLine(clean[3..], false, true, false));
            else if (line.StartsWith("# ")) lines.Add(new DocLine(clean[2..], true, false, false));
            else if (line.StartsWith("- ")) lines.Add(new DocLine(clean[2..], false, false, true));
            else lines.Add(new DocLine(clean, false, false, false));
        }
        return lines;
    }
}

public static class InfoContent
{
    public static IReadOnlyList<InfoRow> BuildRows()
    {
        string Or(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
        return new[]
        {
            new InfoRow("Version", BuildInfo.VersionText),
            new InfoRow("Channel", BuildInfo.Channel),
            new InfoRow("Release tag", Or(BuildInfo.ReleaseTag, "none (local build)")),
            new InfoRow("Built (UTC)", Or(BuildInfo.BuildTimeUtc, "not recorded")),
            new InfoRow("Commit", Or(BuildInfo.SourceCommit, "not recorded")),
            new InfoRow("Pull request", string.IsNullOrWhiteSpace(BuildInfo.SourcePr) ? "none (built from main)" : "#" + BuildInfo.SourcePr),
            new InfoRow("Install type", BuildInfo.InstallKind),
            new InfoRow("Program file", BuildInfo.ProgramPath),
            new InfoRow("Settings file", AppState.SettingsPath),
            new InfoRow("Design", DesignInfo.Find(AppState.Settings.Design).Name),
            new InfoRow("System", RuntimeInformation.OSDescription + " · " + RuntimeInformation.OSArchitecture),
            new InfoRow("Runtime", RuntimeInformation.FrameworkDescription),
        };
    }

    public static string AsText(IEnumerable<InfoRow> rows)
    {
        var sb = new StringBuilder("Password Generator\n");
        foreach (var r in rows) sb.Append(r.Name).Append(": ").Append(r.Value).Append('\n');
        return sb.ToString();
    }

    // The lines that differ between Windows and macOS; everything else is the same text on both.
    private static string StoreLine => PlatformText.Mac
        ? "encrypted with a random key that is kept in your login keychain, so only your account on this Mac can read it"
        : "encrypted by Windows (DPAPI) for your sign-in, so only your Windows account on this PC can read it";

    private static string TypingLines => PlatformText.Mac
        ? """
          - The typing works like KeePassXC auto-type: the app switches to the window you used last and sends the characters as keyboard input.
          - macOS allows that only after you have switched Password Generator on under Privacy & Security, Accessibility. Until then nothing is typed, and the window shows a button that opens that setting.
          """
        : "- The typing uses the same Windows mechanism as KeePass auto-type: the app switches to the window you used last and sends the characters as keyboard input.";

    private static string TypingLimit => PlatformText.Mac
        ? "- Copy marks the password as a password, so clipboard managers leave it out, and keeps it on this Mac: it is not sent to your other Apple devices."
        : "- A window that runs as administrator does not accept typing from a normal program.";

    private static string InstallLine => PlatformText.Mac
        ? "- The app is replaced by the one in the downloaded disk image (.dmg). The replaced app is removed at the next start."
        : "- The portable file replaces itself; the installed version runs the set-up program silently.";

    private static string PublishedAs => PlatformText.Mac
        ? "published as one app for Apple silicon and Intel Macs, with .NET inside"
        : "published as one self-contained file";

    public static string UnderTheHood => $"""
        # Under the hood
        ## How a password is made
        - Random numbers come from the operating system's cryptographic generator, not from a simple formula.
        - Every password that fits your choices (length, elements, minimum of each) is equally likely.
        - The strength figure is log2 of the number of different passwords your choices allow, shown in bits. Asking for many of one element lowers it.
        ## What is stored
        - Your choices (elements, minimums, length, design, update options) and the size and place of the windows are saved in the settings file.
        - Generated passwords are never written to disk. Copy puts the password on the clipboard only.
        - The one exception is the current password you paste into the Change a password window. It is stored in the file current.bin next to the settings, {StoreLine}. Forget it deletes the file.
        - No password is ever sent anywhere.
        ## Typing into another window
        {TypingLines}
        - It stops if a different window comes to the front or you press Esc, so a password is not typed into the wrong place.
        - The delay between characters is the pause after every character; the delay between tabs is the pause after every Tab or Enter, which gives a form time to move to its next box.
        - Typing changes nothing in the app: the current password stays until you change it yourself, and the new password stays until you press New or Regenerate.
        {TypingLimit}
        ## Updates
        - At every start the app asks GitHub Releases whether a newer version exists, and the Update or downgrade window reads the list of releases. That is its only network use. "What's changed" opens a release's page on GitHub in your browser.
        - A download is checked against its SHA-256 before it is installed.
        {InstallLine}
        - Updating and downgrading share one window: the current version on top, newer versions first, older versions below. Behind its one button they stay two separate pipelines.
        - A downgrade saves a copy of the settings file in the backups folder next to the settings, then pauses updates until you press Resume updates. The stored current password is not copied.
        ## Built with
        - C# on .NET 10 with the Avalonia UI toolkit, {PublishedAs}.
        - Fonts: Inter for text and JetBrains Mono for the password (both under the SIL Open Font License).
        - Source code: https://github.com/krishnabhunia/password_generator
        """;
}
