# TUtils.Common.Optimizer – Entscheidungsliste

Vom User getroffene Entscheidungen und abgelehnte Vorschläge. Vor neuen Vorschlägen prüfen.

| ID | Thema | Entscheidung | Abgelehnte Alternative(n) |
|---|---|---|---|
| E-01 | Expansion | *Ersetzt durch E-23.* Alle Kandidaten aller Ebenen werden expandiert (expand-all-levels). | Nur Gewinner expandieren |
| E-02 | Ergebnis einer Runde | Global bestes jemals bewertetes Element. | Nur Bestes der letzten Ebene |
| E-03 | Kostenbegrenzung | *Ersetzt durch E-23.* Nur über BatchSize und Tiefe R. | Globales Auswertungslimit |
| E-04 | Erste Basismenge | *Ersetzt durch E-23.* x0 ist erstes Element, plus BatchSize−1 Mutationen. | – |
| E-05 | Kind-Basismenge | *Ersetzt durch E-23.* Wie Wurzel: Elternkandidat + BatchSize−1 Mutationen. | – |
| E-06 | Äußere Schleife | Endet nur durch den Aufrufer (Stop() oder Abbruch). | Rundenlimit, Stagnationskriterium |
| E-07 | Determinismus | f gilt als deterministisch; Ergebnisse werden gecacht. | – |
| E-08 | Auswertung | Async mit konfigurierbarer Parallelität. | Nur synchron |
| E-09 | Zufallsseed | Kein Seed, keine Reproduzierbarkeit. | Konfigurierbarer Seed |
| E-10 | Komfort | CancellationToken, IProgress, Statistik. | – |
| E-11 | Nachbartausch | Nicht zyklisch. | Ring (n−1 ↔ 0) |
| E-12 | Cache | Konfigurierbare Maximalgröße, älteste Einträge verwerfen. | Unbegrenzt |
| E-13 | Regulärer Stopp | Eigene Methode `Stop()`, getrennt vom CancellationToken; RunAsync liefert danach Bestergebnis + Statistik. | Stopp nur über CancellationToken; Bestwert nur über Fortschritt (ersetzt frühere Entscheidung) |
| E-14 | Stop()-Verhalten | Laufende Bewertungen werden zu Ende geführt, keine neuen gestartet. | Laufende Bewertungen sofort abbrechen |
| E-15 | CancellationToken | Bleibt zusätzlich als harter Abbruch (OperationCanceledException). | Entfernen |
| E-16 | Instanzmodell | Eine Optimizer-Instanz = genau ein Lauf. | Lauf-Handle-Objekt mit Stop() |
| E-17 | Zielframework | net10.0 | net8.0, Multi-Targeting |
| E-18 | Ablage Plan | `documentation\TUtils.Common.Optimizer\` im Repo TUtils.Common | Session-Ordner |
| E-19 | Projektname | TUtils.Common.Optimizer (ersetzt frühere Angabe „TUtils.Common.Optimization“) | – |
| E-20 | Namensgebung | Ordner, Projekt, Namespace und Doku-Ordner heißen einheitlich `TUtils.Common.Optimizer`. | Unterschiedliche Namen |
| E-21 | Auslieferung | *Ersetzt durch E-27.* Kein eigenes NuGet-Paket, keine Build-/Upload-Skripte; nur Projekt in `TUtils3.sln`. | Eigenes NuGet-Paket |
| E-22 | Annahmen | *FA-04 und FA-15 entfallen durch E-23.* FA-04, FA-07, FA-12, FA-13, FA-15, FA-16, FA-17 wie im Entwurf vom User bestätigt. | – |
| E-23 | Suchverfahren | Iterierte lokale Suche (Sprung + lokaler Abstieg) ersetzt die Baumsuche; `BatchSize` und `Depth` entfallen. | Baumsuche als zweiten Suchmodus behalten |
| E-24 | Sprungstärke | Adaptiv, als austauschbare Klasse hinter `IJumpStrengthStrategy`. Start 3; 3 Rückfälle in Folge → × 1,5; 10 Fehlversuche → + 1; Verbesserung → zurück auf Start. | Feste Sprungstärke |
| E-25 | Abstieg | Erste Verbesserung übernehmen. | Beste aller Nachbarn; per Option umschaltbar |
| E-26 | Sprünge pro Runde | Immer genau einer. | Konfigurierbar (`JumpsPerRound`) |
| E-27 | Auslieferung | Eigenes NuGet-Paket `TUtils2.Common.Optimizer` ohne Abhängigkeit zu `TUtils2.Common`; Upload über das gemeinsame Skript `buildAndUploadNuget.ps1`. | Aufnahme in `TUtils2.Common` |
