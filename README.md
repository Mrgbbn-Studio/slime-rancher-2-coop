# Mrgbbn Co-op für Slime Rancher 2

Experimenteller Multiplayer-Fork von [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer) mit Spieler-Setup und vorbereiteter Host-Automatisierung. Veröffentlicht von [Mrgbbn.Studio](https://github.com/Mrgbbn-Studio), unter Beibehaltung der ursprünglichen Autoren und GPLv3-Lizenz.

**Der aktuelle Stand unterstützt nicht alle Spielmechaniken. Ein eigenständiger Linux-Dedicated-Server oder stabiler Betrieb mit mehreren Spielern sind noch nicht nachgewiesen.**

## Für Spieler

Voraussetzung ist die eigene Steam-PC-Version von **Slime Rancher 2 1.3.0** auf Windows x64.

1. Das Spieler-Setup aus den [Releases](https://github.com/Mrgbbn-Studio/mrgbbn-slime-rancher-2-coop/releases) herunterladen und entpacken.
2. Das Spiel schließen und `Mrgbbn-Coop-Setup.exe` starten.
3. Den erkannten Spielordner prüfen, gegebenenfalls auswählen, und den Download samt Installation starten.
4. Das Spiel wie gewohnt über Steam starten. Der erste Modloader-Start kann zusätzlich die .NET-6-Laufzeit installieren und Spielinterfaces erzeugen.

Das Setup enthält unsere `SR2MP.dll`. **MelonLoader 0.7.3 und Starlight 4.0.4 werden nach dem ausdrücklichen Download-Klick direkt von ihren offiziellen GitHub-Releases geladen.** Ihre Dateien sind nicht im Setup-Paket enthalten. Für die Installation ist Internet erforderlich; die Abhängigkeiten müssen nicht einzeln gesucht oder kopiert werden.

Alle Mitspieler und der Host benötigen denselben Mod-Build. Für den ersten Versuch einen **neuen, separaten Gast-Spielstand** verwenden: Beim Beitritt ersetzt die ursprüngliche Mod dessen Welt durch die Hostwelt. Normale Spieler benötigen keine `host.json`.

Das Setup prüft Download-Größe und SHA-256, erkennt bestimmte Loader-Konflikte und doppelte Multiplayer-/Starlight-Assemblies und sichert ersetzte Dateien. Es beendet keine laufenden Spiele, startet kein Spiel und ändert weder Firewall noch Steam-Konfiguration. Fehlgeschlagene Dateischreibvorgänge werden, soweit die Dateien nicht zwischenzeitlich fremd geändert wurden, zurückgerollt. Details: [Spieler-Setup](setup/README.md).

## Was geändert wurde

- Automatisches Laden genau einer ausdrücklich ausgewählten Welt und Hoststart nach bestätigter Bereitschaft.
- Sicherung vor Hoststart sowie Stop-Anforderung mit bestätigtem Schreiben, Flush und zusätzlicher Sicherung.
- Statusdateien für den Linux-Runner, Startfristen und Begrenzung der Bildrate.
- Behobener IPv4-Empfang und korrigierte Zuständigkeitsbereinigung beim Verlassen einer Sitzung.
- Eng begrenzte Grafik-Anpassung für den unter Windows geprüften Betrieb ohne Grafikgerät.
- Ein gemeinsames Spieler-Setup für den Mod und seine offiziell bezogenen Abhängigkeiten.

## Tatsächlicher Prüfstand

Der Mod wurde mit MelonLoader 0.7.3 und Starlight 4.0.4 für SR2 1.3.0 gebaut. Unter Windows wurde eine getrennte Testwelt ohne Grafikgerät automatisch geladen, auf UDP-Port 1919 gehostet, gespeichert, beendet und erneut geladen. Dabei waren **keine Gastspieler verbunden**.

Der Python-Runner wurde auch unter Ubuntu getestet. **Das eigentliche Spiel lief dort noch nicht als Server.** Dauerhafte serverseitige Spielerinventare fehlen weiterhin. Labyrinth, Sanctuary, bestimmte Slime-Verhalten, Effekte und voneinander entfernte Spielbereiche benötigen weitere Arbeit beziehungsweise echte Mehrspieler-Tests.

Die genaue Abgrenzung von Build, Logiktests und Laufzeittests steht in [VERIFICATION.md](VERIFICATION.md). Die Host-Dateien unter [deploy/linux](deploy/linux) starten das vollständige Spiel über Wine/Proton; sie ersetzen die Spielsimulation nicht.

## Selbst bauen

Die Spielreferenzen werden aus der eigenen, einmal mit MelonLoader gestarteten Installation erzeugt. Spiel-DLLs und Starlight werden nicht in dieses Repository aufgenommen.

```powershell
./tools/Build.ps1 -GameDir 'D:/SteamLibrary/steamapps/common/Slime Rancher 2'
```

Das Spieler-Setup lässt sich mit dem Windows-.NET-Framework-Compiler bauen. Der veröffentlichte Setup-Build ist absichtlich an die geprüfte Mod-DLL gebunden; bei einem neuen Build sind Hash und Prüfstand gemeinsam zu aktualisieren.

```powershell
./setup/Build.ps1 -ModDll './SR2MP/bin/Release/net6.0/SR2MP.dll'
```

Die CI prüft die unabhängig vom Spiel ausführbaren Tests. Sie lädt keine proprietären Spielassemblies herunter und behauptet keinen vollständigen Mod-Build ohne lokale Spielreferenzen.

## Herkunft und Lizenz

Grundlage ist Ranching Together von Shark / py8 und weiteren ursprünglichen Mitwirkenden, Commit `619bc4cf871a13dbaee2aef3309f77219efa68dc`. Die ursprüngliche README liegt unter [UPSTREAM-README.md](UPSTREAM-README.md), die Lizenz unter [LICENSE](LICENSE). Unser Fork wird nicht vom ursprünglichen Mod-Team betreut und ist kein offizielles Produkt von Monomi Park.

Die [Abhängigkeiten](DEPENDENCIES.md) behalten ihre eigenen Lizenzen. Insbesondere Starlight bleibt eine getrennte, unveränderte Abhängigkeit aus offizieller Quelle und wird hier weder neu gehostet noch in ein Download-Paket eingebettet.
