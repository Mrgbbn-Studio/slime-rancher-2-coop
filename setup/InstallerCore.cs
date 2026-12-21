// Copyright (C) 2026 Mrgbbn Co-op contributors. SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MrgbbnCoopSetup
{
    /// <summary>Installs verified player components without launching or modifying the game itself.</summary>
    public static class InstallerCore
    {
        private const string SetupDirectory = "MrgbbnCoop-Setup";
        private const long MaximumArchiveBytes = 160L * 1024 * 1024;
        private sealed class Change
        {
            internal string RelativePath;
            internal byte[] NewBytes;
            internal bool Existed;
            internal bool Applied;
        }

        public static void ValidateGameDirectory(string gameDir)
        {
            string root = NormalizeRoot(gameDir);
            RequirePlainPath(root);
            foreach (string required in new[] { "SlimeRancher2.exe", "GameAssembly.dll", "SlimeRancher2_Data/globalgamemanagers" })
            {
                string path = Destination(root, required);
                RequirePlainPath(path);
                if (!File.Exists(path))
                    throw new InvalidOperationException("Kein vollstaendiger Slime-Rancher-2-Spielordner: " + required + " fehlt.");
            }
        }

        public static IEnumerable<string> DiscoverGameDirectories()
        {
            var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (key != null)
                    {
                        string value = key.GetValue("SteamPath") as string;
                        if (!String.IsNullOrWhiteSpace(value)) steamRoots.Add(Path.GetFullPath(value));
                    }
                }
            }
            catch (Exception ex) { if (!(ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is ArgumentException)) throw; }
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!String.IsNullOrEmpty(programFiles)) steamRoots.Add(Path.Combine(programFiles, "Steam"));
            var libraries = new HashSet<string>(steamRoots, StringComparer.OrdinalIgnoreCase);
            foreach (string steam in steamRoots)
            {
                string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                try
                {
                    if (!File.Exists(vdf) || new FileInfo(vdf).Length > 1024 * 1024) continue;
                    foreach (Match match in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"((?:\\\\.|[^\"])*)\"", RegexOptions.IgnoreCase))
                    {
                        string path = match.Groups[1].Value.Replace(@"\\", @"\").Replace("\\\"", "\"");
                        if (Path.IsPathRooted(path)) libraries.Add(Path.GetFullPath(path));
                    }
                }
                catch (Exception ex) { if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)) throw; }
            }
            var games = new List<string>();
            foreach (string library in libraries)
            {
                string game = Path.Combine(library, "steamapps", "common", "Slime Rancher 2");
                try { ValidateGameDirectory(game); games.Add(game); }
                catch (Exception ex) { if (!(ex is IOException || ex is InvalidOperationException || ex is UnauthorizedAccessException || ex is ArgumentException)) throw; }
            }
            return games;
        }

        public static void Install(string gameDir, string loaderZip, string starlightDll, string modDll, Action<string> log)
        {
            Install(gameDir, loaderZip, starlightDll, modDll, log, IsGameRunning, null);
        }

        // Test seam is internal: tests use disposable fixture directories, never a real game.
        internal static void Install(string gameDir, string loaderZip, string starlightDll, string modDll,
            Action<string> log, Func<bool> isGameRunning, Action<string, int> afterWrite)
        {
            if (log == null) log = delegate { };
            if (isGameRunning == null) throw new ArgumentNullException("isGameRunning");
            EnsureGameClosed(isGameRunning);
            ValidateGameDirectory(gameDir);
            string root = NormalizeRoot(gameDir);
            foreach (string source in new[] { loaderZip, starlightDll, modDll })
            {
                if (String.IsNullOrWhiteSpace(source) || !File.Exists(source))
                    throw new FileNotFoundException("Eine Installationsdatei fehlt.", source);
                RequirePlainPath(Path.GetFullPath(source));
            }

            log("Installationsdateien und vorhandene Mods werden geprueft ...");
            Dictionary<string, byte[]> payload = ReadLoaderArchive(loaderZip);
            payload.Add("Mods/Starlight.dll", ReadBounded(starlightDll, 32 * 1024 * 1024));
            payload.Add("Mods/SR2MP.dll", ReadBounded(modDll, 32 * 1024 * 1024));
            RejectConflicts(root, payload);

            var changes = new List<Change>();
            foreach (KeyValuePair<string, byte[]> item in payload.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
            {
                string target = Destination(root, item.Key);
                RequirePlainPath(target);
                if (Directory.Exists(target)) throw new IOException("Eine Datei wird durch einen Ordner blockiert: " + item.Key);
                bool exists = File.Exists(target);
                if (exists && SameBytes(target, item.Value)) continue;
                changes.Add(new Change { RelativePath = item.Key, NewBytes = item.Value, Existed = exists });
            }

            string metadata = Destination(root, SetupDirectory);
            RequirePlainPath(metadata);
            string transaction = DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ") + "-" + Guid.NewGuid().ToString("N");
            string backupRoot = Destination(root, SetupDirectory + "/backups/" + transaction);
            string lockPath = Destination(root, SetupDirectory + "/install.lock");
            RequirePlainPath(backupRoot);
            RequirePlainPath(lockPath);
            EnsureGameClosed(isGameRunning);
            Directory.CreateDirectory(metadata);
            using (var installerLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                // Re-check after acquiring the lock: another installer may have finished while preparing.
                EnsureGameClosed(isGameRunning);
                RejectConflicts(root, payload);
                foreach (KeyValuePair<string, byte[]> item in payload)
                {
                    string target = Destination(root, item.Key);
                    RequirePlainPath(target);
                    bool exists = File.Exists(target);
                    Change planned = changes.FirstOrDefault(change => String.Equals(change.RelativePath, item.Key, StringComparison.OrdinalIgnoreCase));
                    if ((planned != null && exists != planned.Existed) ||
                        (planned == null && (!exists || !SameBytes(target, item.Value))))
                        throw new IOException("Die Installation wurde zwischenzeitlich veraendert. Bitte Setup neu starten.");
                }
                Directory.CreateDirectory(backupRoot);
                var journal = new StringBuilder();
                journal.AppendLine("Mrgbbn Co-op: " + transaction);
                journal.AppendLine("Originaldateien liegen unter original/. Spielstaende werden nicht bearbeitet.");
                foreach (Change change in changes)
                {
                    string target = Destination(root, change.RelativePath);
                    if (change.Existed)
                    {
                        string backup = Destination(backupRoot, "original/" + change.RelativePath);
                        RequirePlainPath(backup);
                        Directory.CreateDirectory(Path.GetDirectoryName(backup));
                        File.Copy(target, backup, false);
                    }
                    journal.Append(change.Existed ? "REPLACE " : "CREATE ").AppendLine(change.RelativePath);
                }
                File.WriteAllText(Path.Combine(backupRoot, "files.txt"), journal.ToString(), Encoding.UTF8);
                int written = 0;
                try
                {
                    foreach (Change change in changes)
                    {
                        EnsureGameClosed(isGameRunning);
                        string target = Destination(root, change.RelativePath);
                        RequirePlainPath(target);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        AtomicWrite(root, change.RelativePath, change.NewBytes, transaction);
                        change.Applied = true;
                        written++;
                        if (afterWrite != null) afterWrite(change.RelativePath, written);
                    }
                    string receipt = "Mrgbbn Co-op 0.3.9-mrgbbn.1\r\nMelonLoader 0.7.3; Starlight 4.0.4\r\n" +
                        "Installation abgeschlossen (UTC): " + DateTime.UtcNow.ToString("o") + "\r\n" +
                        "Geaenderte Dateien: " + written + "\r\n" +
                        "SR2MP SHA-256: " + Hash(payload["Mods/SR2MP.dll"]) + "\r\n";
                    AtomicWrite(backupRoot, "completed.txt", Encoding.UTF8.GetBytes(receipt), transaction);
                }
                catch (Exception installError)
                {
                    var failures = new List<Exception>();
                    foreach (Change change in changes.AsEnumerable().Reverse().Where(change => change.Applied))
                    {
                        try
                        {
                            string target = Destination(root, change.RelativePath);
                            RequirePlainPath(target);
                            if (change.Existed)
                            {
                                if (File.Exists(target) && !SameBytes(target, change.NewBytes))
                                    throw new IOException("Eine ersetzte Datei wurde inzwischen veraendert: " + change.RelativePath);
                                string backup = Destination(backupRoot, "original/" + change.RelativePath);
                                RequirePlainPath(backup);
                                AtomicWrite(root, change.RelativePath, File.ReadAllBytes(backup), transaction);
                            }
                            else if (File.Exists(target))
                            {
                                if (!SameBytes(target, change.NewBytes))
                                    throw new IOException("Eine neue Datei wurde inzwischen veraendert: " + change.RelativePath);
                                File.Delete(target); // Exact validated file created by this transaction; no recursive delete.
                            }
                        }
                        catch (Exception rollbackError) { failures.Add(rollbackError); }
                    }
                    if (failures.Count != 0)
                    {
                        failures.Insert(0, installError);
                        throw new AggregateException("Installation fehlgeschlagen. Wiederherstellung unvollstaendig; Originaldateien: " + backupRoot, failures);
                    }
                    throw new InvalidOperationException("Installation abgebrochen; vorherige Dateien wurden wiederhergestellt. Sicherung: " + backupRoot, installError);
                }
                // A failed UI log must not undo an already completed installation.
                try { log("Installiert. Sicherung: " + backupRoot); }
                catch { }
            }
        }

        private static Dictionary<string, byte[]> ReadLoaderArchive(string archivePath)
        {
            var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var entries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            using (ZipArchive archive = ZipFile.OpenRead(archivePath))
            {
                if (archive.Entries.Count > 512) throw new InvalidDataException("Zu viele Dateien im Loader-Paket.");
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string name = entry.FullName;
                    bool directory = name.EndsWith("/", StringComparison.Ordinal);
                    string relative = directory ? name.Substring(0, name.Length - 1) : name;
                    ValidateRelativePath(relative);
                    if (!entries.Add(relative)) throw new InvalidDataException("Doppelter Pfad im Loader-Paket: " + name);
                    if (!String.Equals(relative, "MelonLoader", StringComparison.Ordinal) &&
                        !relative.StartsWith("MelonLoader/", StringComparison.Ordinal) &&
                        !String.Equals(relative, "version.dll", StringComparison.Ordinal))
                        throw new InvalidDataException("Unerwarteter Pfad im Loader-Paket: " + name);
                    int mode = (entry.ExternalAttributes >> 16) & 0xF000;
                    if (mode == 0xA000 || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("Verknuepfung im Loader-Paket: " + name);
                    if (directory)
                    {
                        if (entry.Length != 0 || relative == "version.dll") throw new InvalidDataException("Ungueltiger Archivordner.");
                        continue;
                    }
                    if (relative == "MelonLoader") throw new InvalidDataException("Ungueltige Loader-Datei.");
                    total = checked(total + entry.Length);
                    if (entry.Length > 32L * 1024 * 1024 || total > MaximumArchiveBytes)
                        throw new InvalidDataException("Loader-Paket ueberschreitet die Groessenbegrenzung.");
                    using (Stream input = entry.Open())
                    using (var memory = new MemoryStream())
                    {
                        byte[] buffer = new byte[81920];
                        int count;
                        long copied = 0;
                        while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            copied += count;
                            if (copied > entry.Length) throw new InvalidDataException("Falsche Archivgroesse.");
                            memory.Write(buffer, 0, count);
                        }
                        if (copied != entry.Length) throw new InvalidDataException("Unvollstaendige Archivdatei.");
                        result.Add(relative, memory.ToArray());
                    }
                }
            }
            foreach (string required in new[] { "version.dll", "MelonLoader/net6/MelonLoader.dll", "MelonLoader/net6/MelonLoader.NativeHost.dll", "MelonLoader/Documentation/LICENSE.md" })
                if (!result.ContainsKey(required)) throw new InvalidDataException("Loader-Paket ist unvollstaendig: " + required);
            foreach (string name in result.Keys)
            {
                int slash = name.LastIndexOf('/');
                while (slash > 0)
                {
                    string parent = name.Substring(0, slash);
                    if (result.ContainsKey(parent)) throw new InvalidDataException("Archivpfad ist gleichzeitig Datei und Ordner: " + parent);
                    slash = parent.LastIndexOf('/');
                }
            }
            return result;
        }

        private static void RejectConflicts(string root, Dictionary<string, byte[]> payload)
        {
            foreach (string conflict in new[] { "BepInEx", "doorstop_config.ini", ".doorstop_version", "winhttp.dll", "dxgi.dll", "dinput8.dll", "doorstop.dll" })
            {
                string target = Destination(root, conflict);
                RequirePlainPath(target);
                if (File.Exists(target) || Directory.Exists(target))
                    throw new InvalidOperationException("Andere Loader-/Proxy-Installation gefunden: " + conflict + ". Bitte eine separate, unveraenderte Spielkopie verwenden.");
            }
            string loaderDirectory = Destination(root, "MelonLoader");
            RequirePlainPath(loaderDirectory);
            foreach (KeyValuePair<string, byte[]> item in payload)
            {
                if (item.Key.StartsWith("Mods/", StringComparison.Ordinal)) continue;
                string target = Destination(root, item.Key);
                RequirePlainPath(target);
                if (Directory.Exists(target)) throw new IOException("Loader-Dateipfad ist ein Ordner: " + item.Key);
                if (File.Exists(target) && !SameBytes(target, item.Value))
                    throw new InvalidOperationException("Vorhandener Loader unterscheidet sich von MelonLoader 0.7.3: " + item.Key + ". Es wird nichts ueberschrieben.");
            }
            if (Directory.Exists(loaderDirectory) && !File.Exists(Destination(root, "version.dll")))
                throw new InvalidOperationException("Unvollstaendige vorhandene MelonLoader-Installation. Bitte getrennt pruefen.");
            string mods = Destination(root, "Mods");
            RequirePlainPath(mods);
            if (File.Exists(mods)) throw new IOException("Mods ist eine Datei statt eines Ordners.");
            if (!Directory.Exists(mods)) return;
            foreach (string file in Directory.GetFiles(mods, "*.dll", SearchOption.TopDirectoryOnly))
            {
                RequirePlainPath(file);
                string filename = Path.GetFileName(file);
                if (String.Equals(filename, "SR2MP.dll", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(filename, "Starlight.dll", StringComparison.OrdinalIgnoreCase)) continue;
                string name;
                try { name = AssemblyName.GetAssemblyName(file).Name; }
                catch (BadImageFormatException) { continue; } // Native/unrelated plugin; never execute assemblies.
                if (String.Equals(name, "SR2MP", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(name, "Starlight", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Doppelte Multiplayer-/Starlight-Mod: " + filename + ". Bitte zuerst separat entfernen.");
            }
        }

        private static void AtomicWrite(string root, string relative, byte[] bytes, string transaction)
        {
            string target = Destination(root, relative);
            RequirePlainPath(target);
            string temp = target + ".mrgbbn-" + transaction;
            RequirePlainPath(temp);
            if (File.Exists(temp) || Directory.Exists(temp)) throw new IOException("Temporaerer Installationspfad ist belegt.");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                RequirePlainPath(target);
                if (File.Exists(target)) File.Replace(temp, target, null);
                else File.Move(temp, target);
            }
            finally
            {
                if (File.Exists(temp)) { RequirePlainPath(temp); File.Delete(temp); }
            }
        }

        private static void EnsureGameClosed(Func<bool> isGameRunning)
        {
            if (isGameRunning()) throw new InvalidOperationException("Slime Rancher 2 laeuft noch. Bitte selbst speichern und das Spiel beenden; Setup beendet keine Prozesse.");
        }

        private static bool IsGameRunning()
        {
            Process[] processes = Process.GetProcessesByName("SlimeRancher2");
            try { return processes.Length != 0; }
            finally { foreach (Process process in processes) process.Dispose(); }
        }

        private static string NormalizeRoot(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) throw new ArgumentException("Bitte einen absoluten Spielordner auswaehlen.");
            path = path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!String.Equals(Path.GetPathRoot(path), Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Laufwerksrelative Pfade sind nicht erlaubt.");
            if (String.Equals(full, Path.GetPathRoot(full).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Ein Laufwerksstamm ist kein Spielordner.");
            return full;
        }

        private static string Destination(string root, string relative)
        {
            ValidateRelativePath(relative);
            string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string result = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!result.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new IOException("Installationspfad verlaesst den Zielordner.");
            return result;
        }

        private static void ValidateRelativePath(string relative)
        {
            if (String.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.Contains("\\") || relative.Contains(":"))
                throw new InvalidDataException("Ungueltiger relativer Installationspfad.");
            foreach (string part in relative.Split('/'))
            {
                if (String.IsNullOrEmpty(part) || part == "." || part == ".." || part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal) ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.Any(Char.IsControl))
                    throw new InvalidDataException("Ungueltiger relativer Installationspfad.");
                string basename = part.Split('.')[0].ToUpperInvariant();
                if (new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }.Contains(basename))
                    throw new InvalidDataException("Reservierter Windows-Dateiname.");
            }
        }

        private static void RequirePlainPath(string path)
        {
            string current = Path.GetFullPath(path);
            while (!String.IsNullOrEmpty(current))
            {
                try
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Verknuepfte Ordner oder Dateien werden nicht veraendert: " + current);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                string parent = Path.GetDirectoryName(current);
                if (String.Equals(parent, current, StringComparison.OrdinalIgnoreCase)) break;
                current = parent;
            }
        }

        private static byte[] ReadBounded(string path, int maximum)
        {
            long length = new FileInfo(path).Length;
            if (length <= 0 || length > maximum) throw new InvalidDataException("Ungueltige Groesse einer Installationsdatei.");
            byte[] data = File.ReadAllBytes(path);
            if (data.LongLength != length) throw new IOException("Installationsdatei wurde waehrend des Lesens veraendert.");
            return data;
        }

        private static bool SameBytes(string file, byte[] bytes)
        {
            if (new FileInfo(file).Length != bytes.Length) return false;
            using (SHA256 algorithm = SHA256.Create())
            using (var stream = File.OpenRead(file))
                return algorithm.ComputeHash(stream).SequenceEqual(algorithm.ComputeHash(bytes));
        }

        private static string Hash(byte[] bytes)
        {
            using (SHA256 algorithm = SHA256.Create())
                return BitConverter.ToString(algorithm.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}
