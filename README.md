# CS_003.01_SystemMonitor

Echtzeit-Überwachung des eigenen Windows-PCs (entwickelt für den MSI Titan 18 HX AI A2XWIG):
Sensoren (Temperaturen, Lüfter, Spannungen, Leistung, Auslastung), Netzwerk mit WLAN-Ausfalldiagnose und USB-Geräte.

> Stand: **Stufe 2.** Sensoren, Netzwerk und USB werden nur gelesen. Zusätzlich kann das Programm auf dem
> MSI-Laptop die **Lüfter fest auf 60 bis 100 % stellen** (100 % = Cooler Boost) – mit Zeitlimit, Countdown, Schutzabfrage für die
> Controller-Firmware und automatischer Rückstellung. Siehe Reiter „Lüfter“ und Abschnitt „Stufe 2“.
>
> **Nur der Lüfter-Teil ist MSI-spezifisch.** Sensoren, Netzwerk, WLAN, USB, Datenträger und die BIOS-Angaben laufen auf jedem
> Windows-Laptop; auf anderen Geräten bleibt der Reiter „Lüfter“ inaktiv und nennt den Grund.

## Start

Das Einlesen der Sensoren dauert einige Sekunden. Beim Start erscheint deshalb zuerst ein kleines Fenster „Das System liest die
Daten ein …“ mit einem Laufbalken. Es schließt sich, sobald die ersten Messwerte im Hauptfenster angekommen sind, spätestens nach
45 Sekunden. Die Prüfmodi (`--dump`, `--snapshot` …) zeigen es nicht.

## Was das Programm zeigt

