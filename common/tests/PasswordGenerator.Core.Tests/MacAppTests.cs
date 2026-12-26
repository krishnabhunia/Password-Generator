using System.Security.Cryptography;
using System.Text;
using PasswordGenerator.Core;
using Xunit;

namespace PasswordGenerator.Core.Tests;

public class MacAppBundleTests
{
    private const string App = "/Applications/Password Generator.app";

    [Theory]
    [InlineData("/Applications/Password Generator.app/Contents/MacOS/PasswordGenerator", "/Applications/Password Generator.app")]
    [InlineData("/Users/k/Apps/PG.app/Contents/MacOS/PasswordGenerator", "/Users/k/Apps/PG.app")]
    [InlineData("/Password Generator.app/Contents/MacOS/PasswordGenerator", "/Password Generator.app")]
    public void Finds_the_app_folder_of_a_program_file(string executable, string bundle) =>
        Assert.Equal(bundle, MacAppBundle.FromExecutable(executable));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/usr/local/bin/PasswordGenerator")]
    [InlineData("/Users/k/out/PasswordGenerator")]
    [InlineData("/Applications/Password Generator.app/Contents/Resources/PasswordGenerator")]
    [InlineData("/Applications/Folder/Contents/MacOS/PasswordGenerator")]
    [InlineData("/Applications/.app/Contents/MacOS/PasswordGenerator")]
    public void A_program_file_outside_an_app_has_no_app_folder(string? executable) =>
        Assert.Null(MacAppBundle.FromExecutable(executable));

    [Fact]
    public void The_program_file_and_the_folder_come_from_the_app_folder()
    {
        Assert.Equal(App + "/Contents/MacOS/PasswordGenerator", MacAppBundle.ExecutableIn(App));
        Assert.Equal(App, MacAppBundle.FromExecutable(MacAppBundle.ExecutableIn(App)));
        Assert.Equal("/Applications", MacAppBundle.FolderOf(App));
        Assert.Equal("/", MacAppBundle.FolderOf("/Password Generator.app"));
    }

    [Fact]
    public void The_new_and_the_replaced_version_are_hidden_next_to_the_app()
    {
        Assert.Equal("/Applications/.Password Generator.app.new", MacAppBundle.StagedPath(App));
        Assert.Equal("/Applications/.Password Generator.app.old", MacAppBundle.PreviousPath(App));
        Assert.Equal("/.Password Generator.app.old", MacAppBundle.PreviousPath("/Password Generator.app"));
        Assert.Equal(MacAppBundle.FolderOf(App), MacAppBundle.FolderOf(MacAppBundle.StagedPath(App)));
    }

    [Fact]
    public void An_app_in_a_folder_it_may_change_can_replace_itself()
    {
        var asked = new List<string>();
        Assert.Null(MacAppBundle.WhyNotReplaceable(App, folder => { asked.Add(folder); return true; }));
        Assert.Equal(new[] { "/Applications" }, asked);
    }

    [Fact]
    public void Says_why_a_copy_cannot_replace_itself()
    {
        Assert.Contains("does not run from the Password Generator app", MacAppBundle.WhyNotReplaceable(null, _ => true));
        var moved = "/private/var/folders/ab/T/AppTranslocation/1234/d/Password Generator.app";
        Assert.True(MacAppBundle.IsTranslocated(moved));
        Assert.Contains("temporary place", MacAppBundle.WhyNotReplaceable(moved, _ => true));
        Assert.Contains("disk image", MacAppBundle.WhyNotReplaceable("/Volumes/Password Generator/Password Generator.app", _ => false));
        // An external disk the user may write to is as good as Applications.
        Assert.Null(MacAppBundle.WhyNotReplaceable("/Volumes/Work/Password Generator.app", _ => true));
        var locked = MacAppBundle.WhyNotReplaceable(App, _ => false);
        Assert.Contains("/Applications", locked);
        Assert.Contains("by hand", locked);
    }
}

