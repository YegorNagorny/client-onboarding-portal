# Prozessbeschreibung: Customer Onboarding

## 1. Prozess-Übersicht

Das Onboarding folgt einem 4-Phasen-Modell mit Validierung und Audit-Trail:

```
┌─────────────────────────────────────────────────────────────────┐
│                                                                 │
│  PHASE 1: Registrierung (Self-Service Wizard)                  │
│  Kunde füllt Formular aus, lädt Dokumente hoch                 │
│  → Registration erstellt mit Status "Pending"                  │
│                                                                 │
└─────────────────────┬───────────────────────────────────────────┘
                      │
                      ↓
┌─────────────────────────────────────────────────────────────────┐
│                                                                 │
│  PHASE 2: Admin-Review (Dashboard)                             │
│  Admin sieht Registrierungen in Tabellenansicht                │
│  Status → "UnderReview" wenn Detailansicht geöffnet            │
│                                                                 │
└─────────────────────┬───────────────────────────────────────────┘
                      │
            ┌─────────┴─────────┐
            │                   │
            ↓                   ↓
┌──────────────────┐  ┌──────────────────┐
│  PHASE 3A:       │  │  PHASE 3B:       │
│  Genehmigung     │  │  Ablehnung       │
│  Status          │  │  Status          │
│  = Approved      │  │  = Rejected      │
└────────┬─────────┘  └────────┬─────────┘
         │                     │
         ↓                     ↓
    Email an Kunde        Email mit Grund
    mit Zugang                    │
         │                        │
         │              Kunde kann neue
         │              Registrierung
         ↓              einreichen

┌─────────────────────────────────────────────────────────────────┐
│                                                                 │
│  PHASE 4: Datenübergabe (Export API)                           │
│  GET /api/onboarding/export/{id}                               │
│  → Nur für approved Registrierungen                            │
│  → JSON mit Customer + Locations Daten                         │
│  → Optional: Webhook zu Hauptplattform                         │
│                                                                 │
└─────────────────────────────────────────────────────────────────┘
```

---

## 2. PHASE 1: Registrierung (Self-Service Wizard)

Der Kunde durchläuft einen interaktiven Wizard zur Registrierung. Alle eingegebenen Daten werden in der **Registration** Entity erfasst.

### Schritt 1: Unternehmungsdaten

**Formularfelder:**

| Feld | Typ | Pflicht | Validierung | Beschreibung |
|------|-----|--------|-----------|-------------|
| **Unternehmensname** | Text | Ja | 3-255 Zeichen, Regex: `^[a-zA-Z0-9äöüßÄÖÜ\s\-&.,()]+$` | Name des Kunden (z.B. "Müller GmbH & Co. KG") |
| **Straße und Hausnummer** | Text | Ja | Nicht leer | Abrechnungsadresse |
| **Postleitzahl** | Text | Ja | Exakt 5 Ziffern, Pattern: `^\d{5}$` | Deutsche PLZ |
| **Stadt** | Text | Ja | 2-100 Zeichen | Stadt der Abrechnungsadresse |
| **Land** | Dropdown | Ja | Vordefinierte Liste | Standard: Deutschland |
| **IBAN** | Text | Nein | Format: `DE + 20 Ziffern`, Prüfziffer-Validierung | Bankverbindung für Abbuchung |
| **Steuernummer** | Text | Nein | 11 oder 13 Ziffern | USt-IdNr oder Steuernummer |
| **Vertragliche Hinweise** | Textarea | Nein | Max. 1000 Zeichen | Optionale Notizen zu besonderen Vereinbarungen |

**Validierung auf Absenden:**
- Alle Pflichtfelder ausgefüllt
- IBAN (falls eingegeben) hat gültige Prüfziffer
- Steuernummer (falls eingegeben) hat gültiges Format
- **Duplikat-Warnung:** Wenn bereits ein Kunde mit diesem Namen existiert → Warnung anzeigen, aber Fortfahren erlauben

**Fehlerbehandlung:**
- Ungültige IBAN → Inline-Fehlermeldung
- Ungültige Steuernummer → Inline-Fehlermeldung
- Zu kurzer Name → Fehlermeldung

**Speicherung:**
Alle Felder werden in `Registration.CustomerData` (als JSON) gespeichert.

---

### Schritt 2: Lieferstellen/Versorgungspunkte

Der Kunde kann **mehrere Standorte/Lieferstellen** hinzufügen, wo die Energieversorgung erfolgt.

**Regeln:**
- **Minimum:** 1 Standort erforderlich
- **Maximum:** 10 Standorte pro Registrierung
- **Buttons:** "Standort hinzufügen", "Standort löschen", "Bearbeiten"

