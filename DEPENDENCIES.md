# Herkunft der mitgelieferten Bestandteile

Der Fork basiert auf [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer) bei Commit `619bc4cf871a13dbaee2aef3309f77219efa68dc` unter GPLv3. Das vollständige zu diesem Build gehörende Projekt liegt unter `Source/` im Release-Paket. Änderungen und Prüfstand stehen in `README-MRGBBN.md` und `VERIFICATION.md`.

Die folgenden Abhängigkeiten und vier PNG-Ressourcen sind bereits im genannten ursprünglichen Commit enthalten. Die Dateien wurden unverändert übernommen. Die DLLs und ihre Lizenztexte werden in `SR2MP.dll` eingebettet und sind auch im Quellpaket enthalten.

| Bestandteil | Version / Herkunft | Lizenz |
|---|---|---|
| DiscordRPC | 1.6.1.70; [Projekt-Release](https://github.com/Lachee/discord-rpc-csharp/releases/tag/v1.6.1) | MIT, `SR2MP/Bundled/DiscordRPC.lic.txt` |
| SharpOpenNat | 4.0.0; [im Binary referenzierter Quellstand](https://github.com/JeremyAnsel/SharpOpenNat/tree/182abc62972bf4ac58bcffa76b92a254d541bf2f) | MIT, `SR2MP/Bundled/SharpOpenNat.lic.txt` |
| Vier PlayerMarker-PNGs | `SR2MP/Assets` im ursprünglichen Mod-Projekt | Bestandteil des ursprünglichen Projekts |

Die übernommenen Dateien wurden gegen den angegebenen Ranching-Together-Commit geprüft. Die Drittanbieter-DLLs wurden für diesen Fork nicht nochmals aus ihren eigenen Quellprojekten gebaut.

**Nicht enthalten:** Slime Rancher 2, Steam, MelonLoader, Starlight, erzeugte Spiel-Interfaces, private Zugangsdaten, Spielstände und das interne Testhilfsmodul. Installation und lokale Build-Referenzen benötigen die eigene Spielkopie sowie die in der Anleitung verlinkten offiziellen Abhängigkeiten. Die ursprüngliche GitHub-CI benötigt private Dienste des ursprünglichen Projekts; der lokale Build verwendet stattdessen `tools/Build.ps1`.
