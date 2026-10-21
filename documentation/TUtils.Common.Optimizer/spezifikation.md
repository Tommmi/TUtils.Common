# TUtils.Common.Optimizer – Anforderungsspezifikation (FREIGEGEBEN)

Status: **Freigegeben** – alle Anforderungen vom User abgenommen. Änderungen erfolgen über einen neuen Entwurf (`spezifikation-entwurf.md`).
Version: 1.0 (freigegeben am 2026-10-21)

ID-Schema:
- `FA-nn` – funktionale Anforderung
- `NFA-nn` – nicht-funktionale Anforderung
- `KOMP-nn` – Komponente (Pflichtenheft / technischer Entwurf)
- `TST-nn` – Testfall

Jede Anforderung hat einen Abnahmestatus: `offen` | `abgenommen` | `abgelehnt`.

---

## 1. Ausgangslage

Es existiert keine Library in TUtils.Common, mit der man für eine Blackbox-Bewertungsfunktion
eine möglichst gute Reihenfolge (Permutation) einer Objektmenge suchen kann. Bei vielen Objekten
ist ein vollständiges Durchprobieren aller Permutationen (|M|!) nicht möglich.

## 2. Ziele

- Eine wiederverwendbare .NET-Library, die ausgehend von einer Startpermutation x0 durch
  wiederholte Mutation und Bewertung eine Permutation mit möglichst kleinem Funktionswert findet.
- Die Mutationsstrategie ist austauschbar.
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
| Basismenge B | Liste von `BatchSize` Kandidaten: Elternpermutation + `BatchSize − 1` Mutationen davon. |
| BatchSize n | Konfigurierbare Größe einer Basismenge. |
| Rekursionstiefe R | Konfigurierbare Anzahl der Ebenen unterhalb der Wurzel-Basismenge. R = 0: nur die Wurzel-Basismenge. |
| Ebene d | Tiefe im Suchbaum; Ebene 0 = Wurzel-Basismenge. |
| Runde | Ein vollständiger Durchlauf über alle Ebenen 0..R ausgehend von einer Startpermutation (Spezifikation Schritt 1–3). |
| Äußere Schleife | Wiederholung von Runden; das global beste Ergebnis wird Startpermutation der nächsten Runde (Spezifikation Schritt 4). |
| Lauf | Gesamte Optimierung von `RunAsync` bis Stopp, Abbruch oder Fehler. Eine Optimizer-Instanz führt genau einen Lauf aus. |
| Stopp | Reguläres Beenden eines Laufs über `Stop()`; liefert das Ergebnis. |
| Abbruch | Hartes Beenden über CancellationToken; endet mit `OperationCanceledException`. |
| Mutation(sstrategie) | Austauschbarer Algorithmus, der aus einer Elternpermutation Varianten erzeugt. |
| Mutationsschritte t | Anzahl aufeinanderfolgender Nachbartausche der Standardmutation pro Variante. |
| Nachbartausch | Vertauschen der Positionen i und i+1 (nicht zyklisch). |
| Bewertungs-Cache | Speicher bereits bewerteter Permutationen samt Bewertung, mit Maximalgröße. |
| Globales Bestergebnis | Die Permutation mit der kleinsten jemals beobachteten Bewertung im Lauf. |

Hinweis zur Einordnung: Das Verfahren wird umgangssprachlich als „genetischer Algorithmus“
bezeichnet. Fachlich ist es eine mutationsbasierte Baum-/lokale Suche (kein Crossover,
keine Population über Generationen).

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
- BatchSize < 1, R < 0, Mutationsschritte t < 1, MaxDegreeOfParallelism < 1, Cache-Maximalgröße < 1 → `ArgumentOutOfRangeException`.
- Die Validierung erfolgt vor der ersten Bewertung.

### FA-03 Wurzel-Basismenge
ID: FA-03 · Status: abgenommen

Akzeptanzkriterien:
- Die Wurzel-Basismenge einer Runde besteht aus der Startpermutation der Runde als erstem Element
  und `BatchSize − 1` Mutationen davon.
- Bei BatchSize = 1 besteht sie nur aus der Startpermutation.
- Alle Elemente werden bewertet (unter Beachtung von FA-08 Cache).

### FA-04 Rekursive Expansion (expand-all-levels)
ID: FA-04 · Status: abgenommen

Akzeptanzkriterien:
- Für jeden Kandidaten der Ebene d (d < R) wird eine Kind-Basismenge erzeugt:
  Elternkandidat + `BatchSize − 1` Mutationen des Elternkandidaten.
- Expandiert werden in Ebene d+1 nur die neu erzeugten Mutationen, nicht der erneut enthaltene
  Elternkandidat (dieser wurde bereits expandiert).
- Die Expansion ist unabhängig von den Bewertungen (alle Kandidaten werden expandiert, nicht nur die besten).
- Bei R = 0 findet keine Expansion statt.
- Neu erzeugte Mutationen pro Runde: `(n−1) + Σ_{d=1..R} n·(n−1)^d` (zzgl. 1 für die Startpermutation).

