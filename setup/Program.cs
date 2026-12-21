// Copyright (C) 2026 Mrgbbn Co-op contributors. SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Mrgbbn Co-op Spieler-Setup")]
[assembly: AssemblyDescription("Unofficial installer for the experimental Mrgbbn Co-op mod")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace MrgbbnCoopSetup
{
    internal static class Program
    {
        internal const string ModHash = "fd9d1e718c3528f79e2f0decc56244261ee7d031a43a9ba263c6ed1415415308";
        internal const string LoaderUrl = "https://github.com/LavaGang/MelonLoader/releases/download/v0.7.3/MelonLoader.x64.zip";
        internal const string StarlightUrl = "https://github.com/ThatFinn/Starlight/releases/download/v4.0.4/Starlight.dll";
        internal const string LoaderHash = "5b2b2f3d1cd42b59ec886c5bdc2663edae87a0097a4f4a8f58c0965a99dda416";
        internal const string StarlightHash = "56568caf16a5c401ab80f3b3c251e2e725e8d86b69b658730a4794f08231b13c";

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 1 && args[0] == "--self-check")
                {
                    byte[] data = ReadMod();
                    Console.WriteLine("OK embedded SR2MP.dll: " + data.Length + " bytes; SHA-256 " + ModHash);
                    return 0;
                }
                if (args.Length == 2 && args[0] == "--download-check")
                {
                    string target = EmptyDownloadDirectory(args[1]);
                    DownloadDependencies(target, Console.WriteLine).GetAwaiter().GetResult();
                    Console.WriteLine("OK official dependency downloads verified. No game installation changed.");
                    return 0;
                }
                if (args.Length != 0)
                    throw new ArgumentException("Aufruf: Setup.exe [--self-check | --download-check <leerer absoluter Ordner>]");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new SetupForm());
                return 0;
            }
            catch (Exception ex)
            {
                if (args.Length != 0) Console.Error.WriteLine(ex.Message);
                else MessageBox.Show(ex.Message, "Mrgbbn Co-op Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        internal static byte[] ReadMod()
        {
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream("SR2MP.dll"))
            {
                if (input == null || input.Length != 944128)
                    throw new InvalidDataException("Die eingebettete Spieler-Mod fehlt oder ist unvollstaendig.");
                using (var buffer = new MemoryStream())
                {
                    input.CopyTo(buffer);
                    byte[] data = buffer.ToArray();
                    using (var sha = SHA256.Create())
                        if (!String.Equals(Hex(sha.ComputeHash(data)), ModHash, StringComparison.Ordinal))
                            throw new InvalidDataException("Die Spieler-Mod hat eine unerwartete Pruefsumme. Setup nicht verwenden.");
                    return data;
                }
            }
        }

        internal static void RequireGameClosed()
        {
            Process[] processes = Process.GetProcessesByName("SlimeRancher2");
            try
            {
                if (processes.Length != 0)
                    throw new InvalidOperationException("Slime Rancher 2 laeuft noch. Bitte selbst speichern und beenden, dann erneut installieren. Das Setup beendet keine Spielinstanz.");
            }
            finally { foreach (Process process in processes) process.Dispose(); }
        }

        internal static async Task DownloadDependencies(string directory, Action<string> log)
        {
            await Download(LoaderUrl, Path.Combine(directory, "MelonLoader.x64.zip"), 20155622, LoaderHash, log).ConfigureAwait(false);
            await Download(StarlightUrl, Path.Combine(directory, "Starlight.dll"), 3470864, StarlightHash, log).ConfigureAwait(false);
        }

        private static async Task Download(string url, string destination, long expectedBytes, string expectedHash, Action<string> log)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            log("Lade direkt von GitHub: " + Path.GetFileName(destination));
            bool complete = false, ownsDestination = false;
            try
            {
                using (var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(10)))
                using (var handler = new HttpClientHandler { AllowAutoRedirect = false })
                using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) })
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mrgbbn-Coop-Setup/1.0");
                    Uri current = new Uri(url);
                    for (int redirect = 0; redirect < 6; redirect++)
                    {
                        RequireOfficialHttps(current);
                        using (HttpResponseMessage response = await client.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, cancel.Token).ConfigureAwait(false))
                        {
                            int code = (int)response.StatusCode;
                            if (code >= 300 && code <= 399)
                            {
                                Uri location = response.Headers.Location;
                                if (location == null) throw new InvalidDataException("Download-Weiterleitung ohne Ziel.");
                                current = location.IsAbsoluteUri ? location : new Uri(current, location);
                                continue;
                            }
                            response.EnsureSuccessStatusCode();
                            long? size = response.Content.Headers.ContentLength;
                            if (size.HasValue && size.Value != expectedBytes)
                                throw new InvalidDataException("Der offizielle Download hat eine unerwartete Dateigroesse. Keine Installation ausgefuehrt.");
                            using (Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                ownsDestination = true;
                                byte[] buffer = new byte[65536];
                                long total = 0, lastReport = 0;
                                int count;
                                while ((count = await input.ReadAsync(buffer, 0, buffer.Length, cancel.Token).ConfigureAwait(false)) != 0)
                                {
                                    total += count;
                                    if (total > expectedBytes) throw new InvalidDataException("Download groesser als die gepruefte Version.");
                                    await output.WriteAsync(buffer, 0, count, cancel.Token).ConfigureAwait(false);
                                    if (total - lastReport >= 4 * 1024 * 1024)
                                    {
                                        log(Path.GetFileName(destination) + ": " + (total * 100 / expectedBytes) + " %");
                                        lastReport = total;
                                    }
                                }
                                if (total != expectedBytes) throw new InvalidDataException("Der Download ist unvollstaendig.");
                            }
                            using (var sha = SHA256.Create())
                            using (Stream file = File.OpenRead(destination))
                                if (!String.Equals(Hex(sha.ComputeHash(file)), expectedHash, StringComparison.Ordinal))
                                    throw new InvalidDataException("Die Pruefsumme des Downloads stimmt nicht. Keine Installation ausgefuehrt.");
                            complete = true;
                            log(Path.GetFileName(destination) + ": Download und SHA-256 geprueft.");
                            return;
                        }
                    }
                    throw new InvalidDataException("Zu viele Download-Weiterleitungen.");
                }
            }
            finally
            {
                if (!complete && ownsDestination && File.Exists(destination)) File.Delete(destination);
            }
        }

        private static void RequireOfficialHttps(Uri uri)
        {
            if (uri.Scheme != Uri.UriSchemeHttps || !String.IsNullOrEmpty(uri.UserInfo) ||
                !(uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
                  uri.Host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
                  uri.Host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
                  uri.Host.Equals("github-releases.githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Unerwartetes Download-Ziel; nur offizielle GitHub-HTTPS-Adressen sind erlaubt.");
        }

        internal static string Hex(byte[] value) { return BitConverter.ToString(value).Replace("-", "").ToLowerInvariant(); }

        private static string EmptyDownloadDirectory(string path)
        {
            if (!Path.IsPathRooted(path)) throw new ArgumentException("Der Download-Test braucht einen absoluten Ordnerpfad.");
            string directory = Path.GetFullPath(path);
            RequirePlainDirectory(directory);
            if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length != 0)
                throw new InvalidOperationException("Der Download-Test braucht einen leeren Ordner.");
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void RequirePlainDirectory(string directory)
        {
            for (var current = new DirectoryInfo(directory); current != null; current = current.Parent)
                if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Verknuepfte Ordner werden fuer Setup-Dateien nicht verwendet.");
        }

        internal static string NewTemporaryDirectory()
        {
            string directory = Path.Combine(Path.GetTempPath(), "MrgbbnCoopSetup-" + Guid.NewGuid().ToString("N"));
            RequirePlainDirectory(directory);
            if (Directory.Exists(directory)) throw new IOException("Temporaerer Setup-Ordner existiert bereits.");
            Directory.CreateDirectory(directory);
            return directory;
        }

        internal static void CleanTemporaryDirectory(string directory, Action<string> log)
        {
            try
            {
                string path = Path.GetFullPath(directory);
                string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
                string name = Path.GetFileName(path);
                Guid token;
                if (!String.Equals(Path.GetDirectoryName(path), tempRoot, StringComparison.OrdinalIgnoreCase) ||
                    !name.StartsWith("MrgbbnCoopSetup-", StringComparison.Ordinal) ||
                    !Guid.TryParseExact(name.Substring("MrgbbnCoopSetup-".Length), "N", out token))
                    throw new IOException("Unerwarteter temporaerer Setup-Pfad.");
                RequirePlainDirectory(path);
                // Delete only the three known files, never a recursive or computed tree.
                foreach (string file in new[] { "SR2MP.dll", "Starlight.dll", "MelonLoader.x64.zip" })
                {
                    string target = Path.Combine(path, file);
                    if (File.Exists(target))
                    {
                        if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("Unerwartete Verknuepfung im Setup-Ordner.");
                        File.Delete(target);
                    }
                }
                Directory.Delete(path, false);
            }
            catch (Exception ex) { log("Temporaere Dateien konnten nicht vollstaendig entfernt werden: " + ex.Message); }
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly ComboBox game = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
        private readonly Button browse = new Button { Text = "Ordner waehlen...", AutoSize = true };
        private readonly Button install = new Button { Text = "Von offizieller Quelle laden und installieren", AutoSize = true, Enabled = false };
        private readonly TextBox status = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
        private readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee, Visible = false };
        private bool working;

        internal SetupForm()
        {
            Text = "Mrgbbn Co-op | Spieler-Setup";
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(700, 530);
            MinimumSize = new Size(650, 540);
            StartPosition = FormStartPosition.CenterScreen;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 8 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(new Label { Text = "Gemeinsam auf die Ranch", AutoSize = true, Font = new Font(Font.FontFamily, 17, FontStyle.Bold), Margin = new Padding(0, 0, 0, 12) });
            layout.Controls.Add(new Label { Text = "Experimentelle Spieler-Mod fuer Slime Rancher 2 1.3.0 (Steam, Windows x64).\r\nBitte das Spiel vorher speichern und schliessen. Fuer Multiplayer einen neuen Testspielstand verwenden: Beim Beitritt ersetzt die Hostwelt den geoeffneten Gast-Spielstand.", AutoSize = true, MaximumSize = new Size(640, 0), Margin = new Padding(0, 0, 0, 12) });
            layout.Controls.Add(new Label { Text = "Spielordner (enthaelt SlimeRancher2.exe)", AutoSize = true });
            var picker = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 12) };
            picker.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            picker.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            picker.Controls.Add(game); picker.Controls.Add(browse); layout.Controls.Add(picker);
            var dependencies = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, MaximumSize = new Size(650, 0), Margin = new Padding(0, 0, 0, 10) };
            dependencies.Controls.Add(new Label { Text = "Das Setup laedt die getrennten Abhaengigkeiten unveraendert direkt von GitHub:", AutoSize = true });
            dependencies.SetFlowBreak(dependencies.Controls[0], true);
            AddLink(dependencies, "MelonLoader 0.7.3", "https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3");
            AddLink(dependencies, "Lizenz", "https://github.com/LavaGang/MelonLoader/blob/v0.7.3/LICENSE.md");
            AddLink(dependencies, "Starlight 4.0.4", "https://github.com/ThatFinn/Starlight/releases/tag/v4.0.4");
            AddLink(dependencies, "Lizenz", "https://github.com/ThatFinn/Starlight/blob/v4.0.4/LICENSE.md");
            layout.Controls.Add(dependencies);
            layout.Controls.Add(install); layout.Controls.Add(progress); layout.Controls.Add(status);
            Controls.Add(layout);
            browse.Click += delegate { using (var dialog = new FolderBrowserDialog { Description = "Slime Rancher 2 Spielordner auswaehlen", ShowNewFolderButton = false }) if (dialog.ShowDialog(this) == DialogResult.OK) game.Text = dialog.SelectedPath; };
            install.Click += InstallClicked;
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (working) { e.Cancel = true; MessageBox.Show(this, "Installation laeuft noch. Bitte bis zur Abschlussmeldung warten.", Text); } };
            Shown += async delegate
            {
                try { string[] paths = await Task.Run(delegate { return InstallerCore.DiscoverGameDirectories().ToArray(); }); if (IsDisposed) return; game.Items.AddRange(paths); if (paths.Length > 0) game.SelectedIndex = 0; }
                catch (Exception ex) { if (!IsDisposed) Append("Automatische Erkennung: " + ex.Message); }
                finally { if (!IsDisposed) install.Enabled = true; }
                if (!IsDisposed) Append("Spielordner pruefen und Installation starten. Es wird kein Spielserver eingerichtet und das Spiel nicht automatisch gestartet.");
            };
        }

        private void AddLink(Control parent, string title, string url)
        {
            var link = new LinkLabel { Text = title, AutoSize = true, Margin = new Padding(0, 2, 14, 2) };
            link.LinkClicked += delegate { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); } };
            parent.Controls.Add(link);
        }

        private void Append(string message) { status.AppendText(message + Environment.NewLine); }

        private async void InstallClicked(object sender, EventArgs e)
        {
            if (working) return;
            string selected = game.Text.Trim();
            working = true; install.Enabled = false; browse.Enabled = false; game.Enabled = false; progress.Visible = true;
            IProgress<string> messages = new Progress<string>(Append);
            Action<string> log = delegate(string message) { messages.Report(message); };
            try
            {
                await Task.Run(async delegate
                {
                    InstallerCore.ValidateGameDirectory(selected);
                    Program.RequireGameClosed();
                    byte[] mod = Program.ReadMod();
                    string directory = Program.NewTemporaryDirectory();
                    try
                    {
                        File.WriteAllBytes(Path.Combine(directory, "SR2MP.dll"), mod);
                        await Program.DownloadDependencies(directory, log).ConfigureAwait(false);
                        Program.RequireGameClosed();
                        InstallerCore.Install(selected, Path.Combine(directory, "MelonLoader.x64.zip"), Path.Combine(directory, "Starlight.dll"), Path.Combine(directory, "SR2MP.dll"), log);
                    }
                    finally { Program.CleanTemporaryDirectory(directory, log); }
                });
                Append("Installation abgeschlossen. Slime Rancher 2 jetzt ueber Steam starten. Beim ersten Start kann MelonLoader die .NET-6-Laufzeit herunterladen und Spiel-Interfaces erzeugen; das dauert einige Minuten. Ein erfolgreicher Multiplayer-Test ist damit noch nicht bestaetigt.");
                MessageBox.Show(this, "Spieler-Mod installiert. Starte das Spiel ueber Steam und verwende einen neuen Testspielstand.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                string detail = ex is UnauthorizedAccessException ? "Keine Schreibberechtigung fuer den ausgewaehlten Ordner. Bitte einen fuer dein Windows-Konto beschreibbaren Spielordner verwenden.\r\n" + ex.Message : ex.Message;
                if (ex is TaskCanceledException || ex is OperationCanceledException) detail = "Der Download hat zu lange gedauert. Internetverbindung pruefen und erneut starten.";
                Append("Installation nicht abgeschlossen: " + detail);
                MessageBox.Show(this, detail, "Installation nicht abgeschlossen", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { working = false; install.Enabled = true; browse.Enabled = true; game.Enabled = true; progress.Visible = false; }
        }
    }
}