public class FolderSwapTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pwg-swap-" + Guid.NewGuid().ToString("N"));

    public FolderSwapTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { /* a temporary folder; nothing depends on it */ }
    }

    private string Make(string name, string version)
    {
        var folder = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(folder, "Contents", "MacOS"));
        File.WriteAllText(Path.Combine(folder, "Contents", "MacOS", "PasswordGenerator"), version);
        return folder;
    }

    private static string Version(string folder) => File.ReadAllText(Path.Combine(folder, "Contents", "MacOS", "PasswordGenerator"));

    [Fact]
    public void The_new_folder_takes_the_place_and_the_replaced_one_is_kept()
    {
        var current = Make("App.app", "old");
        var fresh = Make(".App.app.new", "new");
        var previous = Path.Combine(_root, ".App.app.old");

        FolderSwap.Replace(current, fresh, previous);

        Assert.Equal("new", Version(current));
        Assert.Equal("old", Version(previous));
        Assert.False(Directory.Exists(fresh));
    }

    [Fact]
    public void An_earlier_leftover_does_not_stop_the_swap()
    {
        var current = Make("App.app", "old");
        var fresh = Make(".App.app.new", "new");
        var previous = Make(".App.app.old", "older");

        FolderSwap.Replace(current, fresh, previous);

        Assert.Equal("new", Version(current));
        Assert.Equal("old", Version(previous));
    }

    [Fact]
    public void Nothing_changes_when_the_new_folder_is_missing()
    {
        var current = Make("App.app", "old");
        var previous = Path.Combine(_root, ".App.app.old");

        Assert.Throws<DirectoryNotFoundException>(() => FolderSwap.Replace(current, Path.Combine(_root, "missing"), previous));

        Assert.Equal("old", Version(current));
        Assert.False(Directory.Exists(previous));
    }

    [Fact]
    public void Nothing_changes_when_the_app_is_missing()
    {
        var fresh = Make(".App.app.new", "new");
        Assert.Throws<DirectoryNotFoundException>(() =>
            FolderSwap.Replace(Path.Combine(_root, "App.app"), fresh, Path.Combine(_root, ".App.app.old")));
        Assert.Equal("new", Version(fresh));
    }

    [Fact]
    public void Leftovers_are_removed_and_missing_ones_are_fine()
    {
        var previous = Make(".App.app.old", "old");
        Assert.True(FolderSwap.RemoveLeftovers(previous, Path.Combine(_root, ".App.app.new")));
        Assert.False(Directory.Exists(previous));
    }
}

public class KeySealTests
{
    private static readonly byte[] Secret = Encoding.UTF8.GetBytes("Old-Sample-1!é");

    [Fact]
    public void What_is_sealed_opens_with_the_same_key()
    {
        var key = KeySeal.NewKey();
        var sealedBytes = KeySeal.Seal(key, Secret);
        Assert.Equal(KeySeal.KeyBytes, key.Length);
        Assert.Equal(Secret, KeySeal.Open(key, sealedBytes));
        // The text itself is nowhere in the stored bytes.
        Assert.DoesNotContain("Old-Sample", Encoding.Latin1.GetString(sealedBytes));
    }

    [Fact]
    public void The_same_text_never_looks_the_same_twice()
    {
        var key = KeySeal.NewKey();
        Assert.NotEqual(KeySeal.Seal(key, Secret), KeySeal.Seal(key, Secret));
    }

    [Fact]
    public void Another_key_does_not_open_it()
    {
        var sealedBytes = KeySeal.Seal(KeySeal.NewKey(), Secret);
        Assert.ThrowsAny<CryptographicException>(() => KeySeal.Open(KeySeal.NewKey(), sealedBytes));
    }

    [Fact]
    public void A_changed_byte_is_noticed()
    {
        var key = KeySeal.NewKey();
        var sealedBytes = KeySeal.Seal(key, Secret);
        for (var i = 0; i < sealedBytes.Length; i++)
        {
            var changed = (byte[])sealedBytes.Clone();
            changed[i] ^= 0x01;
            Assert.ThrowsAny<CryptographicException>(() => KeySeal.Open(key, changed));
        }
        Assert.ThrowsAny<CryptographicException>(() => KeySeal.Open(key, sealedBytes.AsSpan(0, 10)));
    }

    [Fact]
    public void A_key_of_the_wrong_length_is_refused()
    {
        Assert.ThrowsAny<CryptographicException>(() => KeySeal.Seal(new byte[16], Secret));
        Assert.ThrowsAny<CryptographicException>(() => KeySeal.Open(new byte[31], new byte[40]));
    }

