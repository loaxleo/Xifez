# Xifez

«Zefix», rückwärts. Ein kleines Kreuz, das im PH-WLAN hereinrollt und Tabs schliesst, die nichts mit der PH zu tun haben.

**[Xifez herunterladen](https://github.com/loaxleo/Xifez/releases/latest/download/Xifez.zip)** (Windows 10 und 11)

- **Wann:** Zeitplan pro Tag mit bis zu drei Zeitfenstern, dazu «Heute frei», «Wach bis» und 15 Minuten Pause
- **Wo:** im WLAN der PHSG und in eduroam, in weiteren WLANs oder überall
- **Wie streng:** Social Media sofort, andere Seiten nach 3 Minuten, beides einstellbar; auf Wunsch mit Vorwarnung
- **Auftritt:** sieben Farben, drei Grössen, acht Aktionen im Wechsel oder mit Steigerung
- Brave, Chrome, Edge, Firefox, Vivaldi, Opera; waagrechte und senkrechte Tabs, auch eingeklappt
- Alles bleibt auf dem PC. Ins Internet geht nur die Suche nach Updates

**Installieren:** ZIP entpacken, `Install.cmd` doppelklicken. Falls Windows warnt: «Weitere Informationen → Trotzdem ausführen». ZIP und Ordner löschen sich danach selbst.

**Ausprobieren:** Klick auf das Kreuz im Fenster, oder Rechtsklick auf das Symbol bei der Uhr → «30 Min überall wach».

**Updates:** kommen als kleine Zeile im Fenster. Von Hand suchen: Klick auf die Versionsnummer.

**Deinstallieren:** Windows-Einstellungen → Apps → Xifez

**Technik:** C# (WinForms), wird beim Installieren mit dem Windows-eigenen Compiler gebaut. Die Versionsnummer steht in `src/App.cs` (`const string Version`); ein Push auf `main` mit neuer Nummer testet die App auf Windows und erstellt Tag und Release.
