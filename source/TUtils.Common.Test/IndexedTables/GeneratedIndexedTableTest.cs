#nullable enable

using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace TUtils.Common.Test.IndexedTables;

public sealed record Town(string City, string Street, string HouseNumber, string PostalCode);

public sealed record ClientAdressLine(string Vorname, string Nachname, Town? City);

[IndexedTable<ClientAdressLine>]
public sealed partial class ClientAdressTable { }

internal sealed record AccountRow(string Name, int Code)
{
    internal int AccountCodeReadsRemaining { get; set; } = int.MaxValue;

    public int AccountCode
    {
        get
        {
            if (AccountCodeReadsRemaining == 0)
            {
                throw new InvalidOperationException("The account code is unavailable.");
            }

            AccountCodeReadsRemaining--;
            return Code;
        }
    }

    public bool Equals(AccountRow? other) => other is not null && Name == other.Name;

    public override int GetHashCode() => Name.GetHashCode();
}

[IndexedTable<AccountRow>]
internal sealed partial class AccountTable { }

internal sealed class LookupCode(string text) : IEquatable<LookupCode>
{
    private string Text { get; } = text;

    public bool Equals(LookupCode? other) =>
        other is not null && StringComparer.OrdinalIgnoreCase.Equals(Text, other.Text);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Text);
}

internal sealed class LookupRow(LookupCode code, int? area, string office = "Main")
{
    internal int KeyReads { get; private set; }

    public LookupCode Code => ReadKey(code);
    public int? Area => ReadKey(area);
    public string Office { get; } = office;

    private TKey ReadKey<TKey>(TKey value)
    {
        KeyReads++;
        return value;
    }
}

[IndexedTable<LookupRow>]
internal sealed partial class LookupTable { }

[TestClass]
public class GeneratedIndexedTableTest
{
    [TestMethod]
    public void NamedAndCombinedLookupsUsePropertyValues()
    {
        var address = new Town("Berlin", "Main Street", "5", "10115");
        var annaMeyer = new ClientAdressLine("Anna", "Meyer", address);
        var annaKlein = new ClientAdressLine("Anna", "Klein", address with { HouseNumber = "7" });
        var benMeyer = new ClientAdressLine("Ben", "Meyer", null);
        var table = new ClientAdressTable();
        table.Insert(annaMeyer);
        table.Insert(annaKlein);
        table.Insert(benMeyer);

        var firstName = ClientAdressFilter.ByVorname("Anna");
        var bothNames = firstName.AndNachname("Meyer");
        Assert.ThrowsExactly<ArgumentException>(() => firstName.AndVorname("Ben"));

        CollectionAssert.AreEquivalent(new[] { annaMeyer, annaKlein }, table.FindByVorname(vorname: "Anna").ToArray());
        CollectionAssert.AreEqual(new[] { annaMeyer }, table.Find(bothNames).ToArray());
        CollectionAssert.AreEquivalent(new[] { annaMeyer, annaKlein }, table.Find(firstName).ToArray());
        CollectionAssert.AreEqual(new[] { annaMeyer }, table.FindByCity(address with { }).ToArray());
    }

    [TestMethod]
    public void InsertRejectsEqualColumnValuesAndRemoveAcceptsAnEquivalentInstance()
    {
        var storedRow = new LookupRow(new LookupCode("AB"), null);
        var duplicate = new LookupRow(new LookupCode("ab"), null);
        var table = new LookupTable();
        table.Insert(storedRow);
        var filter = LookupFilter.ByArea(null).AndCode(new LookupCode("ab"));
        _ = table.Find(filter);

        Assert.ThrowsExactly<InvalidOperationException>(() => table.Insert(duplicate));
        Assert.AreSame(storedRow, table.GetAllRows().Single());
        Assert.AreSame(storedRow, table.Find(filter).Single());

        table.Remove(duplicate);
        Assert.IsFalse(table.GetAllRows().Any());
        Assert.IsFalse(table.Find(filter).Any());
    }

