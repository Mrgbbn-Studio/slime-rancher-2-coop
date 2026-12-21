# Prüfstand: Mrgbbn Co-op 0.3.9-mrgbbn.1

Dieser Build ist ein experimenteller Fork von Ranching Together. Er ergänzt den Betrieb eines vollständigen Spielclients als Host und behebt abgegrenzte Fehler. **Vollständige Unterstützung aller Spielfunktionen, ein eigenständiger Dedicated-Server und ein zuverlässiger Linux-Dauerbetrieb sind nicht nachgewiesen.**

## Gebauter Stand

| Bestandteil | Geprüfter Stand |
|---|---|
| Ausgangsquellcode | Ranching Together, Commit `619bc4cf871a13dbaee2aef3309f77219efa68dc` |
| Fork-Version | `0.3.9-mrgbbn.1`; MelonLoader-Anzeige `0.3.9.1` |
| Ergebnis | `SR2MP.dll`, Zielplattform .NET 6 / x64 |
| Spielreferenzen | Slime Rancher 2 **1.3.0** |
| Unity | **6000.0.73f1** |
| Modloader | **MelonLoader 0.7.3** |
| Abhängigkeit | **Starlight 4.0.4** |
| Letzter vollständiger Build mit Analysatoren | **0 Fehler**, 264 Warnungen |
| Erfasster Vergleichsbuild mit deaktivierten Analysatoren | **0 Fehler**, 84 Warnungen |

Der Build ist damit erfolgreich, aber nicht warnungsfrei. Die Warnungen stammen überwiegend aus dem ursprünglichen Projekt; zusätzlich enthält der letzte Build eine eigene Sonar-Stilwarnung `S3878` in `NullGraphicsPatch` zur Schreibweise eines Parameter-Arrays. Sie wurde in der getesteten DLL belassen. Ein erfolgreicher Build ersetzt keine Prüfung im Spiel. Die Spielreferenzen und Starlight dienen als lokale Build-Abhängigkeiten; proprietäre Spielassemblies werden nicht als Teil dieses Forks weitergegeben.

## Automatisierte Prüfungen

| Prüfung | Beobachtetes Ergebnis | Aussagegrenze |
|---|---|---|
| Host-Konfiguration und Zustandslogik | **39 Tests bestanden** im zuletzt erfassten Durchlauf | Reine Logiktests; ersetzen nicht den vollständigen Ablauf im echten Spiel. |
| Verlassen einer Sitzung | **7 Tests bestanden** | Verwendet den Produktionscode für Handler/Client-Verwaltung mit ersetzten Spielgrenzen; kein Nachweis echter Slime-/Drohnen-Simulation. |
| UDP-Empfang | **3/3 Tests bestanden** nach Korrektur | Echte lokale UDP-Datagramme, einschließlich IPv4 und unterstütztem Dual-Stack-Betrieb; kein vollständiger Multiplayer-Protokolltest. |
| UDP-Vergleich mit ursprünglichem Code | **2/3 Tests bestanden** | Der ursprüngliche IPv4-Empfang schlug reproduzierbar fehl, weil ein IPv6-Endpunkt für den IPv4-Socket verwendet wurde. |
| Linux-Runner unter Windows | **25 Tests bestanden** | Konfiguration, Loader-Voraussetzungen, DLL-Regeln, Prozessüberwachung und Stoppschnittstelle mit künstlichen Prozessen. |
| Linux-Runner auf dem tatsächlichen Ubuntu-Server | **25 Tests bestanden** | Temporärer Python-Testlauf auf Linux; kein Wine-/Proton-Spielstart und keine dauerhafte Dienstinstallation. |

Die Runner-Tests unterscheiden insbesondere eine bestätigte Speicherung von einem Timeout, einer falschen oder veralteten Bestätigung und einem Spielprozess, der ohne Bestätigung endet. Sie lesen nach einem schnellen Prozessende noch den letzten passenden Status. Diese Tests bestätigen den Supervisor-Ablauf, nicht die tatsächliche Speicherung eines vollständigen Multiplayer-Spielstands.

## Beobachtungen mit dem echten Windows-Spiel

- Das Spiel und die gebaute Mod wurden in einer separaten Testinstallation gestartet.
- Ein Start mit `-batchmode -nographics` konnte die Mod laden und ihren deaktivierten Hoststatus schreiben. Daraus folgt noch keine bestätigte Linux- oder Multiplayer-Unterstützung ohne Grafik.
- Mit einem ausschließlich für den Test verwendeten Hilfsmodul wurde eine isolierte Testwelt im echten Spiel erstellt und gespeichert. **Dieses Hilfsmodul ist nicht Bestandteil des ausgelieferten Pakets.**
- Der Versuch mit Starlight 4.0.3 zeigte einen API-Patchfehler. Für den geprüften Build wurde Starlight 4.0.4 verwendet.

**Abschließender Ablauf unter Windows erfolgreich:** In der getrennten Spielkopie wurde eine ausdrücklich ausgewählte bestehende Testwelt automatisch geladen. Der Host erreichte `state: "hosting"`; der UDP-Listener auf `0.0.0.0:1919` wurde dem tatsächlichen Testprozess zugeordnet. Eine zur aktuellen Start-UUID passende Stop-Anforderung führte zu geschlossenem Listener, bestätigtem Schreiben der ausgewählten Welt, Flush, zusätzlicher Sicherung und `shutdownSaveConfirmed: true`. Das Spiel beendete sich selbst.

