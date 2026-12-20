<div align="center">

<img src="docs/icon.png" width="110" alt="Umbenenner">

# Umbenenner

**Viele Dateien auf einmal umbenennen. Mit Vorschau und Rückgängig.**

<img src="docs/screenshot.png" width="680" alt="Umbenenner macht aus IMG_2024... die Namen Italien 2026-12-20 01, 02, 03">

</div>

## Was ist das?

200 Urlaubsfotos heißen `IMG_20240712_093411.jpg` und so weiter, und du willst lieber „Italien 01“, „Italien 02“ ...? Dateien reinziehen, Muster eintippen, fertig. Rechts siehst du sofort, wie jede Datei danach heißen wird. Umbenannt wird erst, wenn du auf den Knopf drückst. Und wenn es doch nicht passt: **Rückgängig**.

## Was er kann

- **Neuer Name mit Platzhaltern:**
  - `{name}` der alte Name
  - `{nr}` fortlaufende Nummer
  - `{datum}` Aufnahmedatum bei Fotos, sonst Änderungsdatum
  - `{zeit}` Uhrzeit dazu
  - `{ordner}` Name des Ordners
- **Suchen und Ersetzen**, auf Wunsch mit regulären Ausdrücken
- **Schreibweise:** klein, GROSS oder wie ein Titel
- **Nummerierung:** Startwert und Anzahl Stellen (01, 001, ...)
- **Reihenfolge** für die Nummern: nach Name, Datum oder Größe
- Warnt rot bei doppelten Namen, ungültigen Zeichen oder Dateien, die es schon gibt, und benennt dann gar nichts um
- Die Dateiendung bleibt immer erhalten

Ein paar Beispiele:

| Muster | Aus `IMG_4021.jpg` wird |
|---|---|
| `Italien {nr}` | `Italien 01.jpg` |
| `{datum} {name}` | `2024-07-12 IMG_4021.jpg` |
| `{ordner} {nr}` | `Fotos Italien 01.jpg` |

## Loslegen

**Fertige Version:** Unter [Releases](../../releases) liegt `Umbenenner.exe`. Runterladen und doppelklicken.

**Selbst bauen:** Code als ZIP laden, entpacken, `build.bat` doppelklicken. Du musst nichts installieren.

Windows warnt vielleicht beim ersten Start, weil die App nicht signiert ist. Läuft auf Windows 10 und 11.

## Gut zu wissen

- Es wird nur umbenannt, nie kopiert oder gelöscht
- Auch Namen tauschen (aus a wird b und aus b wird a) klappt, weil in zwei Schritten umbenannt wird
- Geht etwas schief, wird automatisch alles zurückgesetzt
- Kein Internet, keine Adminrechte
- Lizenz: MIT
