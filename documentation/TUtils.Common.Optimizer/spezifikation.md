# TUtils.Common.Optimizer – Anforderungsspezifikation (FREIGEGEBEN)

Status: **Freigegeben** – alle Anforderungen vom User abgenommen. Änderungen erfolgen über einen neuen Entwurf (`spezifikation-entwurf.md`).
Version: 2.0 (2026-12-30), Vorgänger: `archiv\spezifikation-v1.0-2026-10-21.md`

Wesentliche Änderung gegenüber 1.0: Die Baumsuche (`BatchSize`, `Depth`) wird durch eine
iterierte lokale Suche ersetzt (Sprung + lokaler Abstieg). Die Sprungstärke wird durch eine
austauschbare Strategieklasse angepasst.

- Neu: FA-18, FA-19, FA-20, FA-21
- Geändert: FA-02, FA-05, FA-06, FA-08, FA-09, FA-13, FA-14, FA-16, NFA-02, NFA-03, KOMP-01, KOMP-02, KOMP-03
- Entfallen: FA-03, FA-04, FA-15

ID-Schema:
- `FA-nn` – funktionale Anforderung
- `NFA-nn` – nicht-funktionale Anforderung
- `KOMP-nn` – Komponente (Pflichtenheft / technischer Entwurf)
- `TST-nn` – Testfall

Jede Anforderung hat einen Abnahmestatus: `offen` | `abgenommen` | `abgelehnt` | `entfallen`.

---

## 1. Ausgangslage

Es existiert keine Library in TUtils.Common, mit der man für eine Blackbox-Bewertungsfunktion
eine möglichst gute Reihenfolge (Permutation) einer Objektmenge suchen kann. Bei vielen Objekten
ist ein vollständiges Durchprobieren aller Permutationen (|M|!) nicht möglich.

## 2. Ziele

- Eine wiederverwendbare .NET-Library, die ausgehend von einer Startpermutation x0 durch
  wiederholte Sprünge und lokale Abstiege eine Permutation mit möglichst kleinem Funktionswert findet.
- Lokale Minima können verlassen werden; die Sprungstärke passt sich dem Suchverlauf an.
- Mutationsstrategie (wie wird gesprungen) und Sprungstärken-Strategie (wie weit wird gesprungen)
  sind unabhängig voneinander austauschbar.
- Die Library ist für teure, asynchrone Bewertungsfunktionen ausgelegt (Parallelität, Cache).

## 3. Glossar

| Begriff | Definition |
|---|---|
| Objektmenge M | Menge eindeutiger Objekte vom Typ `T`; jedes Objekt kommt genau einmal vor. |
| Permutation x | Konkrete Reihenfolge aller Objekte aus M. |
| Startpermutation x0 | Vom Aufrufer übergebene erste Permutation. |
| Bewertungsfunktion f | Blackbox `f(x) → double`; kleiner ist besser; negative Werte erlaubt. Gilt als deterministisch. |
| Bewertung y | Ergebnis `f(x)`. |
| Kandidat | Eine Permutation, die bewertet werden soll. |
| Nachbartausch | Vertauschen der Positionen i und i+1 (nicht zyklisch). |
| Nachbar | Permutation, die durch genau einen Nachbartausch entsteht. Jede Permutation hat \|M\| − 1 Nachbarn. |
| Lokales Minimum | Permutation, von der kein Nachbar eine kleinere Bewertung hat. |
| Lokaler Abstieg | Wiederholtes Übernehmen verbessernder Nachbarn, bis ein lokales Minimum erreicht ist. |
| Aktuelles Minimum | Das beste bisher erreichte lokale Minimum; Ausgangspunkt jedes Sprungs. |
| Sprung | Mutation des aktuellen Minimums mit der aktuellen Sprungstärke. Darf die Bewertung verschlechtern. |
| Sprungstärke | Anzahl der Mutationsschritte eines Sprungs. Bei der Standardmutation: Anzahl Nachbartausche. |
| Rückfall | Der Abstieg nach einem Sprung endet wieder genau beim aktuellen Minimum. |
| Fehlversuch | Sprung mit Abstieg, der kein strikt besseres Minimum liefert (Rückfall oder anderes Minimum). |
| Runde | Runde 1: Abstieg von x0. Jede weitere Runde: genau ein Sprung mit anschließendem Abstieg. |
| Lauf | Gesamte Optimierung von `RunAsync` bis Stopp, Abbruch oder Fehler. Eine Optimizer-Instanz führt genau einen Lauf aus. |
| Stopp | Reguläres Beenden eines Laufs über `Stop()`; liefert das Ergebnis. |
| Abbruch | Hartes Beenden über CancellationToken; endet mit `OperationCanceledException`. |
| Mutation(sstrategie) | Austauschbarer Algorithmus, der einen Sprung mit gegebener Stärke ausführt. |
| Sprungstärken-Strategie | Austauschbarer Algorithmus, der die Stärke des nächsten Sprungs aus den bisherigen Ergebnissen bestimmt. |
| Bewertungs-Cache | Speicher bereits bewerteter Permutationen samt Bewertung, mit Maximalgröße. |
| Globales Bestergebnis | Die Permutation mit der kleinsten jemals beobachteten Bewertung im Lauf. |

