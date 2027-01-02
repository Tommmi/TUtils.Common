using System;

namespace TUtils.Common;

/// <summary>Generates an indexed table and its typed filters from the public properties of a row type.</summary>
/// <typeparam name="TRow">The type of the rows stored in the table.</typeparam>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class IndexedTableAttribute<TRow> : Attribute where TRow : notnull
{
}