| Reiter | Inhalt |
|---|---|
| **Gruppen** (Prozessor, Grafik, Memory, SSD, Festplatten, Akku, Mainboard) | Zweistufige Reiter: oben die Gruppe, darunter ein Unterreiter je Gerät (z. B. „Memory“ → „Virtual Memory“, „Total Memory“). Geräte mit vielen Sensoren (z. B. der Prozessor) sind in einer dritten Stufe nach Sensorart aufgeteilt (Temperatur, Leistung, Auslastung, Takt …), kleinere zeigen eine nach Art gruppierte Liste. Datenträger heißen nach ihrem Windows-Namen (Reiter mit Laufwerksbuchstaben und Laufwerksnamen wie „C: Windows11“, „D: Workspace“; darüber Name, Anschluss, Größe und Belegung; dieselben Angaben stehen auch auf den Laufwerkskacheln im Reiter „Lüfter“) und werden in „SSD“ und „Festplatten“ (HDD u. a.) getrennt. Die Spaltenbreiten sind fest auf die größte mögliche Länge eingestellt (z. B. „99999 U/min“), damit nichts springt. Überschriften und Gruppen haben Erklärungen als Tooltip. |
| **BIOS / Controller** | Werte direkt aus dem BIOS und dem Embedded Controller statt aus Windows: Controller-Firmware, Temperaturen, Lüfter, Akku (Spannung, Ladezustand auf 0,1 %, Restladung, Vollkapazität, Entwurfskapazität, Verschleiß) sowie die SMBIOS-Tabellen (BIOS-Version und -Datum, Gerät, Mainboard, Prozessor, Speichermodule). |
| **Lüfter** | Grafisch aufbereitet: je Prozessor und Grafik die Temperatur (farbig nach Höhe) und ein **Tacho mit der Lüfterdrehzahl in Prozent** samt U/min, ein **Verlaufsdiagramm** der letzten drei Minuten (Temperaturen und Lüfter-Prozent), die internen Laufwerke mit Buchstabe, Name und Temperatur, und die **Lüftersteuerung**: feste Drehzahl **100, 95, 90 … 60 %** mit Zeitlimit und Countdown-Balken. Der Reiter ist scrollbar. |
| **Netzwerk / WLAN** | Alle Adapter mit Tempo, Durchsatz und IP-Adresse. Darüber eine **Diagnose nach OSI-Schichten** (siehe unten) mit dem Zugangspunkt (Adresse, Hersteller), mit dem der PC verbunden ist, und den DNS-Servern. Darunter ein **Verlaufsdiagramm der Antwortzeiten** zu Router und Internet (etwa alle 2 s, die letzten 5 Minuten) mit Mittelwert, Spanne, Schwankung (Jitter) und **Paketverlust** in Prozent; Lücken in den Linien sind verlorene Pakete. Der Knopf „Öffentliche IP abfragen“ zeigt die IP-Adresse, unter der der Anschluss im Internet auftritt; er schickt dafür **nur auf Knopfdruck** eine Anfrage an den Fremddienst `api.ipify.org` (ohne weitere Angaben). Ein Wechsel des Zugangspunkts (Roaming) oder des Netzes wird als Ereignis gemeldet. |
| **USB** | Oben die Laufwerke an USB (Sticks, externe Platten) mit Buchstabe, Name, Dateisystem, Größe und freiem Platz. Darunter die angeschlossenen USB-Geräte mit Art (Maus, Datenträger, Kamera ...), **Tempo am Anschluss** (USB 1.1 / 2.0 / 3.0 / 3.1+, vom Hub abgefragt) und Zustand; läuft ein USB-3-Gerät nur mit USB-2-Tempo (z. B. wegen eines USB-2-Hubs dazwischen), steht in den Einzelheiten ein Hinweis; Hubs, Verbundgeräte und Teilfunktionen sind ausgeblendet (Schalter „Hubs und Unterfunktionen anzeigen“). Ein Klick auf ein Gerät zeigt unten Einzelheiten samt Treiber. Anstecken und Abziehen werden als Ereignis gemeldet. |
| **Bluetooth** | Zustand des Funkmoduls und alle mit dem PC gekoppelten Geräte (Verbunden/Getrennt, klassisch oder Low Energy). Dazu der **Akkustand** (Spalte „Akku“), wenn Windows ihn für das Gerät kennt. Koppeln, Entkoppeln, Verbinden und Trennen werden als Ereignis gemeldet. |
| **WLAN-Scanner** | Auf Knopfdruck (oder mit dem Haken „Automatisch alle 30 s wiederholen“ dauerhaft, 30 Sekunden nach dem Ende jeder Suche; die Auswahl in der Liste bleibt erhalten, ins Ereignisprotokoll kommen dabei nur Änderungen): alle WLAN-Netze in der Umgebung, je Zugangspunkt mit Signal in dBm und %, Kanal, Band, Kanalbreite, Standard, Verschlüsselung, Auslastung (verbundene Geräte, Kanalbelegung in %) und BSSID. Ein Klick zeigt Einzelheiten aus den Kennungsdaten des Zugangspunkts: Frequenz, Datenströme (MIMO), Anmeldeverfahren (PSK/SAE), Verschlüsselung, PMF, Roaming (802.11k/v/r), Ländereinstellung, Gerät laut WPS, Kennungssignal, Laufzeit, Kanalbelegung durch andere Netze, weitere Zugangspunkte desselben Netzes und Hinweise bei schwachem Signal oder vollem Kanal. Nicht jeder Router meldet alles; fehlende Angaben entfallen. Dazu: Spalten **Status** („Verbunden“ mit dem eigenen Zugangspunkt, „Neu“), **Hersteller** (laut Adresse, IEEE-Liste) und **Sichtbar** („seit 14:20:05 (5/8)“ = in 5 von 8 Läufen gesehen), eine **Kanalbelegung** als Grafik je Band (2,4 / 5 / 6 GHz; jeder Zugangspunkt als Fläche so breit wie sein Kanal und so hoch wie sein Signal – freie Stellen sind gute Kanäle; ● = eigener Zugangspunkt) und ein **Signalverlauf** der stärksten und des gewählten Netzes über die letzten Suchläufe (am besten mit eingeschalteter Wiederholung). Nutzt die native WLAN-API, keine Administratorrechte nötig. |
| **Bluetooth-Scanner** | Auf Knopfdruck (oder mit dem Haken „Automatisch alle 30 s wiederholen“) 10 Sekunden lang Bluetooth-Geräte in Reichweite (klassisch und Low Energy, auch fremde) mit Signalstärke, Art, Hersteller, Klasse und Kopplungsstatus. Ein Klick zeigt Einzelheiten: Geräteklasse, grobe Entfernung, Koppelbarkeit, Verbindbarkeit und – aus den mitgehörten Sendepaketen der Low-Energy-Geräte – Hersteller-Kennung (z. B. 0x004C = Apple), angebotene Dienste, Adressart (öffentlich/zufällig), Sendeleistung, Sendeart, Anzahl der Pakete, Signalbereich, Herstellerdaten und Baken (iBeacon/Eddystone). Dazu: Spalten **Akku** und **Gesehen** (wie oft und seit wann ein Gerät zu hören war; Geräte mit wechselnder Zufallsadresse erscheinen immer wieder „neu“), ein **Signalverlauf** der stärksten und des gewählten Geräts, und bei öffentlicher Adresse der **Hersteller des Funkchips** aus der Adresse. Die Herstellernamen stammen aus der vollständigen Liste der Bluetooth SIG (über 4 000 Einträge). Nutzt die Windows-Geräteerkennung, keine Administratorrechte nötig. |
| **Ereignisse** | WLAN-Wechsel, Ausfälle, USB- und Bluetooth-Ereignisse sowie die Funde der Scanner (je Suchlauf eine Zusammenfassung, dazu „gefunden“ und „nicht mehr gefunden“ für WLAN-Zugangspunkte und Bluetooth-Geräte mit Namen; Geräte ohne Namen werden nur gezählt, weil viele ihre Adresse ständig wechseln). Der Knopf „Windows-WLAN-Protokoll laden“ holt auch frühere Verbindungsabbrüche, die Windows selbst mitgeschrieben hat. Oben lässt sich die Liste nach **Bereich** filtern und nach Wörtern **durchsuchen** (mehrere Wörter: jedes muss vorkommen). |

