# Android-App für das Document Management System

## Auftrag

Erstelle eine native Android-App, die die bestehende Web-Anwendung dieses Repositories als Smartphone-App abbildet. Die App ist ein Client für das vorhandene Document Management System (DMS). Sie soll dessen bestehende Funktionen über die vorhandene REST-API verwenden und auf einem Android-Emulator sowie einem Android-Gerät sinnvoll bedienbar sein.

Gemini erzeugt im Backend Zusammenfassungen aus OCR-Text. Die Android-App ruft Gemini nicht direkt auf, sondern zeigt die über die DMS-API gespeicherte Zusammenfassung an.

## Vor dem Implementieren

1. Lies `README.md`, `docker-compose.yml`, die Angular-Oberfläche in `frontend/src/app/` und die API-Controller/DTOs unter `c#/server/Api/`. Behandle den tatsächlichen Code als maßgeblich, falls diese Anleitung und der Code voneinander abweichen.
2. Prüfe die vorhandene Projektstruktur und verwende eine klar abgegrenzte Android-App, vorzugsweise unter `android/`. Bevorzuge Kotlin und Jetpack Compose für eine native Android-Oberfläche. Ergänze eine nachvollziehbare Build-Konfiguration und kurze Startanweisungen.
3. Übernimm die Funktionalität und fachlichen Begriffe der Website, passe Layout und Navigation aber an kleine Touchscreens an. Erfinde keine nicht vorhandenen API-Funktionen.
4. Halte Änderungen auf die Android-App und notwendige, klar begründete Projektdokumentation beschränkt. Falls eine Backend-Änderung unvermeidbar erscheint oder der API-Vertrag unklar ist, ändere das Backend nicht stillschweigend: dokumentiere die offene Frage und bitte den Auftraggeber um Klärung.

## Aufgaben und erwartete Funktionen

Die App soll mindestens die Funktionen der bestehenden Website bereitstellen:

- Registrierung mit Vorname, Nachname, Benutzername, E-Mail-Adresse und Passwort sowie Anmeldung mit Benutzername und Passwort.
- Authentifizierte Sitzung mit Bearer-JWT, Abmeldung und Abruf des eigenen Profils.
- Dokumentübersicht und Suche. Zeige Dateiname, Beschreibung, Dateityp, Dateigröße und Ordnerbezug, soweit die API diese Felder liefert.
- Ordner auflisten und navigieren, einschließlich verschachtelter Ordner; Ordner erstellen, bearbeiten und löschen.
- Dokumente hochladen, Metadaten bearbeiten und Dokumente löschen. Beim Upload können Dokumentname, Beschreibung, Datei und optionaler Zielordner angegeben werden.
- Dokumentdetails anzeigen. Zeige die Zusammenfassung, wenn `GET /api/documents/{id}` ein nicht-leeres `summary`-Feld zurückgibt. Behandle `summary: null` als „Noch keine Zusammenfassung verfügbar“ und erzeuge sie nicht selbst.
- Lade-, Leer-, Erfolgs- und Fehlerzustände verständlich darstellen. Destruktive Aktionen wie Löschen müssen auf dem Smartphone klar bestätigt werden.

Die Website erlaubt Uploads mit den Endungen `.pdf`, `.docx`, `.xlsx`, `.pptx` und `.txt` bis maximal 15 MB. Beachte diese Grenzen in der Oberfläche; die API bleibt für die endgültige Validierung zuständig. Die API beschreibt OCR-Textgewinnung für PDF und DOCX; verspreche keine Inhaltsanalyse für andere Formate.

## Vorhandener API-Vertrag

Die API läuft im Compose-Setup am Host standardmäßig unter `http://localhost:5176`. In einem Android-Emulator bezeichnet `localhost` den Emulator selbst; verwende für die lokale Host-Verbindung eine konfigurierbare Basis-URL (für den üblichen Android-Emulator z. B. `http://10.0.2.2:5176`). Für ein physisches Gerät muss die Host-Adresse anpassbar sein. Verlasse dich nicht auf `localhost` als funktionierende Emulator-Adresse und hinterlege keine Produktionsadresse.

API-Routen relativ zur Basis-URL:

