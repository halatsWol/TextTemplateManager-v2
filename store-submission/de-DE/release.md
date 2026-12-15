### Neuigkeiten in dieser Version

#### Neu

- **Einfügeprofile:** Jeder Einfügemodus ist jetzt ein Einfügeprofil, und es kann mehr als die eingebauten geben. **Einstellungen ▸ Einfügeprofile** listet sie auf; Vorlagen und Quick Paste wählen ein Profil wie einen Einfügemodus. Offizielle Profile für bestimmte Editoren kommen mit der App oder von der Website; die tägliche Prüfung auf neue Profile und ihre Updates ist aus, bis du sie dort einschaltest.
- **HTML/Atlassian:** HTML/Jira heißt jetzt HTML/Atlassian, das offizielle Profil für die Atlassian-Editoren wie Jira Cloud. Vorlagen mit HTML/Jira behalten es.
- **HTML/Xurrent:** ein neues offizielles Profil für den Xurrent-Editor, zum Herunterladen unter **Einstellungen ▸ Einfügeprofile**: Leerzeilen bleiben erhalten, Panels werden zu Tabellen mit ihrem Symbol.
- **Eigene Profile:** Importiere eine `.ttmprofile`-Datei von Kollegen oder öffne sie einfach; exportiere ein beliebiges Profil, um es weiterzugeben, oder **dupliziere** ein offizielles, um es zu ändern. **Startprofil exportieren** gibt dir einen Anfang für Nur Text, Markdown, HTML, RTF oder ein aus mehreren Formaten zusammengesetztes Profil. Die Seite zu Einfügeprofilen auf der Website erklärt, wie es geht und wie du ein Profil für einen Editor anfragst, zu dem noch keines passt.
- **Textformat für Automatisch:** **Einstellungen ▸ Allgemein ▸ Automatisch: Textformat** legt fest, ob Automatisch neben HTML und RTF reinen Text oder Markdown einfügt.
- **Fehlende Profile:** Eine Vorlage, deren Profil auf diesem PC nicht installiert ist, etwa aus einer synchronisierten Datei, wird mit ihrem Ersatzprofil (Nur Text, Markdown, RTF oder HTML) eingefügt und zeigt einen Hinweis. Ältere Versionen von TextTemplateManager fügen sie in ihrem bisherigen Einfügemodus ein.
- **Browsererweiterung:** TTM-Connect 1.3 listet die Einfügeprofile auf und fügt mit ihnen ein. Ältere Versionen der Erweiterung funktionieren weiter mit den Einfügemodi.
- **Standard-App:** **Einstellungen ▸ Integrationen ▸ Als Standard-App festlegen…** öffnet die Windows-Standard-Apps bei TextTemplateManager, um die App für `.ttmdata`- und `.ttmprofile`-Dateien wieder auszuwählen.

#### Verbessert

- **Editor:** Die Menüs Format, Panel und Ausrichtung markieren, worin der Cursor steht, und die Format-Schaltfläche zeigt jetzt H₁.
- **Windows App SDK 2.7:** TextTemplateManager läuft jetzt auf dem neuesten Windows App SDK.

#### Behoben

- **Markdown-Listen:** Weitere Absätze eines Listenpunkts laufen nicht mehr in den ersten hinein, und Unterpunkte unter nummerierten Schritten stehen bündig mit dem Text des Schritts.
- **RTF-Listen:** Der Text eines Punkts steht jetzt in der Zeile seines Aufzählungszeichens statt darunter, etwa in Word und Outlook.
