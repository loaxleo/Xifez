# Xifez

«Zefix», rückwärts. Ein kleines Kreuz für Schüler und Studenten: Es rollt herein und schliesst Tabs und Apps, die vom Lernen ablenken.

**[Xifez herunterladen](https://github.com/loaxleo/Xifez/releases/latest/download/Xifez.zip)** (Windows 10 und 11)

- **Klick auf das Kreuz:** weckt es oder legt es schlafen, überall
- **Pomodoro:** 25 Minuten Fokus, 5 Minuten frei, bis zum Klick auf das Kreuz
- **Wann:** Wochenplan zum Ziehen (Tage als Spalten) oder Zeiten eintippen: Von, Bis, Tage wählen oder Kalender verbinden (Google, Apple, Outlook, per Abo-Link, ohne Konto), dazu «Heute frei». Die Zeiten gelten auch in [Etsik](https://github.com/loaxleo/Etsik)
- **Wo:** überall oder nur im Lern-WLAN, zum Beispiel eduroam; am Beamer schläft es
- **Wie streng:** Social Media und Spieleseiten sofort, andere Seiten nach 3 Minuten, beides einstellbar
- **Animationen:** sieben Farben, drei Grössen, acht Aktionen, zufällig oder immer fieser
- **Auch Apps:** schliesst Instagram, Netflix, Snapchat, Discord und Co. als Desktop-App; andere Programme bleiben unberührt
- **Seiten:** eintippen oder aus den offenen Fenstern wählen; ein Klick wechselt zwischen «geht sofort zu», «geht nach x Min zu» und «bleibt offen»; mit «−» zählt eine Seite nie mehr (falsch erkannt, falsche Gruppe), unter «Ausgenommen» lässt sie sich zurückholen
- **Browser-Erweiterung (freiwillig):** erkennt Tabs direkt im Browser, auch eingeklappt und im Vollbild; Anleitung unter «Mehr → Browser». Spricht nur mit Xifez auf dem eigenen PC
- **Mit Etsik:** gleiche Farbe in beiden Apps; auf Wunsch schaltet «wach» den Fokusmodus von Etsik mit (Schalter unter «Mehr»)
- **Falsch geschlossen?** Klick auf «Doch wichtig»: Die Seite geht wieder auf und bleibt erlaubt
- Brave, Chrome, Edge, Firefox, Vivaldi, Opera; waagrechte und senkrechte Tabs, auch eingeklappt
- Deutsch und Englisch (unter «Mehr»)
- Alles bleibt auf dem PC. Ins Internet gehen nur die Suche nach Updates und, falls verbunden, der Kalender

**Installieren:** ZIP entpacken, `Install.cmd` doppelklicken. Falls Windows warnt: «Weitere Informationen → Trotzdem ausführen». ZIP und Ordner löschen sich danach selbst.

**Ausprobieren:** Unter «Mehr → Animationen» lässt sich jede Aktion vorführen. Für den Ernstfall das Kreuz wecken und YouTube öffnen.

**Updates:** kommen als kleine Zeile im Fenster. Von Hand suchen: Klick auf die Versionsnummer.

**Deinstallieren:** Windows-Einstellungen → Apps → Xifez

**Technik:** C# (WinForms), wird beim Installieren mit dem Windows-eigenen Compiler gebaut. Die Versionsnummer steht in `src/App.cs` (`const string Version`); ein Push auf `main` mit neuer Nummer testet die App auf Windows und erstellt Tag und Release. Die Zeiten liegen in `%LOCALAPPDATA%\loaleo\zeiten.ini`, gemeinsam mit Etsik; `src/Zeiten.cs` ist in beiden Repos dieselbe Datei.