Beide Scanner haben einen Knopf **„Als CSV speichern“**: Er legt die Ergebnisse der letzten Suche als CSV-Datei ab (Semikolon-getrennt, UTF-8 mit Kennzeichen, daher öffnet deutsches Excel sie direkt mit Umlauten; je Zeile ein Zugangspunkt bzw. Gerät mit allen Angaben samt Zeitpunkt der Suche). Namen, die mit `=`, `+`, `-` oder `@` beginnen, bekommen ein Apostroph davor, damit Excel sie nicht als Formel ausführt.

### Datenquellen der Herstellerlisten

Die Listen sind als Ressourcen ins Programm eingebettet (Ordner `src\SystemMonitor\Resources`), das Programm arbeitet also offline:

- **WLAN-Zugangspunkte und Funkchips (`oui.tsv.gz`):** IEEE-Herstellerkennungen (OUI), bezogen über die Liste `manuf` des Wireshark-Projekts (`https://www.wireshark.org/download/automated/data/manuf`), Stand 20.12.2026. Zufällig vergebene („lokal administrierte“) Adressen, wie Telefone und Hotspots sie nutzen, haben keinen Hersteller und bleiben leer.
- **Bluetooth-Hersteller und -Dienste (`bt_companies.tsv`, `bt_services.tsv`):** Datenbank „bluetooth-numbers-database“ von Nordic Semiconductor (MIT-Lizenz, `https://github.com/NordicSemiconductor/bluetooth-numbers-database`), die die Nummern der Bluetooth SIG enthält, Stand 20.12.2026.

### WLAN-Ausfälle und das Schichtenmodell (OSI)

