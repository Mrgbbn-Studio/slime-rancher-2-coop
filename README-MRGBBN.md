# Mrgbbn Co-op — experimenteller Fork

Diese lokale Version erweitert **Ranching Together**, einen GPLv3-Multiplayer-Mod für Slime Rancher 2. Sie wurde für den Versuch eines dauerhaften Spielhosts entwickelt. Sie ist **kein eigenständiger Linux-Dedicated-Server** und bietet keine Zusage, dass sämtliche Spielmechaniken synchronisiert sind.

Grundlage: <https://github.com/pyeight/SlimeRancher2Multiplayer>, Commit `619bc4cf871a13dbaee2aef3309f77219efa68dc`. Die ursprünglichen Autoren und die GPLv3 stehen in `LICENSE` und den ursprünglichen Quelldateien. Änderungen dieser Version: 20. Dezember 2026. Dieser private Fork wird nicht vom ursprünglichen Mod-Team betreut. Die ursprüngliche README beschreibt den Ausgangsstand; dieses Dokument und `VERIFICATION.md` beschreiben unsere Änderungen und deren tatsächlichen Prüfstatus.

## Voraussetzungen

- Eigene Steam-PC-Version von Slime Rancher 2 **1.3.0**.
- **MelonLoader 0.7.3** aus <https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3>.
- **Starlight 4.0.4** aus <https://github.com/ThatFinn/Starlight/releases/tag/v4.0.4>.
- Diese identische `SR2MP.dll` auf Host und allen Spieler-PCs. Sie ersetzt die ursprüngliche Ranching-Together-DLL; nicht beide gleichzeitig laden.

Starlight und die Spieldateien sind nicht in diesem Paket enthalten. Die Mod-ID bleibt für vorhandene Integrationen gleich, Name und Version kennzeichnen den Fork. Der Fork ist nicht mit beliebigen anderen Multiplayer-Mods kombinierbar.

## Installation auf Spieler-PCs

MelonLoader und Starlight nach ihren offiziellen Anleitungen installieren. `Mods/SR2MP.dll` aus diesem Paket in den `Mods`-Ordner des Spiels kopieren. Für den ersten Versuch einen gesicherten, separaten Spielstand verwenden: Beim Beitritt ersetzt die ursprüngliche Mod den Inhalt des geöffneten Gast-Spielstands durch die Welt des Hosts. Für denselben Host anschließend immer diesen Gast-Spielstand verwenden.

Normale Spieler benötigen keine `host.json`. Sie verbinden sich im Multiplayer-Menü mit der Adresse und dem UDP-Port des Hosts. Standardport: `1919`. Dieser Build wurde nicht als öffentlich zugänglicher Internetdienst sicherheitsgeprüft.

## Eigene Erweiterungen

- Optionaler automatischer Start für **einen ausdrücklich ausgewählten Spielstand**; es wird kein beliebiger anderer Spielstand geladen oder erstellt.
- Hosting erst nach geladener Welt; Sicherung vor Öffnung der Sitzung und Prüfung von Welt, Port und Zustand.
- Statusdatei für einen Supervisor, Bereitschaftsfrist und Begrenzung der Bildrate.
- Beenden über eine zur laufenden Sitzung passende Stop-Anforderung: Listener schließen, ausgewählte Welt speichern, Schreibvorgang bestätigen, Flush und Sicherung ausführen.
- Korrektur des IPv4-UDP-Empfangs: Der ursprüngliche Server verwendete auch für IPv4 einen IPv6-Empfangsendpunkt.
- Korrektur des normalen Verlassens einer Sitzung: Die zentrale Serverbereinigung kann Zuständigkeiten für Slimes, Drohnen und Gärten wieder zuweisen.
- Lokale, explizite Versionsprüfung statt modaler Online-Update-Dialoge des ursprünglichen Mods.
- Ein enger Grafikpatch verhindert den beobachteten Dekorations-Instancing-Fehler, wenn ein ausdrücklich aktivierter Host unter Windows ohne Grafikgerät läuft. Das ist kein Nachweis für den gesamten Grafik-/Simulationspfad unter Linux.
- Linux-Runner und systemd-Vorlage unter `deploy/linux`; Details und Grenzen stehen dort.

## Weiterhin offen

Der ursprüngliche Mod synchronisiert viele Grundfunktionen, aber unter anderem Spielerinventare werden nicht dauerhaft serverseitig gespeichert; bestimmte Slime-Verhaltensweisen, Labyrinth-/Sanctuary-Elemente und Effekte sind nur teilweise unterstützt. Diese Lücken wurden nicht durch bloßes Neukompilieren geschlossen. Unabhängige Spielbereiche, Wiederbeitritt, Speichern/Neustart mit verbundenen Gästen und längere Mehrspieler-Sitzungen brauchen Tests im echten Spiel. Die automatisierten Regressionstests ersetzen diese nicht. Auf dem Linux-Server wurde bisher der Runner getestet; das eigentliche Spiel ist dort noch nicht als Dienst eingerichtet.

## Selbst bauen

Benötigt ein .NET-8-SDK und die von MelonLoader **aus der eigenen Spielinstallation** erzeugten Schnittstellen. Die Spiel- und Starlight-Assemblies dienen nur als lokale Referenzen und werden nicht mitgeliefert.

```powershell
./tools/Build.ps1 -GameDir 'D:/SteamLibrary/steamapps/common/Slime Rancher 2'
```

Ergebnis: `SR2MP/bin/Release/net6.0/SR2MP.dll`. Die ursprüngliche CI benötigt private Zugangsdaten des ursprünglichen Projekts und gehört nicht zu diesem lokalen Build-Verfahren.

Tests:

```powershell
dotnet run --project tests/Hosting/Hosting.Tests.csproj
dotnet run --project tests/LeaveLifecycle/LeaveLifecycle.csproj
dotnet run --project tests/UdpReceive/UdpReceive.csproj
python deploy/linux/test_runner.py -v
```

Den konkreten Prüfstand einschließlich offener Fehler enthält `VERIFICATION.md`.
