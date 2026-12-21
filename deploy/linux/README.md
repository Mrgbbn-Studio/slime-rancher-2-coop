# Experimenteller Linux-Spielhost

Diese Dateien starten **das vollständige Spiel mit der erweiterten Multiplayer-Mod** über Wine oder Proton. Sie ersetzen weder Unity noch Slime Rancher 2 und sind kein eigenständiger Dedicated-Server. Der Runner lädt selbst keine Spielkopien, Zugangsdaten, Pakete oder Laufzeitumgebungen herunter; die separate Ersteinrichtung von MelonLoader kann weitere Abhängigkeiten benötigen.

Der bisher geprüfte Mrgbbn-Server hat Ubuntu 22.04, 12 vCPUs und etwa 47 GiB RAM. Es wurde keine nutzbare GPU gefunden. **Spielstart, Software-Rendering und echte Multiplayer-Verbindungen auf diesem Server sind noch nicht nachgewiesen.** Xvfb erzeugt lediglich eine Anzeige. Die installierte Wine-Version ist ebenfalls noch nicht als kompatibel bestätigt.

## Dateien

| Datei | Zweck |
|---|---|
| `sr2-host.py` | Konfiguration prüfen, vollständiges Spiel starten und Zustand überwachen |
| `host.env.example` | Laufzeit, Spielpfad und eigener Wine-/Proton-Präfix |
| `host.json.example` | Bewusst deaktivierte Vorlage für die Hosting-Erweiterung |
| `sr2-host.service` | systemd-Vorlage mit eigenem Benutzer und Ressourcenobergrenzen |
| `test_runner.py` | Tests mit künstlichen Kindprozessen, ohne Steam, Wine oder echtes Spiel |

## Vorbereitung

1. Einen eigenen unprivilegierten Benutzer `sr2host` mit eigener Installation verwenden. Der Runner verweigert den Start als `root`.
2. Die eigene Steam-Spielinstallation samt **MelonLoader 0.7.3 (Windows x64)**, **Starlight 4.0.4** und der hier gebauten Mod nach `/srv/sr2host/game` bereitstellen. Der lokale Startversuch mit Slime Rancher 2 **1.3.0** zeigte mit Starlight 4.0.3 einen API-Patchfehler; dieser Build verwendet deshalb 4.0.4. Auf allen Spieler-PCs müssen die dazu passenden Spiel- und Mod-Versionen vorhanden sein. Zugangsdaten gehören nicht in diese Dateien.
3. Die Python-Datei nach `/srv/sr2host/runner/sr2-host.py` legen. `/var/lib/sr2host` muss existieren und dem Benutzer gehören. Der Dienst erzeugt dieses Zustandsverzeichnis automatisch, wenn er installiert wird.
4. Die gewählte Wine-/Proton-Laufzeit und gegebenenfalls `xvfb-run` separat bereitstellen. Bei Proton muss `SR2_STEAM_CLIENT_DIR` auf eine vorhandene Steam-Installation zeigen. Das systemd-Beispiel sperrt `/home`; deshalb verwendet es Pfade unter `/srv`, `/opt` und `/var/lib`.
5. Zuerst eine eigene Testwelt verwenden. Den Spielstand bewusst in den Spielstandordner des **separaten** Wine-/Proton-Präfixes importieren und seine Steam-Zuordnung prüfen. Der Runner sucht keine privaten Spielstände und kopiert oder überschreibt keine.

Der Dienst benötigt Schreibzugriff auf seine Spielinstallation, weil MelonLoader und die Mods dort Protokolle, generierte Dateien und Konfigurationen speichern. Vorhandene Produktivdienste und ihre Präfixe werden nicht verwendet.

## MelonLoader unter Wine/Proton

