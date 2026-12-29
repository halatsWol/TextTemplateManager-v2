### Neuigkeiten in dieser Version

#### Behoben

- **Schreibgeschützte Sync-Dateien:** Darfst du eine synchronisierte Datei nicht ändern, ist **Speichern** unter **Einstellungen ▸ Sync** jetzt ausgegraut und der Ordner schreibgeschützt. Deine Einstellung gilt wieder, sobald du die Datei ändern darfst. Eine Datei, die du nur lesen darfst, wird nicht mehr ersetzt.
- **Speichern:** Hat ein anderes Programm eine Datei geöffnet, beendet sich die App nicht mehr. Sie versucht es erneut, und wenn das Speichern weiterhin fehlschlägt, behält sie deine Änderungen, weist darauf hin und speichert, sobald die Datei frei ist.
- **Beenden:** Die App lässt sich auch beenden, wenn der Editor nicht mehr reagiert, und bricht nicht mehr mitten in der Installation einer Übersetzungssprache ab.
- **Dialoge:** kürzere Schaltflächen, deren Text ganz zu sehen ist, und korrigierte Formulierungen in mehreren Sprachen.

#### Sicherheit

- **Vorschau in Quick Paste:** führt keine Skripte aus Vorlagen mehr aus und lädt nichts aus dem Internet. Links öffnen sich im Browser.
- **Dateien von anderen:** Beim Öffnen einer `.ttmdata`-Datei fragt die App, bevor sie sie verknüpft. Beim Wiederherstellen einer Sicherung werden synchronisierte Ordner nur in `.ttmdata`-Dateien geschrieben, und die App fragt, bevor sie sich mit einem Server verbindet, der noch nicht in deinen Sync-Einstellungen steht.
- **Übersetzungssprachen:** Importierte und heruntergeladene Sprachen können nur noch in ihren eigenen Ordner schreiben.