### FA-05 Globales Bestergebnis
ID: FA-05 · Status: abgenommen

Akzeptanzkriterien:
- Das globale Bestergebnis ist die Permutation mit der kleinsten jemals bewerteten Bewertung im Lauf.
- Bei Gleichstand bleibt das bisherige Bestergebnis bestehen (nur echte Verbesserung ersetzt es).
- Das Bestergebnis wird über Runden hinweg beibehalten.

### FA-06 Äußere Schleife
ID: FA-06 · Status: abgenommen

Akzeptanzkriterien:
- Nach Abschluss einer Runde wird das globale Bestergebnis zur Startpermutation der nächsten Runde.
- Gab es keine Verbesserung, startet die nächste Runde mit derselben Startpermutation (neue Zufallsmutationen).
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
- Wird eine Permutation gleichzeitig mehrfach angefordert, wird f trotzdem nur einmal aufgerufen.
- Der Cache hat eine konfigurierbare Maximalgröße; bei Überschreitung werden die am längsten nicht
  genutzten Einträge verworfen (LRU).
- Verworfene Permutationen werden bei erneutem Auftreten erneut bewertet.
- Das globale Bestergebnis bleibt unabhängig vom Cache erhalten.

### FA-09 Parallele Bewertung
ID: FA-09 · Status: abgenommen

Akzeptanzkriterien:
- Höchstens `MaxDegreeOfParallelism` Aufrufe von f laufen gleichzeitig.
- Bei `MaxDegreeOfParallelism = 1` laufen alle Bewertungen sequenziell.
- Ist `MaxDegreeOfParallelism > 1`, muss f thread-sicher sein (Dokumentationspflicht, keine Prüfung).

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
- Die Mutation wird über ein Interface `IMutationStrategy` konfiguriert.
- Die Strategie arbeitet auf Indexpermutationen (`int[]`, Index i verweist auf x0[i]),
  damit sie unabhängig vom Objekttyp `T` ist.
- Die Strategie erzeugt eine Variante aus einer Elternpermutation; die Library ruft sie
  `BatchSize − 1`-mal pro Basismenge auf.
- Die Library prüft, dass das Ergebnis eine gültige Permutation gleicher Länge ist; sonst
  `InvalidOperationException`.
- Die Strategie darf die übergebene Elternpermutation nicht verändern.

### FA-14 Standardmutation: Nachbartausch
ID: FA-14 · Status: abgenommen

Akzeptanzkriterien:
- Eine Variante entsteht durch t aufeinanderfolgende Tausche zweier zufälliger benachbarter
  Positionen (i, i+1), jeweils ausgehend vom Ergebnis des vorigen Tauschs.
- Nicht zyklisch: Positionen n−1 und 0 gelten nicht als benachbart.
- t ist konfigurierbar (Standardwert: 1).
- Bei |M| < 2 wird die Elternpermutation unverändert zurückgegeben.
- Zufall über `Random.Shared` (kein Seed).

### FA-15 Duplikate innerhalb einer Basismenge
ID: FA-15 · Status: abgenommen

Akzeptanzkriterien:
- Doppelte Kandidaten in einer Basismenge werden akzeptiert (keine Nachgenerierung).
- Durch den Cache (FA-08) führen sie nicht zu zusätzlichen Aufrufen von f.

### FA-16 Ausgeschöpfter Suchraum
ID: FA-16 · Status: abgenommen

Akzeptanzkriterien:
- Wurden alle |M|! Permutationen bewertet und liegen sie im Cache (nur möglich, wenn |M|! ≤ Cache-Maximalgröße),
  meldet die Library dies einmalig über den Fortschritt (Anlass: SearchSpaceExhausted) und wartet ohne
  CPU-Last auf Stopp oder Abbruch.
- Bei |M| ≤ 1 gilt der Suchraum nach Bewertung von x0 als ausgeschöpft.

### FA-17 Harter Abbruch über CancellationToken
ID: FA-17 · Status: abgenommen

Akzeptanzkriterien:
- `RunAsync` akzeptiert optional einen CancellationToken.
- Wird er ausgelöst, erhalten laufende Bewertungen den Token; neue Bewertungen werden nicht gestartet.
- `RunAsync` endet mit `OperationCanceledException`; es wird kein Ergebnis zurückgegeben.
- Vor dem Werfen wird eine Fortschrittsmeldung mit Anlass Cancelled und dem Bestergebnis gesendet.
- Wurde vorher bereits `Stop()` aufgerufen und läuft das reguläre Beenden noch, hat der Abbruch Vorrang.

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
- Der Suchbaum wird nicht vollständig im Speicher gehalten; Kandidaten werden lazy (Tiefensuche) erzeugt.
- Speicherbedarf ohne Cache: O(R · n · |M|).
- Speicherbedarf des Caches: höchstens Cache-Maximalgröße · O(|M|).

### NFA-03 Thread-Sicherheit
ID: NFA-03 · Status: abgenommen