Hinweis zur Einordnung: Das Verfahren ist eine iterierte lokale Suche (*Iterated Local Search*),
kein genetischer Algorithmus (kein Crossover, keine Population über Generationen).

---

## 4. Funktionale Anforderungen

### FA-01 Optimierungsaufruf
ID: FA-01 · Status: abgenommen

Der Aufrufer erzeugt eine Optimizer-Instanz mit Konfiguration und startet einen Lauf mit
Startpermutation x0, Bewertungsfunktion f, optionalem Fortschrittsempfänger und optionalem CancellationToken.

Akzeptanzkriterien:
- f hat die Signatur `Func<IReadOnlyList<T>, CancellationToken, Task<double>>`.
- x0 wird als `IReadOnlyList<T>` übergeben.
- `RunAsync` ist asynchron und liefert `Task<OptimizationResult<T>>`.
- Die Library verändert die übergebene x0-Liste nicht.
- Eine Instanz führt genau einen Lauf aus; ein zweiter Aufruf von `RunAsync` wirft `InvalidOperationException`.

### FA-02 Validierung der Eingaben
ID: FA-02 · Status: abgenommen

Akzeptanzkriterien:
- x0 == null oder f == null → `ArgumentNullException`.
- x0 enthält doppelte Objekte (gemäß `EqualityComparer<T>.Default` oder optional übergebenem Comparer) → `ArgumentException`.
- MaxDegreeOfParallelism < 1 oder Cache-Maximalgröße < 1 → `ArgumentOutOfRangeException`.
- Mutationsstrategie == null oder Factory der Sprungstärken-Strategie == null → `ArgumentNullException`.
- Die Validierung erfolgt vor der ersten Bewertung.

### FA-03 Wurzel-Basismenge
ID: FA-03 · Status: entfallen (Baumsuche durch FA-18/FA-19 ersetzt)

### FA-04 Rekursive Expansion (expand-all-levels)
ID: FA-04 · Status: entfallen (Baumsuche durch FA-18/FA-19 ersetzt)

### FA-05 Globales Bestergebnis
ID: FA-05 · Status: abgenommen

Akzeptanzkriterien:
- Das globale Bestergebnis ist die Permutation mit der kleinsten jemals bewerteten Bewertung im Lauf,
  auch wenn sie während eines noch nicht abgeschlossenen Abstiegs gefunden wurde.
- Bei Gleichstand bleibt das bisherige Bestergebnis bestehen (nur echte Verbesserung ersetzt es).
- Das Bestergebnis wird über Runden hinweg beibehalten.

### FA-06 Äußere Schleife
ID: FA-06 · Status: abgenommen

Akzeptanzkriterien:
- Runde 1 ist der lokale Abstieg (FA-18) von x0. Das Ergebnis ist das erste aktuelle Minimum.
- Jede weitere Runde führt genau einen Sprung mit anschließendem Abstieg aus (FA-19).
- Es gibt kein Runden- oder Auswertungslimit; der Lauf endet ausschließlich durch Stopp (FA-07),
  Abbruch (FA-17) oder Fehler (FA-12).

### FA-07 Stopp über Stop()
ID: FA-07 · Status: abgenommen

Akzeptanzkriterien:
- Die Optimizer-Instanz bietet eine Methode `Stop()`, unabhängig vom CancellationToken.
- `Stop()` ist thread-sicher, von jedem Thread aufrufbar und idempotent.
- Nach `Stop()` werden keine neuen Bewertungen gestartet; bereits laufende Bewertungen werden
  zu Ende geführt (kein Abbruch über den Token an f) und noch berücksichtigt.