    [TestMethod]
    public void UpsertInsertsMissingRowsAndReplacesTheStoredInstance()
    {
        var first = new LookupRow(new LookupCode("AB"), null);
        var replacement = new LookupRow(new LookupCode("ab"), null);
        var filter = LookupFilter.ByCode(new LookupCode("AB")).AndArea(null);
        var table = new LookupTable();
        _ = table.FindByArea(null);
        _ = table.Find(filter);

        table.Upsert(first);
        var snapshot = table.Find(filter);
        table.Upsert(replacement);

        Assert.AreSame(replacement, table.GetAllRows().Single());
        Assert.AreSame(replacement, table.FindByArea(null).Single());
        Assert.AreSame(replacement, table.Find(filter).Single());
        Assert.AreSame(replacement, table.Find(filter.AndOffice("Main")).Single());
        Assert.AreSame(first, snapshot.Single());

        table.Remove(first);
        Assert.IsFalse(table.Find(filter).Any());
    }

    [TestMethod]
    public void IndexKeepsDistinctKeysEvenWhenTheRowTypeConsidersThemEqual()
    {
        var table = new AccountTable();
        _ = table.FindByName("Anna");
        table.Insert(new AccountRow("Anna", 42));
        table.Insert(new AccountRow("Anna", 43));

        CollectionAssert.AreEquivalent(new[] { 42, 43 }, table.FindByName("Anna").Select(row => row.Code).ToArray());
        Assert.AreEqual(2, table.RemoveWhere(AccountFilter.ByName("Anna")));
        Assert.IsFalse(table.GetAllRows().Any());
    }

    [TestMethod]
    public void CompositeIndexIsCreatedOnDemandAndReusedAcrossFilterOrders()
    {
        var first = new LookupRow(new LookupCode("AB"), 7);
        var second = new LookupRow(new LookupCode("CD"), 7);
        var table = new LookupTable();
        table.Insert(first);
        table.Insert(second);
        Assert.AreEqual(4, first.KeyReads + second.KeyReads);
        _ = table.FindByArea(7);

        var filter = LookupFilter.ByArea(7).AndCode(new LookupCode("ab"));
        CollectionAssert.AreEqual(new[] { first }, table.Find(filter).ToArray());
        int keyReads = first.KeyReads + second.KeyReads;

        var reversed = LookupFilter.ByCode(new LookupCode("cd")).AndArea(7);
        CollectionAssert.AreEqual(new[] { second }, table.Find(reversed).ToArray());
        Assert.IsFalse(table.Find(LookupFilter.ByArea(null).AndCode(new LookupCode("ab"))).Any());
        Assert.AreEqual(keyReads, first.KeyReads + second.KeyReads);
    }

    [TestMethod]
    public void CompositeIndexCreatedOnAnEmptyTableTracksMutations()
    {
        var table = new LookupTable();
        var code = new LookupCode("AB");
        var filter = LookupFilter.ByCode(code).AndArea(null);
        Assert.IsFalse(table.Find(filter).Any());

        var first = new LookupRow(code, null, "East");
        var second = new LookupRow(code, null, "West");
        table.Insert(first);
        table.Insert(second);
        int keyReadsAfterInsert = first.KeyReads + second.KeyReads;
        CollectionAssert.AreEquivalent(new[] { first, second }, table.Find(filter).ToArray());
        Assert.AreEqual(keyReadsAfterInsert, first.KeyReads + second.KeyReads);

        table.Remove(first);
        CollectionAssert.AreEqual(new[] { second }, table.Find(filter).ToArray());
        Assert.AreEqual(1, table.RemoveWhere(filter));
        Assert.IsFalse(table.Find(filter).Any());
    }