**Standort-Formular:**

| Feld | Typ | Pflicht | Validierung | Beschreibung |
|------|-----|--------|-----------|-------------|
| **Standortname** | Text | Nein | Max. 255 Zeichen | Aussagekräftiger Name (z.B. "Produktionshalle A", "Filiale München") |
| **Straße und Hausnummer** | Text | Ja | Nicht leer | Lieferadresse |
| **Postleitzahl** | Text | Ja | Exakt 5 Ziffern | PLZ |
| **Stadt** | Text | Ja | 2-100 Zeichen | Stadt |
| **Breitengrad (Latitude)** | Number | Nein | -90...+90 | Geografische Koordinate |
| **Längengrad (Longitude)** | Number | Nein | -180...+180 | Geografische Koordinate |
| **Notizen** | Textarea | Nein | Max. 500 Zeichen | Besonderheiten bei Belieferung (z.B. Hinterhoflage) |

**Validierung pro Standort:**
- Adressfelder (Straße, Stadt, PLZ) sind erforderlich
- Falls Latitude eingegeben → muss auch Longitude eingegeben sein (symmetrisch)
- PLZ muss deutsche Format (5 Ziffern) sein
- **Duplikat-Warnung:** Wenn zwei Standorte identische Adresse haben → Warnung anzeigen

**Speicherung:**
Alle Standorte werden in `Registration.LocationData` (Array von JSON-Objekten) gespeichert.

**UI-Muster:**
```
┌─────────────────────────────────────┐
│ Ihre Versorgungspunkte (1 von 10)   │
├─────────────────────────────────────┤
│                                     │
│  [Standort 1]                       │
│  Straße: Hauptstraße 123            │
│  PLZ/Stadt: 10115 Berlin            │
│  [Bearbeiten] [Löschen]             │
│                                     │
│  [+ Weiteren Standort hinzufügen]   │
│                                     │
└─────────────────────────────────────┘
```

---

### Schritt 3: Dokumentupload

Der Kunde kann unterstützende Dokumente hochladen (z.B. Handelsregistereintrag, Energierechnungen, Genehmigungen).

**Upload-Parameter:**
- **Dateitypen:** PDF nur
- **Maximale Dateigröße:** 10 MB pro Datei
- **Maximale Anzahl:** 5 Dateien pro Registrierung
- **Erlaubte Namen:** Alphanumerisch, Bindestriche, Unterstriche

**Upload-Workflow:**
1. Benutzer wählt Datei aus
2. Client validiert Dateityp und Größe
3. Server validiert erneut (Defense in Depth)
4. Datei wird hochgeladen und mit UUID benannt
5. Datei-UUID wird in `Registration.DocumentReferences` gespeichert
6. Optional: Virenscanning auf Server-Seite (wird hier als Hint erwähnt)

**Fehlerbehandlung:**
- Dateiupload fehlgeschlagen → Retry-Button anzeigen
- Datei zu groß → Fehlermeldung mit Größenlimit
- Ungültiger Dateityp → Fehlermeldung
- Netzwerkfehler → Upload pausieren, später fortsetzen

**Speicherung:**
File-UUIDs werden in `Registration.DocumentReferences` als Array gespeichert. Physische Dateien werden im Dateisystem mit UUID als Dateiname gespeichert.

---

### Schritt 4: Zusammenfassung und Bestätigung

Der Kunde sieht eine Zusammenfassung aller eingegeben Daten und kann diese vor Absender überprüfen.

**Angezeigt werden:**
- Unternehmungsdaten (aus Schritt 1)
- Alle Lieferstellen (aus Schritt 2)
- Hochgeladene Dokumente (aus Schritt 3)

**Buttons:**
- **"Zurück"** → Zu Schritt 3 (Daten bleiben erhalten)
- **"Bearbeiten"** → Zurück zu Schritt 1, 2 oder 3 (selektiv)
- **"Jetzt registrieren"** → Registrierung absenden

**Vor Absender:**
- Checkbox: "Ich bestätige die Korrektheit der Angaben" (Pflicht)
- Hinweis auf Datenschutzerklärung und Geschäftsbedingungen

**Nach Absender:**
- **Registration wird erstellt** mit:
  - `Status = Pending`
  - `SubmissionDate = jetzt`
  - `CustomerData = {...}` (alle Daten aus Schritt 1)
  - `LocationData = [{...}, {...}]` (Array aus Schritt 2)
  - `DocumentReferences = [uuid1, uuid2, ...]` (UUIDs aus Schritt 3)