- Danach endet `RunAsync` regulär und liefert `OptimizationResult<T>` mit Bestergebnis, bester Bewertung und Statistik.
- x0 wird immer bewertet, damit ein Ergebnis existiert; ein `Stop()` vor oder während der ersten
  Bewertung liefert x0 als Ergebnis.
- Vor der Rückgabe wird eine Fortschrittsmeldung mit Anlass Stopped gesendet.

### FA-08 Bewertungs-Cache
ID: FA-08 · Status: abgenommen

Akzeptanzkriterien:
- Eine bereits bewertete Permutation wird nicht erneut bewertet, solange sie im Cache liegt.
- Der Cache hat eine konfigurierbare Maximalgröße; bei Überschreitung werden die am längsten nicht
  genutzten Einträge verworfen (LRU).
- Verworfene Permutationen werden bei erneutem Auftreten erneut bewertet.
- Das globale Bestergebnis bleibt unabhängig vom Cache erhalten.

Entfallen gegenüber 1.0: Zusammenführen gleichzeitiger Anfragen derselben Permutation. Gleichzeitig
bewertet werden nur noch verschiedene Nachbarn einer Permutation, der Fall kann nicht mehr auftreten.

### FA-09 Parallele Bewertung
ID: FA-09 · Status: abgenommen

Akzeptanzkriterien:
- Höchstens `MaxDegreeOfParallelism` Aufrufe von f laufen gleichzeitig.
- Parallel bewertet werden Nachbarn derselben Permutation während des Abstiegs (FA-18).
- Bei `MaxDegreeOfParallelism = 1` laufen alle Bewertungen sequenziell.
- Ist `MaxDegreeOfParallelism > 1`, muss f thread-sicher sein (Dokumentationspflicht, keine Prüfung).
- `RunAsync` blockiert den aufrufenden Thread nicht, auch wenn f synchron arbeitet.

### FA-10 Fortschrittsmeldungen
ID: FA-10 · Status: abgenommen

Akzeptanzkriterien:
- Fortschritt wird über einen optionalen `IProgress<OptimizationProgress<T>>` gemeldet.
- Meldung bei jedem neuen globalen Bestergebnis, am Ende jeder Runde, bei Stopp, bei Abbruch und bei ausgeschöpftem Suchraum.
- Jede Meldung enthält: Anlass (NewBest / RoundCompleted / Stopped / Cancelled / SearchSpaceExhausted),
  Rundennummer, beste Permutation (unveränderliche Kopie), beste Bewertung, Statistik (FA-11).
- Meldungen sind unveränderliche Snapshots.

### FA-11 Statistik
ID: FA-11 · Status: abgenommen

Akzeptanzkriterien:
- Anzahl der Aufrufe von f.
- Anzahl der Cache-Treffer.
- Anzahl abgeschlossener Runden.
- Verstrichene Laufzeit seit Start.

### FA-12 Fehler in der Bewertungsfunktion
ID: FA-12 · Status: abgenommen

Akzeptanzkriterien:
- Wirft f eine Exception, wird der Lauf beendet und die Exception an den Aufrufer weitergegeben.
- Weitere Bewertungen werden nicht mehr gestartet.
- Liefert f `double.NaN`, wird der Kandidat wie `+∞` behandelt (wird nie Bestergebnis).

### FA-13 Austauschbare Mutationsstrategie
ID: FA-13 · Status: abgenommen

Akzeptanzkriterien:
- Die Mutation wird über ein Interface `IMutationStrategy` konfiguriert und führt den Sprung aus (FA-19).
- Sie erhält die Ausgangspermutation und die Sprungstärke und liefert die gesprungene Permutation.
- Die Strategie arbeitet auf Indexpermutationen (`int[]`, Index i verweist auf x0[i]),
  damit sie unabhängig vom Objekttyp `T` ist.
- Die Library prüft, dass das Ergebnis eine gültige Permutation gleicher Länge ist; sonst
  `InvalidOperationException`.
- Die Strategie darf die übergebene Ausgangspermutation nicht verändern.

### FA-14 Standardmutation: Nachbartausch
ID: FA-14 · Status: abgenommen

