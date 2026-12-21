using System.IO.Compression;
using System.Diagnostics;
using System.Text;
using MrgbbnCoopSetup;

internal static class Program
{
    private static int passed, failed, skipped;

    private static int Main(string[] args)
    {
        Run("Installs verified payloads and preserves game, saves, config and unrelated mods", Success);
        Run("Reinstallation preserves installed contents", Idempotent);
        Run("Unrecognized loader proxy is rejected without changes", UnknownProxy);
        Run("Conflicting existing loader file is rejected without changes", ConflictingLoader);
        Run("Running game is rejected before filesystem changes", RunningGame);
        Run("Missing game marker is rejected without changes", MissingMarker);
        Run("Missing payload is rejected without changes", MissingPayload);
        Run("Corrupt archive is rejected without changes", CorruptArchive);
        foreach (var name in new[] { "../outside.txt", "MelonLoader/../../outside.txt", "/absolute.txt", "C:/outside.txt", "MelonLoader/evil.txt:stream" })
        {
            var entry = name;
            Run("Unsafe archive path is rejected: " + entry, () => UnsafeArchive(entry));
        }
        Run("Case-colliding archive entries are rejected without changes", CaseCollision);
        Run("Archive file and directory prefix collision is rejected without changes", PrefixCollision);
        Run("Unrecognized archive root entry is rejected without changes", UnrecognizedRoot);
        Run("Alternate SR2MP assembly filename is rejected without changes", () => DuplicateAssembly("SR2MP.dll", "OldMultiplayer.dll"));
        Run("Alternate Starlight assembly filename is rejected without changes", () => DuplicateAssembly("Starlight.dll", "OtherStarlight.dll"));
        Run("Failure after a new file is written rolls back installed contents", () => Rollback(1, false));
        Run("Failure after replacing the mod restores its previous bytes", () => Rollback(0, true));
        Run("Game start during install triggers rollback", GameStartsDuringInstall);
        Run("Rollback preserves a file changed by another writer", ConcurrentChange);
        Run("Existing alternate loader is rejected without changes", AlternateLoader);
        Run("Reparse destination is rejected without touching its target", ReparseDestination);
        if (args.Length == 2 && args[0] == "--official-loader")
            Run("Official loader archive installs intact into a disposable fixture", () => OfficialLoader(args[1]));
        else if (args.Length != 0)
        {
            Console.Error.WriteLine("Optional usage: --official-loader <path-to-MelonLoader.x64.zip>");
            return 2;
        }
        Console.WriteLine($"{passed} passed; {failed} failed; {skipped} skipped.");
        return failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try { test(); ++passed; Console.WriteLine("PASS " + name); }
        catch (Skipped ex) { ++skipped; Console.WriteLine("SKIP " + name + ": " + ex.Message); }
        catch (Exception ex) { ++failed; Console.WriteLine("FAIL " + name + ": " + ex); }
    }

    private static void Success()
    {
        using var f = new Fixture();
        f.Install();
        Equal(f.Proxy, File.ReadAllBytes(Path.Combine(f.Game, "version.dll")), "loader proxy bytes");
        Equal(File.ReadAllBytes(f.Mod), File.ReadAllBytes(Path.Combine(f.Game, "Mods/SR2MP.dll")), "mod bytes");
        Equal(File.ReadAllBytes(f.Starlight), File.ReadAllBytes(Path.Combine(f.Game, "Mods/Starlight.dll")), "dependency bytes");
        f.AssertSentinels();
        Assert(Directory.Exists(Path.Combine(f.Game, "MrgbbnCoop-Setup")), "installation metadata missing");
    }

    private static void Idempotent()
    {
        using var f = new Fixture();
        f.Install();
        var before = Snapshot(f.Game, true);
        f.Install();
        Equal(before, Snapshot(f.Game, true), "contents after reinstall");
        f.AssertSentinels();
    }

    private static void UnknownProxy()
    {
        using var f = new Fixture();
        File.WriteAllText(Path.Combine(f.Game, "version.dll"), "unknown proxy");
        RejectUnchanged(f, f.Install);
    }