Damit sich ein „WLAN fällt manchmal aus“ eingrenzen lässt, wird nach OSI-Schichten von unten nach oben gemessen.
**Die unterste fehlerhafte Schicht ist die wahrscheinlichste Ursache.**

| Schicht | Messung | Fehlerbild |
|---|---|---|
| 1–2 Funk/Link | Windows-WLAN-API: verbunden? Signal, Raten; Abbruchgrund von Windows | „Funkverbindung verloren“ |
| 3 IP | Ping zum Router und zu 1.1.1.1 (alle 2 s; Ausfall ab 3 Fehlversuchen in Folge) | Router oder Internet antwortet nicht |
| 7 Anwendung | DNS-Namensauflösung (alle 10 s) | Namen werden nicht aufgelöst |

Beispiel: Funk steht, Router antwortet nicht → Funkstörung oder Energiesparen des Adapters.
Router antwortet, Internet nicht → Problem beim Provider, nicht am Laptop.

## Einzelinstanz (Singleton)

Das Programm läuft nur einmal, auch wenn eine Instanz mit und eine ohne Administratorrechte gestartet wird: Ein zweiter Start
holt das Fenster der laufenden Instanz nach vorn und beendet sich. Der Knopf „Als Administrator neu starten“ startet mit
`--restart` und wartet kurz auf das Ende des alten Fensters. Die Prüfmodi (`--dump`, `--fan-test`, `--snapshot`) laufen
auch neben einer laufenden Instanz.

## Administratorrechte und Treiber

- **Netzwerk, WLAN, USB, Bluetooth und die beiden Scanner** laufen ohne Administratorrechte.
- **Lüfter, Spannungen und viele Temperaturen** liest die Bibliothek LibreHardwareMonitor direkt aus der Hardware.
  Das geht nur **als Administrator**. Im Programm gibt es dafür den Knopf „Als Administrator neu starten“.
- Für Mainboard-/Super-I/O-Chips braucht LibreHardwareMonitor (ab 0.9.5) den Kernel-Treiber **PawnIO**
  (namazso, Freeware). Ohne ihn fehlen diese Sensoren; alles andere funktioniert. Installation:
  `.\install.ps1 -PawnIO` (nutzt `winget install namazso.PawnIO`, Windows fragt einmal nach Administratorrechten)
  oder direkt `winget install namazso.PawnIO`. Das Skript installiert den Treiber nie von sich aus; fehlt er,
  weist es am Ende darauf hin. Ob er läuft, zeigt `Get-Service PawnIO`. Auf diesem Gerät ist PawnIO 2.2.0 installiert.
- Auf einem Laptop liegen die Lüfter oft nicht am Super-I/O-Chip, sondern am Embedded Controller (EC) von MSI.
  Dann zeigt LibreHardwareMonitor sie eventuell nicht an. Dafür gibt es die MSI-WMI-Schnittstelle (Stufe 2).

## Stufe 2: Lüfter lesen und fest einstellen

Das Programm benutzt dieselbe Schnittstelle wie MSI Center: die WMI-Klasse `MSI_ACPI` (Namensraum `root\wmi`) spricht mit
dem Embedded Controller (EC) des Laptops. Der Aufbau der Aufrufe wurde aus der Arbeitsweise von MSI Center abgeleitet:

| Zweck | Aufruf |
|---|---|
| Version prüfen | `Get_WMI` → Byte 1/2 = Version (hier 2.8; nötig: ab 2.0) |
| Drehzahlen lesen | `Get_Fan`, Befehl 0 → Antwortbytes 1/2 = Prozessorlüfter, 3/4 = Grafiklüfter; U/min = 60 000 000 / (Rohwert · 2 · 62,5) |
| Temperaturen lesen | `Get_Temperature`, Befehl 0 → Antwortbyte 1 = Prozessor, Byte 2 = Grafik (°C) |
| Cooler-Boost-Zustand lesen | `Get_Thermal`, Befehl 3 → Antwortbyte 1 = EC-Register `0x98`; **Bit 7** gesetzt = Cooler Boost an |
| Cooler Boost schalten | Register `0x98` lesen, **nur Bit 7** ändern, mit `Set_Data` (Befehl `0x98`) zurückschreiben, danach lesen und prüfen, ob der Controller den Wert übernommen hat |
| Register lesen / schreiben | `Get_Data` / `Set_Data` mit der Registeradresse als Befehl (für Lüfterkennlinie und Modus, siehe unten) |

