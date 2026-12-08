# Xifez

«Zefix», rückwärts. Ein kleines Kreuz für Studenten: Es rollt im Uni-WLAN herein und schliesst Tabs, die nichts mit dem Studium zu tun haben.

**[Xifez herunterladen](https://github.com/loaxleo/Xifez/releases/latest/download/Xifez.zip)** (Windows 10 und 11)

- **Klick auf das Kreuz:** weckt es oder legt es schlafen, überall
- **Pomodoro:** 25 Minuten Fokus, 5 Minuten frei, bis zum Klick auf das Kreuz
- **Wann:** Wochenplan zum Ziehen, dazu «Heute frei»
- **Wo:** in eduroam, in weiteren WLANs oder überall; am Beamer schläft es
- **Wie streng:** Social Media sofort, andere Seiten nach 3 Minuten, beides einstellbar
- **Animationen:** sieben Farben, drei Grössen, acht Aktionen, zufällig oder immer fieser
- **Falsch geschlossen?** Klick auf «Doch wichtig»: Die Seite geht wieder auf und bleibt erlaubt
- Brave, Chrome, Edge, Firefox, Vivaldi, Opera; waagrechte und senkrechte Tabs, auch eingeklappt
- Alles bleibt auf dem PC. Ins Internet geht nur die Suche nach Updates

**Installieren:** ZIP entpacken, `Install.cmd` doppelklicken. Falls Windows warnt: «Weitere Informationen → Trotzdem ausführen». ZIP und Ordner löschen sich danach selbst.

**Ausprobieren:** Unter «Mehr → Animationen» lässt sich jede Aktion vorführen. Für den Ernstfall das Kreuz wecken und YouTube öffnen.

**Updates:** kommen als kleine Zeile im Fenster. Von Hand suchen: Klick auf die Versionsnummer.

**Deinstallieren:** Windows-Einstellungen → Apps → Xifez

**Technik:** C# (WinForms), wird beim Installieren mit dem Windows-eigenen Compiler gebaut. Die Versionsnummer steht in `src/App.cs` (`const string Version`); ein Push auf `main` mit neuer Nummer testet die App auf Windows und erstellt Tag und Release.