Akzeptanzkriterien:
- Ein Sprung der Stärke t besteht aus t aufeinanderfolgenden Tauschen zweier zufälliger benachbarter
  Positionen (i, i+1), jeweils ausgehend vom Ergebnis des vorigen Tauschs.
- Nicht zyklisch: Positionen n−1 und 0 gelten nicht als benachbart.
- Tausche dürfen einander aufheben; t ist keine garantierte Entfernung.
- t < 1 → `ArgumentOutOfRangeException`.
- Bei |M| < 2 wird die Ausgangspermutation unverändert zurückgegeben.
- Zufall über `Random.Shared` (kein Seed).

### FA-15 Duplikate innerhalb einer Basismenge
ID: FA-15 · Status: entfallen (es gibt keine Basismengen mehr; Nachbarn sind immer verschieden)

### FA-16 Ausgeschöpfter Suchraum
ID: FA-16 · Status: abgenommen

Akzeptanzkriterien:
- Wurden alle |M|! Permutationen bewertet und liegen sie im Cache (nur möglich, wenn |M|! ≤ Cache-Maximalgröße),
  meldet die Library dies nach Ende der laufenden Runde einmalig über den Fortschritt
  (Anlass: SearchSpaceExhausted) und wartet ohne CPU-Last auf Stopp oder Abbruch.
- Bei |M| ≤ 1 gilt der Suchraum nach Bewertung von x0 als ausgeschöpft.

### FA-17 Harter Abbruch über CancellationToken
ID: FA-17 · Status: abgenommen

Akzeptanzkriterien:
- `RunAsync` akzeptiert optional einen CancellationToken.
- Wird er ausgelöst, erhalten laufende Bewertungen den Token; neue Bewertungen werden nicht gestartet.
- `RunAsync` endet mit `OperationCanceledException`; es wird kein Ergebnis zurückgegeben.
- Vor dem Werfen wird eine Fortschrittsmeldung mit Anlass Cancelled und dem Bestergebnis gesendet.
- Wurde vorher bereits `Stop()` aufgerufen und läuft das reguläre Beenden noch, hat der Abbruch Vorrang.

### FA-18 Lokaler Abstieg
ID: FA-18 · Status: abgenommen

Von einer Permutation aus wird das nächste lokale Minimum gesucht.

Akzeptanzkriterien:
- Geprüft werden die |M| − 1 Nachbarn in zufälliger Reihenfolge.
- Die erste gefundene strikte Verbesserung wird übernommen; danach beginnt die Prüfung von dort neu.
- Bei `MaxDegreeOfParallelism = P > 1` werden jeweils bis zu P Nachbarn gleichzeitig bewertet. Enthält
  diese Gruppe Verbesserungen, wird die beste davon übernommen.
- Der Abstieg endet, wenn kein Nachbar mehr strikt besser ist.
- Gleich gute Nachbarn werden nicht übernommen (sonst wären Endlosschleifen auf Plateaus möglich).

### FA-19 Sprung und Übernahme
ID: FA-19 · Status: abgenommen

Akzeptanzkriterien:
- Der Sprung geht immer vom aktuellen Minimum aus und nutzt Mutationsstrategie (FA-13) und aktuelle
  Sprungstärke (FA-20).
- Vom Ergebnis des Sprungs aus wird ein lokaler Abstieg ausgeführt, auch wenn der Sprung die Bewertung
  verschlechtert hat.
- Verglichen wird erst nach dem Abstieg: Nur ein strikt besseres Minimum wird aktuelles Minimum.
- Andernfalls startet der nächste Sprung erneut vom bisherigen aktuellen Minimum.
- Beispiel: Minimum 10, Sprung auf 15, Abstieg auf 7 → der nächste Sprung startet bei 7.

### FA-20 Austauschbare Sprungstärken-Strategie
ID: FA-20 · Status: abgenommen

Akzeptanzkriterien:
- Die Sprungstärke liefert eine Klasse, die das Interface `IJumpStrengthStrategy` implementiert.
- Nach jedem Sprung mit vollständigem Abstieg erhält sie genau eine Rückmeldung mit:
  - Ergebnis: `Improved` (strikt besseres Minimum), `ReturnedToSameMinimum` (Rückfall) oder
    `ReachedOtherMinimum` (anderes, nicht besseres Minimum),
  - Anzahl der Aufrufe von f in dieser Runde (ohne Cache-Treffer), damit auch kostenbasierte
    Strategien möglich sind.