Anschließend wurde diese gespeicherte Welt mit dem endgültigen Release-Build erneut geladen. Er erreichte am 20. Dezember 2026 um 20:22:42 Uhr Ortszeit erneut `hosting` und um 20:23:12 Uhr nach der zweiten Stop-Anforderung den bestätigten Speicherabschluss. Neue Autosave-Dateien wurden geschrieben; anschließend war kein Prozess der Testkopie mehr vorhanden. Die endgültige DLL im Test und im Paket ist identisch: SHA-256 `fd9d1e718c3528f79e2f0decc56244261ee7d031a43a9ba263c6ed1415415308`.

Das Hilfsmodul leitete während dieser Hosttests ausschließlich den Speicherpfad in den isolierten Testordner um. Startprompt, Weltladen, Hosting und Speicherabschluss wurden durch die ausgelieferte Host-Erweiterung ausgeführt. Es waren **keine Gastspieler verbunden**. Die beiden Hostläufe liefen unter Windows mit `-batchmode -nographics`; der zuvor beobachtete Fehler `Instancing is not supported` trat in beiden Protokollen nach dem engen Dekorations-Grafikpatch nicht mehr auf. Das belegt weder vollständige Weltsimulation noch die Eignung von Wine/Proton.

Eine ursprüngliche Warnung `Receive thread did not stop gracefully` bleibt beim Beenden sichtbar. Der Empfangsloop meldete unmittelbar davor sein Ende; die ursprüngliche Prüfung fragt `IsAlive` ohne Wartezeit ab. Der beobachtete Ablauf erreichte dennoch Speicherbestätigung und Prozessende. Die genaue Reihenfolge der nativen Thread-Freigabe wurde nicht zusätzlich instrumentiert. Auch die ursprünglichen IL2CPP-Warnungen zu einigen Drohnenmethoden bleiben bestehen.

## Spieler-Setup (21. Dezember 2026)

Das separate Windows-Setup wurde mit dem .NET-Framework-Compiler als x64-Anwendung mit C# 5 und aktivierter Behandlung von Warnungen als Fehler gebaut. Der Build lief ohne Fehler. Die Datei enthält ausschließlich unsere Mod als eingebetteten Payload; MelonLoader und Starlight werden beim ausdrücklich ausgelösten Download unverändert von ihren offiziellen Releases bezogen.

- **25 Installationstests bestanden**, 0 Fehler und 0 übersprungene Tests im protokollierten lokalen Windows-Lauf. Die Tests schreiben in künstliche Spielordner und prüfen unter anderem Erhalt fremder Dateien, Konflikterkennung, Pfadgrenzen, Zurücksetzen nach Schreibfehlern und das Abweisen laufender Spiele.
- Der optionale Test mit dem echten offiziellen MelonLoader-Archiv verglich alle 175 ZIP-Einträge mit den installierten Dateien im künstlichen Spielordner.
- Die fertige EXE bestand `--self-check` mit der unveränderten, zuvor im Spiel getesteten Mod-DLL und dem oben angegebenen SHA-256.
- Der tatsächliche `--download-check` der fertigen EXE lud beide offiziellen Dateien erfolgreich herunter und bestätigte jeweils Größe und SHA-256. Dabei wurde nichts in einen echten Spielordner installiert.

Diese Nachweise betreffen die Dateiinstallation und Downloads. Sie erweitern nicht den oben beschriebenen Spiel-/Mehrspieler-Prüfstand. Es wurde für diesen Setup-Test keine laufende Spielinstanz beendet und keine persönliche Steam-Installation verändert.

## Zielserver

Der Server wurde als **Ubuntu 22.04.5**, **AMD EPYC mit 12 vCPUs** und ungefähr **47 GiB RAM** erkannt. Es war keine durchgereichte, für das Spiel bestätigte GPU sichtbar. Vorhandenes Wine 6 und Xvfb sind kein Kompatibilitätsnachweis für das aktuelle Spiel; Xvfb stellt lediglich eine Anzeige bereit.

Der Python-Runner wurde dort getestet. **Das eigentliche Spiel, MelonLoader und die Mod wurden auf Linux bislang nicht gemeinsam ausgeführt.** Es wurde kein dauerhafter Spielserverdienst eingerichtet. Die systemd-Datei und ihre CPU-/RAM-Grenzen sind eine vorbereitete Versuchskonfiguration, keine gemessenen Hardwareanforderungen.

## Weiterhin nicht bestätigt oder nicht implementiert

- Gemeinsames Spielen mit mehreren echten PCs, maximale Spielerzahl und längerer stabiler Betrieb.
- Automatischer Host-, Speicher- und Neustartablauf unter Linux oder mit verbundenen Gästen; der oben beschriebene lokale Test deckt nur eine Testwelt ohne Gäste ab.
- Ausreichende Geschwindigkeit und korrekte Weltsimulation ohne GPU auf Linux.
- Dauerhaft serverseitig gespeicherte Spielerinventare: **weiterhin nicht unterstützt**.
- Sämtliche ursprünglichen Synchronisationslücken, insbesondere bestimmte Slime-Verhaltensweisen sowie Teile von Labyrinth, Sanctuary und visuellen Effekten.
- Gleichzeitige Simulation voneinander entfernter Spielbereiche, Wiederbeitritt und vollständige Spielstandkonsistenz nach längeren Multiplayer-Sitzungen.
- Sicherheitsprüfung für einen öffentlich erreichbaren Internetdienst.

Die Tests werden im Quellpaket unter `tests/Hosting`, `tests/LeaveLifecycle`, `tests/UdpReceive` und `deploy/linux/test_runner.py` bereitgestellt. Anleitung und Grenzen des Linux-Runners stehen unter `deploy/linux/README.md`.