    private static void ConflictingLoader()
    {
        using var f = new Fixture();
        f.Install();
        File.WriteAllText(Path.Combine(f.Game, "MelonLoader/net6/MelonLoader.dll"), "conflicting loader");
        RejectUnchanged(f, f.Install);
    }

    private static void RunningGame()
    {
        using var f = new Fixture();
        RejectUnchanged(f, () => f.Install(() => true));
    }

    private static void MissingMarker()
    {
        using var f = new Fixture();
        File.Delete(Path.Combine(f.Game, "SlimeRancher2_Data/globalgamemanagers"));
        RejectUnchanged(f, f.Install);
    }

    private static void MissingPayload()
    {
        using var f = new Fixture();
        File.Delete(f.Starlight);
        RejectUnchanged(f, f.Install);
    }

    private static void CorruptArchive()
    {
        using var f = new Fixture();
        File.WriteAllText(f.Zip, "not a zip file");
        RejectUnchanged(f, f.Install);
    }

    private static void UnsafeArchive(string entry)
    {
        using var f = new Fixture();
        f.CreateArchive(entry);
        RejectUnchanged(f, f.Install);
        Assert(!File.Exists(Path.Combine(f.Root, "outside.txt")), "archive escaped destination");
    }

    private static void CaseCollision()
    {
        using var f = new Fixture();
        f.CreateArchive("MelonLoader/README.txt", "MelonLoader/readme.txt");
        RejectUnchanged(f, f.Install);
    }

    private static void UnrecognizedRoot()
    {
        using var f = new Fixture();
        f.CreateArchive("unexpected.dll");
        RejectUnchanged(f, f.Install);
    }

    private static void PrefixCollision()
    {
        using var f = new Fixture();
        f.CreateArchive("MelonLoader/blocked", "MelonLoader/blocked/child.txt");
        RejectUnchanged(f, f.Install);
    }

    private static void OfficialLoader(string archivePath)
    {
        using var f = new Fixture();
        File.Copy(archivePath, f.Zip, true);
        f.Install();
        using var archive = ZipFile.OpenRead(f.Zip);
        foreach (var entry in archive.Entries.Where(entry => !entry.FullName.EndsWith('/')))
        {
            using var source = entry.Open();
            using var data = new MemoryStream();
            source.CopyTo(data);
            Equal(data.ToArray(), File.ReadAllBytes(Path.Combine(f.Game, entry.FullName)), "official loader file differs: " + entry.FullName);
        }
        f.AssertSentinels();
    }

    private static void DuplicateAssembly(string sourceName, string destinationName)
    {
        using var f = new Fixture();
        File.Copy(Path.Combine(AppContext.BaseDirectory, "fixtures", sourceName), Path.Combine(f.Game, "Mods", destinationName));
        RejectUnchanged(f, f.Install);
    }

    private static void Rollback(int failAfterWrite, bool replaceExisting)
    {
        using var f = new Fixture();
        var existing = Path.Combine(f.Game, "Mods/SR2MP.dll");
        if (replaceExisting)
            File.WriteAllBytes(existing, File.ReadAllBytes(f.Mod).Concat(new byte[] { 11, 22, 33 }).ToArray());
        var before = Snapshot(f.Game, true);
        bool injected = false;
        ExpectFailure(() => f.Install(() => false, (path, count) =>
        {
            if ((failAfterWrite > 0 && count >= failAfterWrite) ||
                (replaceExisting && Path.GetFileName(path).Equals("SR2MP.dll", StringComparison.OrdinalIgnoreCase)))
            {
                injected = true;
                throw new IOException("Deliberately injected fixture failure after a write.");
            }
        }));
        Assert(injected, "test fault did not reach actual file-write boundary");
        Equal(before, Snapshot(f.Game, true), "installed file bytes after rollback");
        f.AssertSentinels();
    }