- Konfiguriert wird eine Factory, die |M| erhält. Jeder Lauf bekommt eine eigene Strategie-Instanz, weil
  Strategien einen Zustand haben.
- Liefert die Factory null oder die Strategie eine Stärke < 1 → `InvalidOperationException`.
- Die Library ruft eine Strategie-Instanz nie gleichzeitig aus mehreren Threads auf.

### FA-21 Standardstrategie: adaptive Sprungstärke
ID: FA-21 · Status: abgenommen

Akzeptanzkriterien:
- Startwert: 3.
- Verbesserung: Stärke zurück auf den Startwert, alle Zähler zurück auf 0.
- 3 Rückfälle in Folge: Stärke × 1,5, aufgerundet (3 → 5 → 8 → 12).
- 10 Fehlversuche seit der letzten Änderung der Stärke: Stärke + 1.
- Treffen beide Regeln gleichzeitig zu, gilt nur die Rückfall-Regel.
- Jede Erhöhung setzt alle Zähler zurück; ein anderes Minimum unterbricht die Folge der Rückfälle.
- Die Stärke überschreitet nie eine Obergrenze. Standard: 4 · |M|, mindestens der Startwert.
- Startwert, Obergrenze, Faktor und beide Schwellen sind konfigurierbar.
- Ungültige Werte (Startwert < 1, Obergrenze < Startwert, Faktor ≤ 1, Schwelle < 1) → `ArgumentOutOfRangeException`.

Begründung der Obergrenze: Zwei Permutationen liegen höchstens |M|·(|M|−1)/2 Nachbartausche auseinander.
4 · |M| deckt das bis |M| = 9 vollständig ab. Bei größeren Mengen bleibt der Sprung lokal, statt zu einem
zufälligen Neustart zu werden. Die Zahlenwerte sind Startwerte und können nach Messungen angepasst werden.

---

## 5. Nicht-funktionale Anforderungen

### NFA-01 Zielplattform
ID: NFA-01 · Status: abgenommen

Akzeptanzkriterien:
- Target Framework `net10.0`.
- Keine externen NuGet-Abhängigkeiten in der Library.

### NFA-02 Speicherbedarf
ID: NFA-02 · Status: abgenommen

Akzeptanzkriterien:
- Speicherbedarf ohne Cache: O(P · |M|) mit P = `MaxDegreeOfParallelism`.
- Speicherbedarf des Caches: höchstens Cache-Maximalgröße · O(|M|).

### NFA-03 Thread-Sicherheit
ID: NFA-03 · Status: abgenommen

Akzeptanzkriterien:
- `Stop()` darf während eines laufenden `RunAsync` von beliebigen Threads aufgerufen werden.
- Mehrere parallele Läufe erfordern mehrere Optimizer-Instanzen; Instanzen teilen keinen veränderlichen
  Zustand, auch wenn sie dasselbe Options-Objekt verwenden.
- Die Standardmutation ist thread-sicher.

### NFA-04 Code-Konventionen
ID: NFA-04 · Status: abgenommen

Akzeptanzkriterien:
- Code-Kommentare ausschließlich auf Englisch.
- Öffentliche API mit XML-Dokumentation.
- Nullable Reference Types aktiviert.

### NFA-05 Testbarkeit
ID: NFA-05 · Status: abgenommen

Akzeptanzkriterien:
- Eigenes Testprojekt `TUtils.Common.Optimizer.Test` (MSTest, FluentAssertions, net10.0).
- Alle Akzeptanzkriterien aus FA-xx sind durch Tests abgedeckt, soweit automatisiert prüfbar.

---

## 6. Abgrenzung

- Kein Crossover, keine Population im Sinne klassischer genetischer Algorithmen.
- Kein globales Auswertungs- oder Zeitlimit (Begrenzung nur über Stopp und Abbruch).
- Kein reproduzierbarer Zufallsseed.
- Keine mehreren Sprünge pro Runde und kein Abstieg über den jeweils besten aller Nachbarn (E-25, E-26).
- Keine Garantie, das globale Minimum zu finden.
- Keine Optimierung anderer Lösungsräume als Permutationen.
- Keine Persistenz des Caches oder Fortsetzung beendeter Läufe.

---

## 7. Technischer Entwurf (Pflichtenheft)

### KOMP-01 Öffentliche API
ID: KOMP-01 · Status: abgenommen

