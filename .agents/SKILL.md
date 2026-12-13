# Android App für das Document Management System

## Auftrag

Entwickle eine Android App, die die bestehende Web Anwendung dieses Repositories als mobile Anwendung verfügbar macht. Die App soll als Client für das vorhandene Document Management System dienen und dessen Funktionen über die bereits vorhandene REST API nutzen. Sie soll sowohl auf einem Android-Emulator funktionieren.

Die Zusammenfassungen der Dokumente werden weiterhin im Backend mithilfe von Gemini auf Basis der OCR Texte erstellt. Die Android App soll Gemini nicht direkt aufrufen, sondern lediglich die bereits über die DMS API gespeicherten Zusammenfassungen anzeigen.

## Vor der Implementierung

1. Verschaffe dir zuerst einen Überblick über das bestehende Projekt. Lies dazu die `README.md`, die `docker-compose.yml`, die Angular Oberfläche unter `frontend/src/app/` sowie die API-Controller und DTOs unter `c#/server/Api/`. Sollte es Unterschiede zwischen dieser Anleitung und dem tatsächlichen Code geben, hat der bestehende Code Vorrang.
2. Prüfe die vorhandene Projektstruktur und lege die Android App möglichst getrennt vom restlichen Projekt an, vorzugsweise im Ordner `android/`. Für die Entwicklung soll Kotlin mit Gradle verwendet werden. Achte außerdem auf eine nachvollziehbare Build-Konfiguration und eine kurze Anleitung zum Starten der App.
3. Die Funktionen und Begriffe der bestehenden Website sollen übernommen werden. Das Design und die Navigation müssen allerdings für die Verwendung auf einem emulierten Gerät angepasst werden. Implementiere keine Funktionen, für die es in der bestehenden API keine Unterstützung gibt.
4. Beschränke die Änderungen auf die Android-App und die dafür notwendige Dokumentation. Falls Änderungen am Backend notwendig sind oder es Unklarheiten bezüglich der API gibt, sollen diese zuerst dokumentiert und mit dem Auftraggeber abgestimmt werden. Das Backend darf nicht eigenständig verändert werden.

## Aufgaben und gewünschte Funktionen

Die Android-App soll grundsätzlich dieselben Funktionen bieten wie die bestehende Website. Dazu gehören:

- Registrierung mit Vorname, Nachname, Benutzername, E-Mail Adresse und Passwort sowie die Anmeldung mit Benutzername und Passwort.
- Verwaltung der angemeldeten Sitzung über ein Bearer JWT. Dazu gehören auch die Abmeldung und der Abruf des eigenen Benutzerprofils.
- Eine Übersicht aller Dokumente mit Suchfunktion. Angezeigt werden sollen Dateiname, Beschreibung, Dateityp, Dateigröße und der zugehörige Ordner, sofern diese Informationen von der API bereitgestellt werden.
- Ordner anzeigen und zwischen ihnen navigieren können. Auch verschachtelte Ordner müssen unterstützt werden. Zusätzlich sollen Ordner erstellt, bearbeitet und gelöscht werden können.
- Dokumente hochladen, bearbeiten und löschen. Beim Hochladen sollen ein Dokumentname, eine Beschreibung, die Datei und optional ein Zielordner angegeben werden können.
- Eine Detailansicht für einzelne Dokumente. Falls `GET /api/documents/{id}` ein nicht leeres `summary` Feld zurückgibt, soll die Zusammenfassung angezeigt werden. Ist der Wert `summary: null`, soll stattdessen ein Hinweis wie „Noch keine Zusammenfassung verfügbar“ erscheinen. Die App soll in diesem Fall keine eigene Zusammenfassung erstellen.
- Verständliche Rückmeldungen während des Ladens sowie bei leeren Ergebnissen, erfolgreichen Aktionen und Fehlern. Vor dem Löschen von Dokumenten oder Ordnern muss außerdem eine Bestätigung angezeigt werden.

Die Website unterstützt derzeit den Upload von Dateien mit den Endungen `.pdf`, `.docx`, `.xlsx`, `.pptx` und `.txt`. Die maximale Dateigröße beträgt 15 MB. Diese Einschränkungen sollen bereits in der App berücksichtigt werden. Die endgültige Überprüfung bleibt aber die Aufgabe der API.

Da die API die Texterkennung nur für PDF und DOCX Dateien beschreibt, darf es bei den anderen Dateiformaten keine Inhaltsanalyse geben.

## Vorhandene REST-API

Im bestehenden Docker-Compose-Setup ist die API standardmäßig unter `http://localhost:5176` erreichbar.

Bei der Entwicklung mit einem Android-Emulator muss beachtet werden, dass `localhost` auf den Emulator selber und nicht auf den Host PC verweist. Für den Android-Emulator kann deshalb beispielsweise `http://10.0.2.2:5176` verwendet werden.

Folgende API-Endpunkte stehen zur Verfügung:

- `POST /api/auth/register` – Registrierung mit `{ username, password, email, firstName, lastName }`.
- `POST /api/auth/login` – Anmeldung mit `{ username, password }`. Bei erfolgreicher Anmeldung wird ein `{ token }` zurückgegeben.
- `GET /api/auth/me` und `PUT /api/auth/me` – Eigenes Benutzerprofil abrufen und bearbeiten. Für die Aktualisierung werden `{ firstName, lastName, password? }` akzeptiert.
- `GET /api/documents` – Alle Dokumente abrufen.
- `GET /api/documents/{id}` – Details eines Dokuments abrufen.
- `GET /api/documents/search?term={suchtext}` – Dokumente durchsuchen.
- `POST /api/documents/upload` – Dokumente über `multipart/form-data` hochladen. Unterstützte Felder sind `Name`, `Description`, optional `ContainingFolder` und `File`.
- `PUT /api/documents/{id}` – Dokumentdaten bearbeiten.
- `DELETE /api/documents/{id}` – Dokument löschen.
- `GET /api/folders` und `GET /api/folders/{id}` – Ordner abrufen.
- `POST /api/folders` – Neuen Ordner erstellen.
- `PUT /api/folders/{id}` – Ordner bearbeiten.
- `DELETE /api/folders/{id}` – Ordner löschen.

Je nach Datensatz können Dokumentantworten die Felder `id`, `name`, `description`, `fileName`, `sizeBytes`, `summary` und `containingFolder` enthalten.

Bei Ordnern werden die Felder `id`, `name`, `description` und `containingFolder` zurückgegeben.

Alle geschützten API Endpunkte benötigen ein gültiges Token im Header `Authorization: Bearer <token>`. Die API stellt außerdem sicher, dass jeder Benutzer nur auf seine eigenen Daten zugreifen kann.

## Was umgesetzt werden darf

Folgende Änderungen und Ergänzungen sind im Rahmen der Android App erlaubt:

- Die notwendigen Projektdateien für die Android App erstellen. Dazu gehören unter anderem die Benutzeroberfläche, Navigation, ViewModels, API Client, lokale Konfiguration und Build Dateien.
- Geeignete Android Bibliotheken verwenden, sofern diese für eine saubere Umsetzung sinnvoll ist.
- Die API Basis URL über die Build Konfiguration oder eine dokumentierte lokale Einstellung anpassbar machen.
- Benutzereingaben auf offensichtliche Fehler überprüfen und API Fehlermeldungen verständlich wiedergeben.
- Eine kurze README mit den notwendigen Schritten zum Bauen und Starten der App auf einem Emulator hinzufügen.

## Was nicht geändert werden darf

Bei der Implementierung sind folgende Einschränkungen zu beachten:

- Es dürfen keine direkten Gemini oder GenAI Aufrufe aus der Android App erfolgen. API Schlüssel, JWT Schlüssel oder andere Zugangsdaten dürfen nicht im App Code, in Build Dateien oder im Repository stehen.
- Bestehende Backend Routen, DTOs, Datenbankmodelle, Authentifizierungsregeln und die Angular Website dürfen nicht verändert werden, um fehlende Funktionen der Android App zu umgehen.
- Dokumente und Zusammenfassungen dürfen nur über die angemeldete DMS API abgerufen werden. Sie dürfen weder ohne Anmeldung aus anderen Quellen geladen noch an externe KI Dienste weitergegeben werden
- Funktionen wie Dokumentdownload, Teilen, Push Benachrichtigungen oder Offline Synchronisierung dürfen nicht einfach hinzugefügt werden. Das gilt auch dann, wenn solche Funktionen für die mobile App sinnvoll aussehen. Sie müssen ausdrücklich beauftragt und von der API unterstützt werden.
- Bei der Speicherung des JWT Tokens muss auf Sicherheit geachtet werden. Das Token soll nur so lange wie notwendig gespeichert werden. Falls eine dauerhafte Anmeldung nötig ist, muss dafür eine geeignete sichere Android Speicherung verwendet werden.
- Die TLS Zertifikatsprüfung darf nicht deaktiviert werden. Für die lokale HTTP Verbindung zum Emulator ist eine Ausnahme zulässig, diese muss allerdings auf Debug Builds beschränkt bleiben. Eine unverschlüsselte HTTP Verbindung darf nicht für eine Produktionskonfiguration verwendet werden.
- Bereits vorhandene Dateien und Einstellungen außerhalb des vorgesehenen Android Projektbereichs dürfen nicht gelöscht oder überschrieben werden.

## Wann die Aufgabe abgeschlossen ist

Die Implementierung gilt als abgeschlossen, wenn folgende Punkte erfüllt sind:

- Die Android App lässt sich mit den dokumentierten Schritten erfolgreich bauen und auf einem Android Emulator starten.
- Registrierung, Anmeldung und authentifizierte API Aufrufe funktionieren mit dem bestehenden Docker Compose Backend.
- Die oben beschriebenen Funktionen der Website sind auch in der Android App verfügbar.
- Fehler bei der Netzwerkverbindung, ungültige Zugangsdaten, leere Suchergebnisse und noch nicht verfügbare Zusammenfassungen werden verständlich behandelt.
- Zum Abschluss werden die vorgenommenen Änderungen und die durchgeführten Build und Prüfschritte kurz dokumentiert. Bekannte Einschränkungen müssen auch erwähnt werden. 