- **Bestätigungs-Email** an Kunden
- **Bestätigungs-Screen** mit:
  - Dankeschön-Nachricht
  - Registrierungs-ID (für Verfolgung)
  - Erwartete Bearbeitungszeit (z.B. "1-3 Arbeitstage")
  - Link zu FAQ/Support

---

## 3. PHASE 2: Admin-Review (Dashboard)

Der Admin-Benutzer sieht ein Dashboard mit allen Registrierungen.

### Tabellenansicht

**Columns:**
- Registrierungs-ID (anklickbar)
- Unternehmungsname
- Status (Pending / UnderReview / Approved / Rejected)
- Eingabedatum
- Bewertungsdatum (falls bereits bewertet)
- Anzahl Standorte
- Anzahl Dokumente

**Filter und Sortierung:**
- Filter nach Status: Pending, UnderReview, Approved, Rejected, Alle
- Sortierung: Nach Eingabedatum (neueste zuerst), Status, Unternehmungsname
- Suchfeld: Nach Unternehmungsname oder Registrierungs-ID

**Aktionen in Tabelle:**
- Klick auf Zeile → Detailansicht öffnen (Status → "UnderReview")
- Bulk-Aktion: Mehrere Registrierungen wählen, Status ändern

---

### Detailansicht

Wenn Admin auf eine Registrierung klickt:

1. **Status wird automatisch auf "UnderReview" gesetzt** (zeigt, dass jemand diese bearbeitet)
2. **Detailformular wird angezeigt:**

**Abschnitt 1: Unternehmungsdaten (Read-Only, aber kommentierbar)**
```
Unternehmungsname: Müller GmbH & Co. KG
Straße: Hauptstraße 123
PLZ/Stadt: 10115 Berlin
IBAN: [maskiert oder verschleiert anzeigen]
Steuernummer: [falls vorhanden]
```

**Abschnitt 2: Lieferstellen (Read-Only)**
```
Lieferstelle 1: Produktionshalle A
  Hauptstraße 123, 10115 Berlin
  Koordinaten: 52.52°N, 13.40°E

Lieferstelle 2: Lager
  Nebenstraße 45, 10115 Berlin
```

**Abschnitt 3: Hochgeladene Dokumente (Read-Only)**
```
□ document_uuid_1.pdf (200 KB) [Herunterladen]
□ document_uuid_2.pdf (500 KB) [Herunterladen]
```

**Abschnitt 4: Admin-Kommentare (Bearbeitbar)**
```
Textarea für Admin-Notizen:
"PLZ korrekt validiert. Steuernummer braucht Überprüfung im Finanzamt-Register."
```

**Abschnitt 5: Status-Aktion (Buttons)**
```
[Status: UnderReview]
[← Zurück zu Pending] [Genehmigen →] [Ablehnen →]
```

---

## 4. PHASE 3: Genehmigung oder Ablehnung

### PHASE 3A: Genehmigung

**Prozess:**
1. Admin klickt Button "Genehmigen"
2. Bestätigungs-Dialog: "Möchten Sie diese Registrierung wirklich genehmigen?"
3. Nach Bestätigung:
   - `Registration.Status = "Approved"`
   - `Registration.ApprovedAt = jetzt`
   - `Registration.ReviewedBy = Admin User ID`
   - **Neue Customer und CustomerLocation Entities werden erstellt** aus Registration.CustomerData und Registration.LocationData
   - **Email an Kunde** mit Mitteilung: "Registrierung genehmigt - folgende Schritte..."
   - Admin wird zu Tabellenansicht weitergeleitet

**Email-Vorlage:**
```
Betreff: Ihre Registrierung wurde genehmigt

Liebe/r [Kundenname],

Ihre Registrierung wurde erfolgreich überprüft und genehmigt.

Ihre Kundennummer: [Customer UUID]
Genehmigt am: [Datum]

Sie können sich jetzt einloggen und Ihre Versorgungspunkte verwalten:
[Link zum Portal]

Falls Sie Fragen haben, kontaktieren Sie uns: support@oke-platform.de

Viele Grüße
Das OKE-Team
```

---

### PHASE 3B: Ablehnung

**Prozess:**
1. Admin klickt Button "Ablehnen"
2. **Ablehnung-Dialog öffnet sich:**
   ```
   Ablehnungsgrund:
   [Radio Button] Unvollständige Daten
   [Radio Button] Ungültige IBAN
   [Radio Button] Steuernummer nicht verifizierbar
   [Radio Button] Doppelregistrierung
   [Radio Button] Sonstige:

   [Textarea] Zusätzlicher Kommentar (optional)
   ```