    [Fact]
    public void A_secret_file_works_with_a_key_protector()
    {
        var folder = Path.Combine(Path.GetTempPath(), "pwg-seal-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(folder, "current.bin");
            var key = KeySeal.NewKey();
            var file = new SecretFile(path, new FixedKeyProtector(key));
            Assert.True(file.Save("Old-Sample-1!"));
            Assert.DoesNotContain("Old-Sample", Encoding.Latin1.GetString(File.ReadAllBytes(path)));
            Assert.Equal("Old-Sample-1!", new SecretFile(path, new FixedKeyProtector(key)).Load());
            // Without the key (another Mac, another account) the file reads as nothing.
            Assert.Equal("", new SecretFile(path, new FixedKeyProtector(KeySeal.NewKey())).Load());
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class FixedKeyProtector(byte[] key) : ISecretProtector
    {
        public byte[] Protect(byte[] plain) => KeySeal.Seal(key, plain);
        public byte[] Unprotect(byte[] sealedBytes) => KeySeal.Open(key, sealedBytes);
    }
}

public class MacPackageTests
{
    private static AppVersion V(string s)
    {
        Assert.True(AppVersion.TryParse(s, out var v), s);
        return v;
    }

    private static ReleaseInfo Release(string version, params string[] files) =>
        new(V(version), "v" + version, version.Contains("-beta"), files.Select(f => new ReleaseAsset(f, "https://example.invalid/" + f)).ToList(), "");

    [Fact]
    public void Every_kind_of_copy_has_its_own_file_name()
    {
        Assert.Equal("PasswordGenerator_1.10.0_portable.exe", UpdateFeed.AssetName(V("1.10.0"), PackageKind.Portable));
        Assert.Equal("PasswordGenerator_1.10.0_setup.exe", UpdateFeed.AssetName(V("1.10.0"), PackageKind.Setup));
        Assert.Equal("PasswordGenerator_1.10.0.dmg", UpdateFeed.AssetName(V("1.10.0"), PackageKind.MacApp));
        Assert.Equal("PasswordGenerator_1.10.0-beta003.dmg", UpdateFeed.MacAssetName(V("1.10.0-beta003")));
    }

    [Fact]
    public void A_Mac_can_use_a_release_with_a_disk_image_and_a_checksum_list()
    {
        var full = Release("1.10.0", "PasswordGenerator_1.10.0.dmg", "PasswordGenerator_1.10.0_portable.exe", UpdateFeed.ChecksumsAssetName);
        Assert.Null(VersionLists.WhyBlocked(full, PackageKind.MacApp));
        Assert.Null(VersionLists.WhyBlocked(full, PackageKind.Portable));
        Assert.Contains("set-up program", VersionLists.WhyBlocked(full, PackageKind.Setup));
    }

    [Fact]
    public void Releases_made_before_the_Mac_version_are_listed_but_not_offered_on_a_Mac()
    {
        var windowsOnly = Release("1.9.0", "PasswordGenerator_1.9.0_portable.exe", "PasswordGenerator_1.9.0_setup.exe", UpdateFeed.ChecksumsAssetName);
        Assert.Contains("no Mac app", VersionLists.WhyBlocked(windowsOnly, PackageKind.MacApp));
        var unchecked_ = Release("1.10.0", "PasswordGenerator_1.10.0.dmg");
        Assert.Contains("SHA-256", VersionLists.WhyBlocked(unchecked_, PackageKind.MacApp));

        var feed = new[]
        {
            Release("1.11.0", "PasswordGenerator_1.11.0.dmg", UpdateFeed.ChecksumsAssetName),
            Release("1.10.0", "PasswordGenerator_1.10.0.dmg", UpdateFeed.ChecksumsAssetName),
            windowsOnly,
        };
        var sides = VersionLists.Sides(feed, V("1.10.0"), PackageKind.MacApp);
        Assert.True(Assert.Single(sides.Newer).CanInstall);
        Assert.False(Assert.Single(sides.Older).CanInstall);
        Assert.Equal(VersionLists.BlockedAction, VersionLists.Action(sides.Older[0]));
        Assert.Equal("Update to v1.11.0", VersionLists.Action(VersionLists.Preselect(sides)));
    }

    [Fact]
    public void The_two_Windows_copies_keep_their_old_way_of_asking()
    {
        var release = Release("1.9.0", "PasswordGenerator_1.9.0_portable.exe", UpdateFeed.ChecksumsAssetName);
        Assert.Equal(PackageKind.Setup, VersionLists.Windows(installedCopy: true));
        Assert.Equal(PackageKind.Portable, VersionLists.Windows(installedCopy: false));
        Assert.Equal(VersionLists.WhyBlocked(release, PackageKind.Setup), VersionLists.WhyBlocked(release, installedCopy: true));
        Assert.Equal(VersionLists.WhyBlocked(release, PackageKind.Portable), VersionLists.WhyBlocked(release, installedCopy: false));
    }

    [Fact]
    public void The_note_after_Copy_names_what_this_system_keeps_the_password_out_of()
    {
        Assert.Equal("Copied. Clears from the clipboard in 30 s · not sent to your other Apple devices",
            ClipboardClear.CopiedNote(30, ClipboardClear.MacPrivacyNote));
        Assert.Equal("Copied · not sent to your other Apple devices", ClipboardClear.CopiedNote(0, ClipboardClear.MacPrivacyNote));
        Assert.Equal(ClipboardClear.CopiedNote(30, true), ClipboardClear.CopiedNote(30, ClipboardClear.WindowsPrivacyNote));
        Assert.Equal(ClipboardClear.CopiedNote(10, false), ClipboardClear.CopiedNote(10, (string?)null));
    }

    [Fact]
    public void A_clipboard_that_says_nothing_more_keeps_the_Windows_words()
    {
        Assert.Equal(ClipboardClear.WindowsPrivacyNote, new ClipboardGuard(new Plain(keeps: true)).PrivacyNote);
        Assert.Null(new ClipboardGuard(new Plain(keeps: false)).PrivacyNote);
    }

    private sealed class Plain(bool keeps) : IPasswordClipboard
    {
        public bool KeepsOutOfHistory => keeps;
        public Task SetAsync(string text) => Task.CompletedTask;
        public Task<string?> GetAsync() => Task.FromResult<string?>(null);
        public Task ClearAsync() => Task.CompletedTask;
    }
}