Akzeptanzkriterien:
- `Stop()` darf während eines laufenden `RunAsync` von beliebigen Threads aufgerufen werden.
- Mehrere parallele Läufe erfordern mehrere Optimizer-Instanzen; Instanzen teilen keinen veränderlichen Zustand.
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
- Kein globales Auswertungs- oder Zeitlimit (Begrenzung nur über BatchSize, R, Stopp und Abbruch).
- Kein reproduzierbarer Zufallsseed.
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
    public int BatchSize { get; init; } = 10;
    public int Depth { get; init; } = 1;
    public int MaxDegreeOfParallelism { get; init; } = Environment.ProcessorCount;
    public int CacheCapacity { get; init; } = 1_000_000;
    public IMutationStrategy Mutation { get; init; } = new AdjacentSwapMutation(steps: 1);
}

public interface IMutationStrategy
{
    // Must not modify parent. Must return a permutation of the same indices.
    int[] Mutate(ReadOnlySpan<int> parent);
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
| `PermutationKey` | Unveränderliches `int[]` mit struktureller Gleichheit und vorberechnetem Hash. |
| `CandidateTreeEnumerator` | Lazy Tiefensuche über alle Kandidaten einer Runde (FA-03, FA-04). |
| `EvaluationCache` | Thread-sicherer LRU-Cache inkl. Zusammenführung gleichzeitiger Anfragen (FA-08). |
| `Evaluator` | Begrenzte Parallelität, Mapping Index → `T`, NaN-Behandlung, Stopp-/Abbruchlogik (FA-07, FA-09, FA-12, FA-17). |
| `RunState` | Globales Bestergebnis, Statistik, Fortschrittsmeldungen (FA-05, FA-10, FA-11). |
| `AdjacentSwapMutation` | Standardmutation (FA-14). |

Stopp-Mechanik: `Stop()` löst intern ein eigenes Stopp-Signal aus, das nur das Starten neuer
Bewertungen verhindert. Es wird nicht mit dem an f übergebenen Token verknüpft.

### KOMP-03 Projektstruktur
ID: KOMP-03 · Status: abgenommen

- `C:\git\TUtils.Common\source\TUtils.Common.Optimizer\TUtils.Common.Optimizer.csproj`, Namespace `TUtils.Common.Optimizer`
- Kein eigenes NuGet-Paket (E-21).
- `C:\git\TUtils.Common\source\TUtils.Common.Optimizer.Test\`
- Beide Projekte in `TUtils3.sln`.

---

## 8. Testplan

| ID | Prüft | Beschreibung |
|---|---|---|
| TST-01 | FA-02 | Ungültige Eingaben werfen die spezifizierten Exceptions. |
| TST-02 | FA-03 | R = 0: erste Bewertung ist x0; pro Runde höchstens n Kandidaten. |
| TST-03 | FA-04 | Anzahl erzeugter Mutationen pro Runde entspricht der Formel (Zähl-Mutation). |
| TST-04 | FA-05/06/07 | Bewertung = Anzahl Inversionen; bei \|M\| = 8 wird die sortierte Permutation (Wert 0) gefunden; nach Stop() liefert RunAsync sie zurück. |
| TST-05 | FA-07 | Stop() während laufender Bewertungen: diese werden fertig ausgeführt, keine neuen gestartet, Ergebnis regulär zurückgegeben. |
| TST-06 | FA-07 | Stop() vor RunAsync → Ergebnis ist x0 mit genau einer Bewertung. |
| TST-07 | FA-17 | Token-Abbruch → `OperationCanceledException`; letzte Meldung hat Anlass Cancelled. |
| TST-08 | FA-08 | f wird pro Permutation höchstens einmal aufgerufen (Cache groß genug). |
| TST-09 | FA-08 | Bei kleiner Cache-Kapazität werden verdrängte Permutationen erneut bewertet. |
| TST-10 | FA-09 | Maximal gemessene Gleichzeitigkeit ≤ MaxDegreeOfParallelism. |
| TST-11 | FA-12 | Exception in f wird weitergegeben; NaN wird nie Bestergebnis. |
| TST-12 | FA-13 | Ungültige Mutation (falsche Länge / Duplikat) → `InvalidOperationException`. |
| TST-13 | FA-14 | t = 1: genau zwei benachbarte Positionen vertauscht; nie (0, n−1). |
| TST-14 | FA-16 | \|M\| = 3: nach 6 Bewertungen Meldung SearchSpaceExhausted, keine weiteren Aufrufe; Stop() liefert Ergebnis. |
| TST-15 | FA-01 | Zweiter Aufruf von RunAsync → `InvalidOperationException`. |

---

## 9. Umsetzungsschritte (nach Abnahme)

1. Projekte anlegen, in `TUtils3.sln` aufnehmen.
2. `PermutationKey`, `AdjacentSwapMutation` + Tests.
3. `EvaluationCache` + Tests.
4. `CandidateTreeEnumerator` + Tests.
5. `PermutationOptimizer<T>` (Evaluator, RunState, Fortschritt, Stop, Abbruch) + Tests.
6. XML-Doku, README-Abschnitt.