3. Nach Bestätigung:
   - `Registration.Status = "Rejected"`
   - `Registration.RejectionReason = "Gewählter Grund + Kommentar"`
   - **Email an Kunde** mit Ablehnunggrund und nächsten Schritten
   - Admin wird zu Tabellenansicht weitergeleitet

**Email-Vorlage:**
```
Betreff: Ihre Registrierung konnte nicht genehmigt werden

Liebe/r [Kundenname],

vielen Dank für Ihre Registrierung. Nach Überprüfung konnten wir diese leider nicht genehmigen.

Grund: [RejectionReason]

Zusätzliche Information:
[Comment]

Sie können eine neue Registrierung einreichen unter:
[Link zu Wizard]

Wenn Sie Fragen haben, kontaktieren Sie unseren Support:
support@oke-platform.de

Viele Grüße
Das OKE-Team
```

---

## 5. PHASE 4: Datenübergabe (Export API)

Nach Genehmigung können die Registrationsdaten über eine API exportiert werden.

### Export-Endpunkt

**Endpoint:** `GET /api/onboarding/export/{registrationId:guid}`

**Authentifizierung:** Erforderlich (Admin oder System-Service)

**Response (200 OK):**
```json
{
  "registrationId": "uuid-...",
  "status": "Approved",
  "approvedAt": "2026-03-20T14:30:00Z",
  "customer": {
    "name": "Müller GmbH & Co. KG",
    "street": "Hauptstraße 123",
    "city": "Berlin",
    "postalCode": "10115",
    "country": "Deutschland",
    "iban": "DE89370400440532013000",
    "taxNumber": "12 345 678 901",
    "contractDetails": "Optional notes"
  },
  "locations": [
    {
      "name": "Produktionshalle A",
      "street": "Hauptstraße 123",
      "city": "Berlin",
      "postalCode": "10115",
      "latitude": 52.52,
      "longitude": 13.40,
      "notes": "Lieferung über Hinterhoflage"
    },
    {
      "name": "Lager",
      "street": "Nebenstraße 45",
      "city": "Berlin",
      "postalCode": "10115",
      "latitude": 52.51,
      "longitude": 13.41,
      "notes": ""
    }
  ],
  "documents": [
    {
      "fileId": "doc-uuid-1",
      "fileName": "handelsregister.pdf",
      "uploadedAt": "2026-03-15T10:00:00Z",
      "sizeBytes": 204800
    }
  ]
}
```

**Error-Responses:**
- **404 NotFound:** Registrierung existiert nicht
- **400 BadRequest:** Registrierung hat nicht Status "Approved"
- **403 Forbidden:** Benutzer hat keine Berechtigung

### Webhook-Benachrichtigung (Optional)

Nach erfolgreicher Genehmigung kann eine **optionale Webhook-Nachricht** an die Hauptplattform gesendet werden:

```json
{
  "eventType": "OnboardingApproved",
  "registrationId": "uuid-...",
  "customerId": "uuid-...",
  "timestamp": "2026-03-20T14:30:00Z",
  "exportUrl": "https://api.oke-platform.de/api/onboarding/export/uuid-..."
}
```

Die Hauptplattform kann dann die neuen Kundendaten abholen und im Hauptsystem eintragen.

---

## 6. Email-Benachrichtigungen

| Ereignis | An | Betreff | Auslöser | Timing |
|----------|----|----|---------|--------|
| **Registrierung empfangen** | Kunde | Registrierung empfangen - Ihre Registrierungs-ID | Am Ende von Schritt 4 | Sofort |
| **Status → Genehmigt** | Kunde | Ihre Registrierung wurde genehmigt | Admin klickt "Genehmigen" | Sofort |
| **Status → Abgelehnt** | Kunde | Leider: Registrierung nicht genehmigt | Admin klickt "Ablehnen" | Sofort |
| **Admin-Benachrichtigung** | Admin (optional) | Neue Registrierung zur Überprüfung | Am Ende von Schritt 4 | Optional, mit Delay |

**Email-Versand:**
- Asynchron über Message Queue (z.B. RabbitMQ) oder synchron mit Retry-Logik
- Mailhog für Entwicklung (Emails sichtbar im Docker-Compose Setup)

---

## 7. Fehlerszenarios und Fehlerbehandlung

### Szenario 1: Duplikat-Unternehmungsname

**Punkt:** Schritt 1 - Unternehmungsdaten

**Szenario:** Admin oder Validierungsregel erkennt, dass ein Customer mit gleichem Namen schon existiert.