Die [offizielle MelonLoader-Anleitung](https://github.com/LavaGang/MelonWiki/blob/master/docs/gettingstarted.md#linux-launch-instructions) fordert für Windows-Spiele `WINEDLLOVERRIDES="version=n,b"`. Der Runner setzt diesen Eintrag für Wine und Proton. Vorhandene andere DLL-Regeln bleiben erhalten; aus Gruppen wie `version,dinput8=b,n` wird nur `version` herausgenommen und mit der benötigten Reihenfolge ersetzt. Ungültige Regeln führen zu einem Konfigurationsfehler.

Für IL2CPP muss laut derselben Anleitung die **Windows-.NET-6-Desktop-Runtime x64 im verwendeten Präfix** installiert sein. Eine Linux-.NET-Installation genügt dafür nicht. Präfix-Erstellung, Runtime-Installation und der erste MelonLoader-Start können eine interaktive grafische Sitzung erfordern; diese Schritte müssen vor dem unbeaufsichtigten Dienstbetrieb abgeschlossen werden. Hier wird nichts automatisch installiert.

Unser Wine-Präfix liegt unter `SR2_STATE_DIR/wine`; bei Proton wird `SR2_STATE_DIR/proton` als Kompatibilitätsverzeichnis benutzt. Ein gewöhnlicher Protontricks-Aufruf für die Steam-AppID bearbeitet nicht automatisch diesen separaten Präfix. Bei der Vorbereitung ausdrücklich dieselbe Laufzeit und denselben Präfix verwenden. Die auf Mrgbbn vorhandene Wine-Version 6 ist **nicht als kompatibel bestätigt**; ein geeigneter neuerer Wine-/Proton-Aufbau muss separat geprüft werden.

Der Runner verlangt vor dem Start `version.dll`, das Verzeichnis `MelonLoader`, `Mods/SR2MP.dll` und `Mods/Starlight.dll` innerhalb der Spielinstallation. Vorhandene Dateien sind noch kein Beweis für passende Versionen, eine vollständige MelonLoader-Installation oder erfolgreiches Laden der Mod.

## Explizite Auswahl der Welt

`host.json.example` nach `game/UserData/MrgbbnHost/host.json` kopieren. Erst nach Auswahl der Testwelt `enabled` auf `true` setzen und `saveId` eintragen. Das ist der Spielstandname **ohne** `.sav` und **ohne** den zusätzlichen Autosave-Index, zum Beispiel `20260722122725_36` für `20260722122725_36_0.sav`.

Die Erweiterung prüft die ausgewählte Welt. Ein leerer oder anderer Spielstand wird nicht stillschweigend als Ersatz verwendet. `autoLoadSave: true` fordert das automatische Laden über die Spiel-API an. Bei `false` muss genau diese Welt zunächst im Spiel geöffnet werden.

| Einstellung | Zulässiger Bereich |
|---|---|
| `port` | 1024–65535; Standard 1919 (UDP) |
| `readinessTimeoutSeconds` | 15–1800 Sekunden |
| `targetFrameRate` | 15–120; Standard 30 |
| `saveId` | 14 Ziffern, Unterstrich, dann 1–113 Buchstaben/Ziffern/Leerzeichen/Bindestriche |

## Erst prüfen, dann starten

Die Variablen aus `host.env.example` müssen in der Umgebung des Prozesses gesetzt sein. `check` liest die Dateien, startet aber kein Spiel und ist kein Funktionstest:

```bash
python3 /srv/sr2host/runner/sr2-host.py check
python3 /srv/sr2host/runner/sr2-host.py run
```

Der Runner verwendet Argumentlisten statt Shell-Befehlsverkettungen. Er erzwingt einen eigenen Präfix unter `SR2_STATE_DIR` und sperrt die Spielinstallation gegen einen zweiten Runner. Ohne Xvfb muss eine vorhandene grafische Sitzung über `DISPLAY` oder `WAYLAND_DISPLAY` verfügbar sein.

`SR2_SOFTWARE_RENDERING=1` fordert versuchsweise CPU-Rendering an. Für Proton wird dabei zusätzlich WineD3D gewählt. Diese Einstellung garantiert weder, dass der Grafikpfad des Spiels unterstützt wird, noch ausreichende Geschwindigkeit. Unter Windows wurde mit `-batchmode -nographics` eine isolierte Testwelt automatisch geladen, auf UDP-Port 1919 gehostet, gespeichert und nach erneutem Start wieder geladen. Dabei waren keine Gastspieler verbunden. Das bestätigt noch keinen Linux-Spielhost. Der Linux-Runner aktiviert diese Schalter daher derzeit nicht.

## Überwachung und Dienst

Bei jedem Start setzt der Runner eine neue UUID in `MRGBBN_HOST_RUN_ID`. Er akzeptiert nur eine `status.json` mit passender `runId`, passender `saveId` und `state: "hosting"`. Der Status liegt unter `UserData/MrgbbnHost`. Alte Statusdateien gelten nicht als erfolgreiche Bereitschaft. Die Mod soll den Status alle fünf Sekunden aktualisieren; nach 30 Sekunden ohne gültiges Lebenszeichen beendet der Runner den Prozess als fehlgeschlagen.

Ein gestarteter Wine-Prozess allein ist **kein** erfolgreicher Spielserver. Wenn die Mod nicht rechtzeitig bereit ist, einen Fehler meldet oder das Spiel unerwartet endet, liefert der Runner einen Fehlercode. Eine Mod-Bereitschaftsmeldung bestätigt noch keine Verbindung von einem anderen PC.

Die systemd-Vorlage verwendet `/etc/sr2host/host.env` und begrenzt den Test auf 300 % CPU (drei CPUs), 8 GiB RAM und 512 Tasks. Das sind bewusst begrenzte Startwerte für den Versuch, keine gemessenen Spielanforderungen. Pfade und Limits müssen zum tatsächlich getesteten Aufbau passen. Nach höchstens drei Startversuchen innerhalb von 30 Minuten stoppt systemd weitere Neustarts. `KillMode=mixed` schickt das erste Stoppsignal nur an den Runner, damit er das Speichern anfordern kann. Erst bei Ablauf des gesamten Stopplimits von 180 Sekunden beendet systemd alle verbliebenen Prozesse.

Die Vorlage installiert oder aktiviert sich nicht selbst. Vor Verwendung als Administrator prüfen:

```bash
systemd-analyze verify /path/to/sr2-host.service
```

Logs eines anschließend eingerichteten Dienstes sind über `journalctl -u sr2-host.service` verfügbar. Der Runner verändert keine Firewall. Den gewählten UDP-Port erst nach einem erfolgreichen lokalen Hosttest gezielt für die gewünschten Spieler freigeben.

## Stoppen und Spielstände

Bei SIGTERM/SIGINT schreibt der Runner seine aktuelle Start-UUID atomar als UTF-8-Klartext in `UserData/MrgbbnHost/stop.request`. Die Mod vergleicht die UUID und die aktive Welt, schließt den Listener und versucht Speichern, Flush und Backup. Nur eine passende `status.json` mit `state: "stopped"`, `shutdownSaveConfirmed: true`, der aktuellen `runId` und der ausgewählten `saveId` zählt als Bestätigung. Auch nach einem schnellen Prozessende prüft der Runner diesen letzten Status. Exitcode 0 des Spiels allein genügt nicht.

`SR2_SAVE_STOP_SECONDS` begrenzt das Warten auf die Bestätigung (Standard 45 Sekunden). `SR2_SHUTDOWN_SECONDS` begrenzt das anschließende Beenden verbliebener Laufzeitprozesse (Standard 30 Sekunden). Der Runner prüft, dass die kombinierten Wartezeiten innerhalb des systemd-Stopplimits bleiben.

Bei bestätigtem Stoppen meldet der Runner Erfolg. Bei Timeout, Fehler oder veralteter Bestätigung beendet er die Prozesse mit **Exitcode 3 und ausdrücklich unbestätigtem Speicherzustand**. Ein fehlgeschlagener Start oder abgestürztes Spiel bleibt ein Fehler. Ein Absturz, Ressourcenlimit oder erzwungenes Beenden kann weiterhin ungespeicherten Fortschritt verlieren.

Der Bestätigungsablauf ist mit künstlichen Prozessen getestet; ein echter Speichern-/Neustart-/Laden-Durchlauf auf Linux steht noch aus. Für die ersten Versuche ausschließlich eine kopierte Testwelt und geprüfte Backups verwenden. Automatische Neustarts sind keine Spielstandsicherung.

## Verifikation

```bash
python3 test_runner.py -v
```

Die Tests prüfen unter anderem bewusstes Aktivieren, korrekte Weltwahl, Pfade mit Leerzeichen, getrennte Präfixe, veraltete Bereitschaftsmeldungen, Startfehler, Statusausfall und die Beendigung künstlicher Prozesse. Stopptests unterscheiden aktuelle Speicherbestätigung, veraltete Bestätigung, Fehler, fehlende Antwort und ein Prozessende direkt nach der Bestätigung. **25 Tests bestanden unter Windows und dieselben 25 Tests auf dem tatsächlichen Ubuntu-Server in einer temporären Testumgebung.** Dabei wurden Python-Testprozesse verwendet, kein Wine und kein Spiel gestartet und kein dauerhafter Spielserverdienst installiert. Sie beweisen nicht, dass die echte Mod unter Wine/Proton läuft. Als nächste praktische Prüfungen bleiben: Start des Spiels ohne GPU, korrektes Laden der ausgewählten Testwelt, Verbindung von mindestens zwei echten Spielern, Wiederbeitritt, Speichern/Neustart und längerer Betrieb. Den jeweils aktuellen Gesamtprüfstand enthält `VERIFICATION.md` im Projektverzeichnis.