```csharp
public sealed class PermutationOptimizer<T>
{
    public PermutationOptimizer(PermutationOptimizerOptions options, IEqualityComparer<T>? comparer = null);

    // Runs until Stop() (returns result), cancellation (throws OperationCanceledException) or an exception from f.
    public Task<OptimizationResult<T>> RunAsync(
        IReadOnlyList<T> x0,
        Func<IReadOnlyList<T>, CancellationToken, Task<double>> evaluate,
        IProgress<OptimizationProgress<T>>? progress = null,
        CancellationToken cancellationToken = default);

    // Graceful stop: no new evaluations, running ones complete, RunAsync returns the best result.
    public void Stop();
}

public sealed record PermutationOptimizerOptions
{
    public int MaxDegreeOfParallelism { get; init; } = Environment.ProcessorCount;
    public int CacheCapacity { get; init; } = 1_000_000;
    public IMutationStrategy JumpMutation { get; init; } = new AdjacentSwapMutation();
    // Receives |M|; called once per run because strategies are stateful.
    public Func<int, IJumpStrengthStrategy> CreateJumpStrength { get; init; } = AdaptiveJumpStrength.ForItemCount;
}

public interface IMutationStrategy
{
    // Must not modify parent. Must return a permutation of the same indices.
    int[] Mutate(ReadOnlySpan<int> parent, int steps);
}

public interface IJumpStrengthStrategy
{
    int Steps { get; }
    void Adapt(JumpResult result);
}

public sealed record JumpResult(JumpOutcome Outcome, long EvaluationCount);

public enum JumpOutcome { Improved, ReturnedToSameMinimum, ReachedOtherMinimum }

public sealed class AdaptiveJumpStrength : IJumpStrengthStrategy
{
    public AdaptiveJumpStrength(
        int maxSteps,
        int initialSteps = 3,
        int returnsBeforeGrowth = 3,
        double growthFactor = 1.5,
        int failuresBeforeIncrement = 10);

    public static AdaptiveJumpStrength ForItemCount(int itemCount);
}

public sealed record OptimizationResult<T>(
    IReadOnlyList<T> BestPermutation,
    double BestValue,
    OptimizationStatistics Statistics);

public sealed record OptimizationProgress<T>(
    ProgressReason Reason,
    long Round,
    IReadOnlyList<T> BestPermutation,
    double BestValue,
    OptimizationStatistics Statistics);

public sealed record OptimizationStatistics(
    long EvaluationCount, long CacheHitCount, long CompletedRounds, TimeSpan Elapsed);

public enum ProgressReason { NewBest, RoundCompleted, Stopped, Cancelled, SearchSpaceExhausted }
```

### KOMP-02 Interne Komponenten
ID: KOMP-02 · Status: abgenommen

| Komponente | Verantwortung |
|---|---|
| `IteratedLocalSearch` | Ablauf eines Laufs: Abstieg von x0, danach Sprung, Abstieg, Übernahme und Rückmeldung an die Sprungstärken-Strategie (FA-06, FA-16, FA-19, FA-20). |
| `LocalDescent` | Lokaler Abstieg über Nachbartausche (FA-18). |
| `Evaluator` | Bewertung über Cache und f, begrenzte Parallelität, Mapping Index → `T`, NaN-Behandlung (FA-09, FA-12). |
| `EvaluationCache` | Thread-sicherer LRU-Cache (FA-08). |
| `PermutationKey` | Unveränderliches `int[]` mit struktureller Gleichheit und vorberechnetem Hash. |
| `RunState` | Globales Bestergebnis, Statistik, Fortschrittsmeldungen (FA-05, FA-10, FA-11). |
| `StopSignal` | Stopp-Signal, das abgefragt und abgewartet werden kann (FA-07, FA-16). |
| `AdjacentSwapMutation` | Standardmutation (FA-14), öffentlich. |
| `AdaptiveJumpStrength` | Standard-Sprungstärken-Strategie (FA-21), öffentlich. |

Stopp-Mechanik: `Stop()` löst intern ein eigenes Stopp-Signal aus, das nur das Starten neuer
Bewertungen verhindert. Es wird nicht mit dem an f übergebenen Token verknüpft.

### KOMP-03 Projektstruktur
ID: KOMP-03 · Status: abgenommen