Jedes Datenpaket ist die WMI-Klasse `Package_32` (32 Byte): Byte 0 = Befehl, bei Schreibbefehlen folgen die Daten.
In der Antwort ist Byte 0 der Status (größer 0 = Erfolg).

**Sicherheit:** Geschrieben wird nur nach Klick auf den Knopf: bei Cooler Boost ausschließlich Bit 7 des Registers `0x98`, bei der
festen Drehzahl die Lüfterkennlinie und der Modus (siehe unten). Das Programm merkt sich den Zustand vor dem ersten Umschalten
und stellt ihn zurück: beim Beenden, bei einem Absturz durch
eine unbehandelte Ausnahme und beim Beenden des Prozesses. Beim Einschalten legt es zusätzlich die Datei
`cooler-boost-an.marker` im Datenordner an; bleibt sie nach hartem Beenden (Task-Manager, Stromausfall) liegen, schaltet der
nächste Start Cooler Boost zurück.

**Feste Drehzahl in Prozent:** Die Auswahl „Drehzahl“ bietet nur 100, 95, 90 … 60 % an (keine freie Eingabe). **Unter 60 % ist
nicht möglich**: Die Auswahl enthält solche Werte nicht, und der Dienst weist sie zusätzlich ab, bevor etwas zum Controller geht
(`FanPlan.Validate`). 100 % schaltet Cooler Boost (echte Höchstdrehzahl). 60 bis 95 % setzen die Lüfterkennlinie des Controllers:
Je Lüfter gibt es sieben Stufen (Temperatur → Prozent) in den EC-Registern `0x72–0x78` (Prozessor) und `0x8A–0x90` (Grafik);
alle sieben werden auf den gewählten Wert gesetzt, und Bit 7 des Modus-Registers `0xD4` schaltet auf „eigene Kennlinie“ – so macht
es auch die Funktion „Erweiterte Lüfter“ in MSI Center. Die Register werden mit `Get_Data`/`Set_Data` gelesen und geschrieben.
Vor dem ersten Schreiben wird der alte Zustand in `luefter-sicherung.txt` gesichert; danach liest das Programm jedes Register
zurück und stellt bei einer Abweichung sofort den alten Zustand wieder her. Beim Beenden, bei einem Absturz und nach Ablauf der Zeit
wird die ursprüngliche Kennlinie zurückgeschrieben; nach hartem Beenden macht das der nächste Start anhand der Sicherungsdatei.
Wird die Einstellung vom Controller oder von MSI Center zurückgesetzt, merkt das Programm es innerhalb von fünf Sekunden.

**Schutzabfrage für die Firmware:** Die Register der Lüfterkennlinie sind nicht dokumentiert, sondern an einem Gerät abgelesen
(MSI Titan 18 HX AI A2XWIG, Controller-Firmware `1824EMS1.108`). Eine andere Plattform könnte dieselben Adressen anders belegen. Deshalb
gibt es drei Stufen (`FanSupport`):

| Firmware des Controllers | Feste Drehzahl in Prozent |
|---|---|
| getestete Version (`1824EMS1.108`) oder von dir freigegebene | voll freigegeben |
| gleiche Plattform, andere Version (z. B. `1824EMS1.109` nach einem BIOS-Update) | erlaubt, aber die gelesene Kennlinie muss plausibel sein (je sieben Werte von 0 bis 150, nie fallend); sonst wird nichts geschrieben. Die Oberfläche zeigt einen Hinweis. |
| andere Plattform (z. B. `17L2EMS1`) oder Firmware nicht lesbar | gesperrt; die Auswahl bleibt auf 100 % (Cooler Boost), Anzeigen funktionieren weiter |