**Handling:**
- Warnung anzeigen: "Ein Kunde mit diesem Namen existiert bereits. Möchten Sie trotzdem fortfahren?"
- Optional: Link zu existierendem Kunden anzeigen
- Kunde kann Namen ändern oder bestätigen, dass es ein neuer Kunden ist

### Szenario 2: Ungültige IBAN

**Punkt:** Schritt 1 - Unternehmungsdaten, Inline-Validierung

**Handling:**
- Prüfziffer wird beim Verlassen des Feldes validiert
- Fehlermeldung: "IBAN hat ungültige Prüfziffer"
- Absender-Button bleibt disabled bis IBAN korrekt oder Feld leer ist

### Szenario 3: Datei-Upload fehlgeschlagen

**Punkt:** Schritt 3 - Dokumentupload

**Handling:**
- Netzwerkfehler → Error-Toast anzeigen
- Retry-Button anzeigen
- Datei bleibt in Upload-Queue für späteren Retry
- Kunde kann trotzdem weitermachen (Dateien sind optional)

### Szenario 4: Session-Timeout während Wizard

**Punkt:** Beliebiger Schritt

**Handling:**
- Alle bisher eingegebenen Daten werden lokal im Browser gespeichert (LocalStorage oder Session Storage)
- Nach Re-Authentication wird die Wizard-Session wiederhergestellt
- Benutzer sieht: "Ihre Sitzung ist abgelaufen. Wir haben Ihre Daten automatisch gespeichert."

### Szenario 5: Zu viele Standorte

**Punkt:** Schritt 2 - Lieferstellen

**Handling:**
- Button "+ Standort hinzufügen" ist nach 10 Einträgen disabled
- Tooltips zeigen Limit: "Maximum 10 Standorte pro Registrierung"

### Szenario 6: Netzfehler beim Export-API

**Punkt:** Phase 4 - Datenübergabe

**Handling:**
- Retry-Logik mit exponentiellem Backoff (3 Versuche)
- Fehler wird geloggt und Admin benachrichtigt
- Export kann manuell über Admin-Dashboard erneut angestoßen werden

---

## 8. Security und Rate Limiting

### Rate Limiting

**Registration-Endpunkt:**
- **1 Registrierung pro IP pro 5 Minuten** (verhindert Spam)
- **1 Registrierung pro Email/Name pro 24 Stunden** (verhindert Duplikate)

**Export-Endpunkt:**
- **100 Requests pro API-Key pro Minute** (Standard)
- Beim Überschreiten: **429 Too Many Requests** Response

### Dateiupload-Sicherheit

- **Dateityp-Validierung:** Nur PDF-Dateien akzeptiert (Signatur-Check, nicht nur Extension)
- **Größe-Validierung:** Max. 10 MB pro Datei
- **Virus-Scan:** Optional im Backend (kann mit ClamAV integriert werden)
- **Speicherung:** Uploads werden in isoliertem Verzeichnis mit UUID-Namen gespeichert (keine Pfad-Traversal möglich)

### Admin-Authentifizierung

- **Dashboard:** Nur für authentifizierte Admin-Benutzer (JWT-Token oder Session)
- **Role-based Access Control (RBAC):** Nur Rollen "Admin" oder "SuperAdmin" können Registrierungen genehmigen/ablehnen

---

## 9. Zusammenfassung des Workflows

```
KUNDE SIDE:
1. Öffnet Wizard → Unternehmungsdaten eingeben
2. Standorte hinzufügen (min 1, max 10)
3. Dokumente hochladen (optional, max 5 * 10MB)
4. Zusammenfassung überprüfen + bestätigen
5. Registration absenden
6. Bestätigungs-Email erhält
7. Wartet auf Genehmigung

↓ Wizard erstellt Registration mit Status "Pending"

ADMIN SIDE:
1. Sieht neue Registrierung im Dashboard (Tabellenansicht)
2. Öffnet Detailansicht → Status → "UnderReview"
3. Überprüft Daten, lädt Dokumente herunter
4. Schreibt optional Kommentare
5. Entscheidet: Genehmigen oder Ablehnen
6. Klickt "Genehmigen" → Customer + Locations erstellt
   ODER "Ablehnen" → Grund eingeben

↓ Registration wird genehmigt/abgelehnt
↓ Email an Kunde

SYSTEM SIDE (Optional):
1. Webhook sendet "OnboardingApproved" Event
2. Externe Systeme können Export-API aufrufen
3. Kundendaten können in Hauptsystem importiert werden
```