    [TestMethod]
    public void NullCriterionRemovesOnlyMatchingRowsAndUpdatesExistingIndexes()
    {
        var annaWithoutCity = new ClientAdressLine("Anna", "Meyer", null);
        var benWithoutCity = new ClientAdressLine("Ben", "Meyer", null);
        var annaWithCity = new ClientAdressLine("Anna", "Meyer", new Town("Berlin", "Main Street", "5", "10115"));
        var table = new ClientAdressTable();
        table.Insert(annaWithoutCity);
        table.Insert(benWithoutCity);
        table.Insert(annaWithCity);

        var filter = ClientAdressFilter.ByCity(null).AndVorname("Anna");
        var snapshot = table.FindByNachname("Meyer");
        CollectionAssert.AreEquivalent(new[] { annaWithoutCity, benWithoutCity }, table.FindByCity(null).ToArray());
        CollectionAssert.AreEqual(new[] { annaWithoutCity }, table.Find(filter).ToArray());

        Assert.AreEqual(1, table.RemoveWhere(filter));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.RemoveWhere(null!));
        CollectionAssert.AreEqual(new[] { benWithoutCity }, table.FindByCity(null).ToArray());
        CollectionAssert.AreEquivalent(new[] { benWithoutCity, annaWithCity }, table.FindByNachname("Meyer").ToArray());
        CollectionAssert.AreEquivalent(new[] { annaWithoutCity, benWithoutCity, annaWithCity }, snapshot.ToArray());
    }

    [TestMethod]
    public void TablesKeepSeparateRowsAndCanBeReusedAfterClear()
    {
        var row = new ClientAdressLine("Anna", "Meyer", null);
        var otherRow = row with { Vorname = "Ben" };
        var first = new ClientAdressTable();
        var second = new ClientAdressTable();
        first.Insert(row);
        Assert.ThrowsExactly<InvalidOperationException>(() => first.Insert(row with { }));
        second.Insert(otherRow);
        var filter = ClientAdressFilter.ByNachname("Meyer").AndCity(null).AndVorname("Anna");

        CollectionAssert.AreEqual(new[] { row }, first.Find(filter).ToArray());
        Assert.IsFalse(second.Find(filter).Any());
        var otherFilter = ClientAdressFilter.ByVorname("Ben").AndCity(null).AndNachname("Meyer");
        CollectionAssert.AreEqual(new[] { otherRow }, second.Find(otherFilter).ToArray());

        first.Clear();
        Assert.IsFalse(first.Find(filter).Any());
        first.Insert(row);
        CollectionAssert.AreEqual(new[] { row }, first.Find(filter).ToArray());
        first.Remove(row with { });
        Assert.IsFalse(first.GetAllRows().Any());
        CollectionAssert.AreEqual(new[] { otherRow }, second.Find(otherFilter).ToArray());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RemovingTheLastRowReleasesItsIndexKey(bool useCompositeIndex)
    {
        var table = new ClientAdressTable();
        WeakReference cityKey = InsertAndRemoveWithTransientKey(table, useCompositeIndex);

        GC.Collect();
        Assert.IsFalse(cityKey.IsAlive);
        GC.KeepAlive(table);
    }

    [TestMethod]
    public void FailedIndexUpdateDoesNotLeavePartialInsert()
    {
        var existingRow = new AccountRow("Anna", 42);
        var table = new AccountTable();
        table.Insert(existingRow);
        _ = table.FindByName("Anna");
        var filter = AccountFilter.ByName("Anna").AndAccountCode(42);
        _ = table.Find(filter);

        var invalidRow = new AccountRow("Ben", 102) { AccountCodeReadsRemaining = 1 };
        Assert.ThrowsExactly<InvalidOperationException>(() => table.Insert(invalidRow));

        CollectionAssert.AreEqual(new[] { existingRow }, table.GetAllRows().ToArray());
        Assert.IsFalse(table.FindByName("Ben").Any());
        CollectionAssert.AreEqual(new[] { existingRow }, table.Find(filter).ToArray());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference InsertAndRemoveWithTransientKey(ClientAdressTable table, bool useCompositeIndex)
    {
        var city = new Town("Berlin", "Main Street", "5", "10115");
        table.Insert(new ClientAdressLine("Anna", "Meyer", city));
        var filter = ClientAdressFilter.ByCity(city);
        table.RemoveWhere(useCompositeIndex ? filter.AndVorname("Anna") : filter);
        return new WeakReference(city);
    }
}