    private static void AlternateLoader()
    {
        using var f = new Fixture();
        Directory.CreateDirectory(Path.Combine(f.Game, "BepInEx"));
        RejectUnchanged(f, f.Install);
    }

    private static void GameStartsDuringInstall()
    {
        using var f = new Fixture();
        var before = Snapshot(f.Game, true);
        bool running = false;
        ExpectFailure(() => f.Install(() => running, (_, _) => running = true));
        Assert(running, "test did not reach a file write");
        Equal(before, Snapshot(f.Game, true), "contents after game-start rollback");
        f.AssertSentinels();
    }

    private static void ConcurrentChange()
    {
        using var f = new Fixture();
        var existing = Path.Combine(f.Game, "Mods/SR2MP.dll");
        var original = File.ReadAllBytes(f.Mod).Concat(new byte[] { 91 }).ToArray();
        File.WriteAllBytes(existing, original);
        var external = Encoding.UTF8.GetBytes("written by a different writer after setup replacement");
        bool injected = false;
        ExpectFailure(() => f.Install(() => false, (path, _) =>
        {
            if (Path.GetFileName(path).Equals("SR2MP.dll", StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllBytes(existing, external);
                injected = true;
                throw new IOException("Deliberately simulating an external writer.");
            }
        }));
        Assert(injected, "test did not reach mod replacement");
        Equal(external, File.ReadAllBytes(existing), "rollback overwrote external changes");
        var backups = Directory.EnumerateFiles(Path.Combine(f.Game, "MrgbbnCoop-Setup"), "SR2MP.dll", SearchOption.AllDirectories);
        Assert(backups.Any(path => File.ReadAllBytes(path).SequenceEqual(original)), "original backup is not available for manual recovery");
        f.AssertSentinels();
    }

    private static void ReparseDestination()
    {
        using var f = new Fixture();
        var target = Path.Combine(f.Root, "outside-mods");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "sentinel.txt"), "outside untouched");
        var link = Path.Combine(f.Game, "MelonLoader");
        try { Directory.CreateSymbolicLink(link, target); }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is PlatformNotSupportedException)
        {
            // NTFS directory junctions do not need the symbolic-link privilege.
            if (!TryCreateJunction(link, target))
                throw new Skipped("OS does not permit a fixture symbolic link or junction: " + ex.GetType().Name);
        }
        try
        {
            ExpectFailure(f.Install);
            Assert(File.ReadAllText(Path.Combine(target, "sentinel.txt")) == "outside untouched", "linked target changed");
            Assert(Directory.EnumerateFiles(target).Count() == 1, "files were written through link");
            Assert(!File.Exists(Path.Combine(f.Game, "version.dll")), "proxy written despite reparse guard");
        }
        finally { Directory.Delete(link); }
    }

    private static bool TryCreateJunction(string path, string target)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32/WindowsPowerShell/v1.0/powershell.exe");
        var script = "$ErrorActionPreference='Stop'; New-Item -ItemType Junction -Path '" + path.Replace("'", "''") + "' -Target '" + target.Replace("'", "''") + "' | Out-Null";
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-EncodedCommand");
        start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        try
        {
            using var process = Process.Start(start);
            if (!process.WaitForExit(10000)) { process.Kill(true); return false; }
            return process.ExitCode == 0 && Directory.Exists(path);
        }
        catch (Exception) { return false; }
    }

    private static void RejectUnchanged(Fixture fixture, Action action)
    {
        var before = Snapshot(fixture.Game);
        ExpectFailure(action);
        Equal(before, Snapshot(fixture.Game), "rejected install changed destination");
        fixture.AssertSentinels();
    }

    private static void ExpectFailure(Action action)
    {
        bool failed = false;
        try { action(); } catch { failed = true; }
        Assert(failed, "expected rejection or injected failure");
    }

    private static string Snapshot(string path, bool ignoreMetadata = false)
    {
        return string.Join("\n", Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
            .Select(file => new { Name = Path.GetRelativePath(path, file).Replace('\\', '/'), Bytes = File.ReadAllBytes(file) })
            .Where(item => !ignoreMetadata || !item.Name.StartsWith("MrgbbnCoop-Setup/", StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Name, StringComparer.Ordinal)
            .Select(item => item.Name + ":" + Convert.ToBase64String(item.Bytes)));
    }

    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Equal(byte[] expected, byte[] actual, string message) => Assert(expected.SequenceEqual(actual), message);
    private static void Equal(string expected, string actual, string message) => Assert(expected == actual, message);
    private sealed class Skipped(string message) : Exception(message);

    private sealed class Fixture : IDisposable
    {
        public readonly string Root, Game, Zip, Mod, Starlight;
        public readonly byte[] Proxy = Encoding.UTF8.GetBytes("verified synthetic loader proxy");
        private readonly Dictionary<string, byte[]> sentinels = new();
        public Fixture()
        {
            Root = Path.Combine(Path.GetTempPath(), "MrgbbnSetupTests", Guid.NewGuid().ToString("N"));
            Game = Path.Combine(Root, "Steam library with spaces", "Slime Rancher 2");
            Directory.CreateDirectory(Game);
            Sentinel("SlimeRancher2.exe", "game executable fixture");
            Sentinel("GameAssembly.dll", "game assembly fixture");
            Sentinel("SlimeRancher2_Data/globalgamemanagers", "game data fixture");
            Sentinel("UserData/existing-config.json", "{\"untouched\":true}");
            Sentinel("saves/precious.sav", "saved world sentinel");
            Sentinel("Mods/Unrelated.dll", "unrelated opaque mod file");
            Zip = Path.Combine(Root, "loader.zip");
            Mod = Path.Combine(Root, "payload/SR2MP.dll");
            Starlight = Path.Combine(Root, "payload/Starlight.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(Mod));
            File.Copy(Path.Combine(AppContext.BaseDirectory, "fixtures/SR2MP.dll"), Mod);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "fixtures/Starlight.dll"), Starlight);
            CreateArchive();
        }
        public void CreateArchive(params string[] extraEntries)
        {
            using var archive = new ZipArchive(File.Create(Zip), ZipArchiveMode.Create);
            Entry(archive, "version.dll", Proxy);
            Entry(archive, "MelonLoader/net6/MelonLoader.dll", Encoding.UTF8.GetBytes("verified synthetic managed loader"));
            Entry(archive, "MelonLoader/net6/MelonLoader.NativeHost.dll", Encoding.UTF8.GetBytes("verified synthetic native host"));
            Entry(archive, "MelonLoader/Documentation/LICENSE.md", Encoding.UTF8.GetBytes("license fixture"));
            foreach (var entry in extraEntries) Entry(archive, entry, Encoding.UTF8.GetBytes("must not escape"));
        }
        private static void Entry(ZipArchive zip, string name, byte[] bytes)
        { using var stream = zip.CreateEntry(name).Open(); stream.Write(bytes); }
        private void Sentinel(string relative, string data)
        {
            var path = Path.Combine(Game, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var bytes = Encoding.UTF8.GetBytes(data);
            File.WriteAllBytes(path, bytes);
            sentinels[relative] = bytes;
        }
        public void AssertSentinels()
        {
            foreach (var item in sentinels)
            {
                if (item.Key == "SlimeRancher2_Data/globalgamemanagers" && !File.Exists(Path.Combine(Game, item.Key))) continue;
                Equal(item.Value, File.ReadAllBytes(Path.Combine(Game, item.Key)), "sentinel changed: " + item.Key);
            }
        }
        public void Install() => Install(() => false);
        public void Install(Func<bool> running, Action<string, int> afterWrite = null)
            => InstallerCore.Install(Game, Zip, Starlight, Mod, _ => { }, running, afterWrite);
        public void Dispose()
        {
            var full = Path.GetFullPath(Root);
            var allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MrgbbnSetupTests")) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) throw new Exception("Unexpected fixture cleanup path.");
            if (Directory.Exists(full)) Directory.Delete(full, true);
        }
    }
}