Nach einem BIOS-/Controller-Update gilt also zunächst die zweite Stufe. Wer sicher gehen will, führt als Administrator
`SystemMonitor.exe --fan-percent-test` aus; war der Test erfolgreich, trägt man die Version (z. B. `1824EMS1.109`) in die Datei
`luefter-freigabe.txt` im Datenordner ein (eine Version je Zeile, `#` für Kommentare). Sie gilt dann als geprüft. Dauerhaft in die
Liste der getesteten Versionen gehört sie in `FanSupport.TestedVersions`. Unabhängig von der Stufe wird jeder geschriebene Wert
zurückgelesen und bei Abweichung der alte Zustand sofort wiederhergestellt.

**Prozentanzeige der Lüfter:** Der Controller meldet nur U/min. Die Prozentzahl ist die Drehzahl im Verhältnis zur höchsten bisher
gesehenen (Startwert 5700 U/min, wird bei höheren Werten nachgeführt und in `luefter-maximum.txt` gemerkt). Sie ist daher eine
Näherung, die nach einmal Höchstdrehzahl genau ist.

**Zeitlimit:** Neben dem Knopf steht die Auswahlbox „Maximale Dauer“ (0–59 Minuten, Standard 10; 0 = unbegrenzt). Es gibt nur
diese Auswahl, keine freie Zahleneingabe. Nach Ablauf schaltet das Programm von selbst auf die automatische Regelung zurück
und protokolliert das im Reiter „Ereignisse“. Solange Cooler Boost läuft, zeigt der Reiter die Restzeit als **Minuten:Sekunden**
(z. B. „noch 09:41“) und einen Balken, der sich leert. Das Limit gilt für Cooler Boost und für die feste Drehzahl in Prozent.
Ändert man die Dauer oder die Drehzahl, solange die Lüfter festgesetzt sind, beginnt der Countdown neu. Die Auswahl wird in
`cooler-boost-minuten.txt` im Datenordner gemerkt. Wird Cooler Boost woanders (z. B. in MSI Center) ausgeschaltet, endet der Countdown.
Ohne Administratorrechte (oder auf Geräten ohne MSI-Schnittstelle) bleibt der Reiter inaktiv und nennt den Grund.

## Installieren

```powershell
.\install.ps1                      # baut und installiert mit Startmenü-Verknüpfung
.\install.ps1 -PawnIO               # zusätzlich den Treiber PawnIO für Mainboard-Sensoren installieren
.\install.ps1 -Autostart -Start    # zusätzlich Autostart und Programmstart
.\install.ps1 -Uninstall           # entfernt das Programm (Daten bleiben)
```

Voraussetzung: .NET-9-SDK (wird bei Bedarf automatisch installiert). Weitere Schalter (`-SelfContained`, `-NoBuild`,
`-WhatIf` …) stehen im Kopf von `install.ps1`.

## Daten