- `C:\git\TUtils.Common\source\TUtils.Common.Optimizer\TUtils.Common.Optimizer.csproj`, Namespace `TUtils.Common.Optimizer`
- Eigenes NuGet-Paket `TUtils2.Common.Optimizer`, ohne Paketabhängigkeiten (E-27).
- `C:\git\TUtils.Common\source\TUtils.Common.Optimizer.Test\`
- Beide Projekte in `TUtils3.sln`.

---

## 8. Testplan

| ID | Prüft | Beschreibung |
|---|---|---|
| TST-01 | FA-02 | Ungültige Eingaben werfen die spezifizierten Exceptions. |
| TST-02 | FA-03 | entfallen |
| TST-03 | FA-04 | entfallen |
| TST-04 | FA-05/06/07/18 | Bewertung = Anzahl Inversionen, \|M\| = 8: Bereits der erste Abstieg endet bei der sortierten Permutation (Wert 0); nach Stop() liefert RunAsync sie zurück. |
| TST-05 | FA-07 | Stop() während laufender Bewertungen: diese werden fertig ausgeführt und berücksichtigt, keine neuen gestartet, Ergebnis regulär zurückgegeben. |
| TST-06 | FA-07 | Stop() vor RunAsync → Ergebnis ist x0 mit genau einer Bewertung. |
| TST-07 | FA-17 | Token-Abbruch → `OperationCanceledException`; letzte Meldung hat Anlass Cancelled. |
| TST-08 | FA-08 | f wird pro Permutation höchstens einmal aufgerufen (Cache groß genug). |
| TST-09 | FA-08 | Bei kleiner Cache-Kapazität werden verdrängte Permutationen erneut bewertet; zuletzt genutzte bleiben erhalten. |
| TST-10 | FA-09 | Maximal gemessene Gleichzeitigkeit ≤ MaxDegreeOfParallelism. |
| TST-11 | FA-12 | Exception in f wird weitergegeben; NaN wird nie Bestergebnis. |
| TST-12 | FA-13 | Ungültige Mutation (falsche Länge / Duplikat) → `InvalidOperationException`. |
| TST-13 | FA-14 | t = 1: genau zwei benachbarte Positionen vertauscht; nie (0, n−1). |
| TST-14 | FA-16 | \|M\| = 3: nach 6 Bewertungen Meldung SearchSpaceExhausted, keine weiteren Aufrufe; Stop() liefert Ergebnis. |
| TST-15 | FA-01 | Zweiter Aufruf von RunAsync → `InvalidOperationException`. |
| TST-16 | FA-19 | Minimum 10, Sprung auf 15, Abstieg auf 7 → der nächste Sprung startet bei 7. |
| TST-17 | FA-19 | Ein nicht besseres Minimum wird nicht übernommen; der nächste Sprung startet vom bisherigen Minimum. |
| TST-18 | FA-18 | P = 1: Die erste Verbesserung wird übernommen; das Ergebnis des Abstiegs ist ein lokales Minimum. |
| TST-19 | FA-20 | Die Strategie erhält für jeden der drei Ausgänge die richtige Rückmeldung samt Anzahl der Aufrufe von f; ihre Stärke erreicht die Mutation. |
| TST-20 | FA-20 | Factory liefert null oder Stärke < 1 → `InvalidOperationException`; jeder Lauf erhält eine eigene Instanz. |
| TST-21 | FA-21 | Alle Regeln der adaptiven Sprungstärke einschließlich Obergrenze, Zurücksetzen und Vorrang. |
| TST-22 | FA-09 | RunAsync kehrt bei synchronem f sofort zurück, sodass der Aufrufer Stop() aufrufen kann. |
| TST-23 | FA-19/21 | Rundreise-Problem mit 8 Orten und mehreren lokalen Minima: Das per Vollsuche bestimmte Optimum wird gefunden, ohne den Suchraum im Cache auszuschöpfen. |

---

## 9. Umsetzungsschritte

1. `IJumpStrengthStrategy`, `AdaptiveJumpStrength` + Tests.
2. `IMutationStrategy` und `AdjacentSwapMutation` auf Sprungstärke umstellen + Tests.
3. `EvaluationCache`, `Evaluator`, `StopSignal` anpassen + Tests.
4. `LocalDescent`, `IteratedLocalSearch`, `PermutationOptimizer<T>` + Tests.
5. `CandidateTreeEnumerator`, `BatchSize` und `Depth` entfernen.
6. XML-Doku, README.