- `POST /api/auth/register` mit `{ username, password, email, firstName, lastName }`.
- `POST /api/auth/login` mit `{ username, password }`; erfolgreiche Antwort enthält `{ token }`.
- `GET /api/auth/me` und `PUT /api/auth/me` mit Bearer-Token. Das Update akzeptiert `{ firstName, lastName, password? }`.
- `GET /api/documents`, `GET /api/documents/{id}`, `GET /api/documents/search?term={suchtext}`.
- `POST /api/documents/upload` als `multipart/form-data` mit `Name`, `Description`, optional `ContainingFolder` und `File`.
- `PUT /api/documents/{id}` mit Dokumentfeldern; `DELETE /api/documents/{id}`.
- `GET /api/folders`, `GET /api/folders/{id}`, `POST /api/folders`, `PUT /api/folders/{id}` und `DELETE /api/folders/{id}`.

Dokumentantworten enthalten je nach Datensatz `id`, `name`, `description`, `fileName`, `sizeBytes`, `summary` und `containingFolder`. Ordnerantworten enthalten `id`, `name`, `description` und `containingFolder`. Geschützte Routen benötigen `Authorization: Bearer <token>`. Die API beschränkt Daten auf den angemeldeten Benutzer.

## Was der Agent darf

- Android-Projektdateien, Oberfläche, Navigation, ViewModels, API-Client, lokale Konfiguration und erforderliche Build-Dateien in der Android-App hinzufügen.
- Geeignete Android-Bibliotheken ergänzen, soweit sie für eine wartbare native App erforderlich sind.
- Die Basis-URL über eine Build-Konfiguration oder eine gut dokumentierte lokale Einstellung konfigurierbar machen.
- Eingaben clientseitig auf offensichtliche Fehler prüfen und API-Fehler für Benutzer verständlich übersetzen.
- Die bestehende Oberfläche für Android ergonomisch gestalten, einschließlich Touch-Zielen, Bildschirmgrößen, Tastaturverhalten und Ladezuständen.
- Build- oder Startanweisungen für Emulator und Gerät in einer Android-README ergänzen.

## Was der Agent nicht darf

- Keine Gemini-/GenAI-Aufrufe aus der Android-App hinzufügen und keinen API-Schlüssel, JWT-Schlüssel oder andere Geheimnisse in App-Code, Build-Dateien oder Repository einchecken.
- Keine bestehenden Backend-Routen, DTOs, Datenbankmodelle, Authentifizierungsregeln oder die Angular-Website ändern, um eine fehlende App-Funktion zu kaschieren.
- Keine Dokumente oder Zusammenfassungen ohne authentifizierte DMS-API direkt aus einer anderen Quelle laden oder an einen externen KI-Dienst senden.
- Keine nicht vorhandenen Funktionen wie Dokumentdownload, Teilen, Push-Benachrichtigungen oder Offline-Synchronisierung behaupten oder implementieren, sofern sie nicht ausdrücklich beauftragt und durch die API unterstützt werden.
- Keine unsichere Token-Speicherung einführen. Speichere das Token nur so lange wie für die Sitzung nötig und verwende Android-geeignete sichere Speicherung, falls eine dauerhafte Anmeldung umgesetzt wird.
- Keine TLS-Prüfung deaktivieren und keine Produktionskonfiguration mit unverschlüsseltem HTTP einführen. Eine lokale HTTP-Ausnahme darf nur für die dokumentierte Entwicklungsverbindung zum Emulator gelten und muss auf Debug-Builds begrenzt sein.
- Keine vorhandenen Dateien oder Einstellungen außerhalb des klaren App-Umfangs löschen oder überschreiben.

## Fertig, wenn

- Die App mit den dokumentierten Schritten gebaut und auf einem Android-Emulator gestartet werden kann.
- Login/Registrierung und authentifizierte API-Aufrufe funktionieren, wenn das bestehende Compose-Backend läuft.
- Die oben genannten Website-Funktionen in einer für Smartphones passenden Oberfläche verfügbar sind.
- Netzwerkfehler, ungültige Zugangsdaten, leere Ergebnisse und nicht verfügbare Zusammenfassungen verständlich behandelt werden.
- Änderungen und ausgeführte Build-/Prüfschritte am Ende kurz zusammengefasst werden; bekannte Einschränkungen, insbesondere die für ein physisches Gerät nötige API-Host-Adresse, sind genannt.