`%MWG_DATASPACE%\CS_003.01_SystemMonitor\` (ohne Variable: `D:\Dataspace\CS_003.01_SystemMonitor\`):

- `ereignisse.log` – alle Ereignisse mit Zeit, Bereich, OSI-Schicht und Text (Tabulator-getrennt).
- `cooler-boost-an.marker` – nur vorhanden, solange Cooler Boost von diesem Programm eingeschaltet ist (Absturzschutz).
- `cooler-boost-minuten.txt` – die zuletzt gewählte maximale Dauer (0–59 Minuten).
- `luefter-sicherung.txt` – nur vorhanden, solange eine feste Lüfterdrehzahl eingestellt ist: der gesicherte Zustand der
  Lüfterkennlinie (Absturzschutz).
- `luefter-maximum.txt` – die höchsten bisher gesehenen Lüfterdrehzahlen (Grundlage der Prozentanzeige).
- `luefter-freigabe.txt` – von dir angelegt: zusätzlich freigegebene Controller-Firmware-Versionen (siehe Schutzabfrage).
- Berichte der Prüfmodi: `dump.txt`, `fan-test.txt`, `fan-percent-test.txt`.

## Prüfmodus

- `SystemMonitor.exe --dump` sammelt 6 Sekunden lang Messwerte, schreibt sie nach `dump.txt` im Datenordner und beendet sich
  ohne Fenster. Damit lässt sich die Datenerfassung automatisch prüfen.
- `SystemMonitor.exe --fan-test` (nur mit Administratorrechten) liest die Lüfter, schaltet Cooler Boost für ca. 6 Sekunden
  ein, schaltet in den ursprünglichen Zustand zurück und schreibt jeden Schritt nach `fan-test.txt`.
- `SystemMonitor.exe --fan-percent-test [Prozent]` (nur mit Administratorrechten, Standard 70 %) prüft die feste Drehzahl durchgängig:
  weist 0, 30 und 59 % ab, stellt die Drehzahl für ca. 12 Sekunden ein, schaltet zurück und vergleicht die Kennlinie mit dem Zustand
  vorher. Bericht in `fan-percent-test.txt`.
- `SystemMonitor.exe --snapshot <Datei.png> [--tab <Text>]` speichert das Fenster als Bild (zur Prüfung des Aussehens).

## Aufbau (Schichtenmodell)

Jede Schicht kennt nur die darunterliegenden:

```
Presentation   WPF-Fenster, Anzeige-Zeilen, Formatierung, Grafik    (MainWindow, SplashWindow, FanGauge, HistoryChart, Rows, Formatter)
     │
Services       Ablauf: Takt, Ausfallerkennung, OSI-Diagnose        (MonitorService, OutageTracker, NetworkDiagnosis)
     │
Infrastructure Hardware, WLAN-API, WMI, Ping/DNS, Dateien          (SensorService, DiskCatalog, MsiAcpi, WlanApi, NetworkProbe, UsbScanner, UsbDriveScanner, UsbDriverReader, WlanScanner, BluetoothService, WindowsWlanLog, Storage)
     │
Domain         reine Datentypen und Regeln, keine Abhängigkeiten    (Records, BoostTimer, FanPlan, FanSupport, ScanHistory, ChannelMap, PingHistory, UsbSpeed, EventFilter, VendorTables ...)
```

Die Logik der Services- und Domain-Schicht ist ohne Hardware testbar: `tests\SystemMonitor.Tests` (`dotnet test`, derzeit 285 Tests –
unter anderem Sortierung, Spaltenbreiten, Zeitlimit und Countdown, Regeln der festen Lüfterdrehzahl, Schutzabfrage für die Firmware,
Kennlinien-Sicherung, Auswertung der Controller-Antworten, Sichtungs-Historie, Kanalachsen, Ping-Statistik, USB-Tempo, Ereignisfilter, Herstellerlisten).

## Symbol

Das Programmsymbol (Bildschirm mit Messkurve und Lüfterrad) steckt in `src\SystemMonitor\app.ico` mit den Größen 16 bis 256 Pixel. Es
ist als Symbol der EXE-Datei (`ApplicationIcon`) und als eingebettete Ressource eingebunden, die das Hauptfenster und das Startfenster
als Fenster- und Taskleistensymbol setzen (`Icon="/SystemMonitor;component/app.ico"`). Die von `install.ps1` angelegten Verknüpfungen
tragen das Symbol ausdrücklich ein, damit Windows nicht ein altes aus seinem Symbolcache zeigt. Zeigt die Taskleiste trotzdem ein
altes Symbol, hilft es, die angeheftete Verknüpfung zu lösen und neu anzuheften.

## Quelltext

GitHub: `MischaCodes/CS_003.01_SystemMonitor` (Zweig `main`).
