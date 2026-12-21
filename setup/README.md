# Mrgbbn Co-op Spieler-Setup

Windows x64, eigene Steam-Version von Slime Rancher 2 **1.3.0**, Internetverbindung. Das Setup nutzt das mit Windows vorhandene .NET Framework. Es benötigt keine PowerShell-Sicherheitsänderung und fordert selbst keine Administratorrechte an.

## Benutzung

`Mrgbbn-Coop-Setup.exe` starten, den Spielordner prüfen und den ausdrücklich beschrifteten Download-/Installationsknopf wählen. MelonLoader **0.7.3** und Starlight **4.0.4** werden direkt von ihren offiziellen Quellen geladen und unverändert installiert. Unsere geprüfte `SR2MP.dll` ist bereits im Setup eingebettet. Eine getrennte manuelle Suche nach den Abhängigkeiten entfällt; technisch bleiben diese Abhängigkeiten erforderlich.

Das Spiel muss geschlossen sein. Das Setup beendet es nicht. Nach erfolgreicher Installation normal über Steam starten. MelonLoader kann beim ersten Start seine .NET-6-Laufzeit installieren und lokale Spielinterfaces erzeugen. Das Setup meldet nur die Installation der Dateien, nicht die erfolgreiche Funktion einer Mehrspieler-Sitzung.

Für den ersten gemeinsamen Test einen neuen Gast-Spielstand verwenden: Beim Beitritt ersetzt die ursprüngliche Mod die Gastwelt durch die Hostwelt. Alle Spieler benötigen denselben Build. Eine bestehende automatische Host-Konfiguration bleibt erhalten; Spieler sollten ihre gewöhnliche Steam-Installation verwenden.

## Downloads und Lizenzen

| Datei | Offizielle Quelle | SHA-256 |
|---|---|---|
| MelonLoader x64 0.7.3 | [GitHub-Release](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3) | `5b2b2f3d1cd42b59ec886c5bdc2663edae87a0097a4f4a8f58c0965a99dda416` |
| Starlight 4.0.4 | [GitHub-Release](https://github.com/ThatFinn/Starlight/releases/tag/v4.0.4) | `56568caf16a5c401ab80f3b3c251e2e725e8d86b69b658730a4794f08231b13c` |
| Eingebettete SR2MP.dll | Mrgbbn Co-op 0.3.9-mrgbbn.1 | `fd9d1e718c3528f79e2f0decc56244261ee7d031a43a9ba263c6ed1415415308` |

Die beiden Drittanbieter-Dateien werden **nicht** mit unserem Paket verteilt oder auf unserem GitHub-Account gehostet. Der Download erfolgt erst durch die ausdrückliche Aktion im Setup. Links zu den offiziellen Seiten und Lizenzen stehen im Fenster. Die Größen und Hashes der beiden Downloads wurden mit den Metadaten ihrer offiziellen GitHub-Releases verglichen.

MelonLoader behält [Apache 2.0 und NOTICE](https://github.com/LavaGang/MelonLoader/blob/v0.7.3/LICENSE.md), Starlight seine [Starlight-SAL](https://github.com/ThatFinn/Starlight/blob/v4.0.4/LICENSE.md). Unser Setup-Code und der Multiplayer-Fork stehen unter der mitgelieferten GPLv3. Das vollständige Quellpaket liegt dem Release bei.

## Vorhandene Installationen und Sicherung

Andere Loader, unbekannte Proxy-DLLs, abweichende vorhandene Loader-Dateien oder doppelte Mod-Assemblies führen zum Abbruch. Eine passende vorhandene MelonLoader-Installation wird beibehalten. Das Setup überschreibt keine Spiel-EXE, keine Spielassemblies, keine Spielstände und keine fremden Mods.

Ersetzte Mod-Dateien werden unter `MrgbbnCoop-Setup/backups/<Zeit-ID>/original` im Spielordner gesichert. `files.txt` dokumentiert angelegte und ersetzte Dateien. Bei einem Schreibfehler werden ausschließlich die von dieser Installation veränderten Dateien zurückgesetzt. Zwischenzeitliche fremde Änderungen werden nicht ungeprüft überschrieben; ein unvollständiges Zurücksetzen wird als Fehler mit dem Sicherungsordner gemeldet. Die Sicherung ist kein Backup des Spielstands.

Der Ordner muss beschreibbar sein. Bei einem Rechtefehler die Steam-Bibliothek und deren normale Zugriffsrechte prüfen; das Setup verändert keine Systemrechte, Sicherheitsregeln oder Firewall. Der Build ist nicht digital signiert; es wird kein Sicherheitsdialog automatisch umgangen.

## Bauen und prüfen

```powershell
./setup/Build.ps1 -ModDll './SR2MP/bin/Release/net6.0/SR2MP.dll'
dotnet build setup/tests/InstallerCore.Tests.csproj -m:1 -p:BuildInParallel=false
dotnet run --project setup/tests/InstallerCore.Tests.csproj --no-build --no-restore
```

Der Hash ist für diesen Release absichtlich festgelegt. Bei einem selbst erzeugten neuen Mod-Build sind der eingebettete Hash in `Program.cs`, die Prüfung in `Build.ps1` und der dokumentierte Prüfstand gemeinsam zu aktualisieren. Die alten Tests dürfen nicht als Nachweis eines geänderten Binaries ausgegeben werden.

Die Konsolenoption `--self-check` prüft das eingebettete Mod-Binary ohne Installationsdialog. `--download-check <leerer Ordner>` prüft die tatsächlichen offiziellen Downloads ohne Spielinstallation. Die Dateitransaktions-Tests arbeiten ausschließlich in künstlichen Spielordnern. Weitere Details stehen in [tests/README.md](tests/README.md).
