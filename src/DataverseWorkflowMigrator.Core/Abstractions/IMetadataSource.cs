using System;
using System.Collections.Generic;

namespace DataverseWorkflowMigrator.Core.Abstractions
{
    /// <summary>Kinds of columns that change how a value is written in a flow.</summary>
    public enum ColumnKind
    {
        Other,
        String,
        Integer,
        Decimal,
        Double,
        Money,
        Boolean,
        DateTime,
        Choice,
        State,
        Status,
        Lookup,
        Owner,
        Customer,
        PrimaryKey,
    }

    /// <summary>A column of a table, as plain data.</summary>
    public sealed class ColumnInfo
    {
        public ColumnInfo(string logicalName, ColumnKind kind, IEnumerable<string>? targets = null, IDictionary<string, string>? navigationProperties = null)
        {
            LogicalName = logicalName;
            Kind = kind;
            Targets = new List<string>(targets ?? Array.Empty<string>());
            NavigationProperties = new Dictionary<string, string>(navigationProperties ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
        }

        public string LogicalName { get; }
        public ColumnKind Kind { get; }

        /// <summary>Tables a lookup can point to.</summary>
        public IReadOnlyList<string> Targets { get; }

        /// <summary>Single-valued navigation property of the lookup, by target table (used for <c>@odata.bind</c>).</summary>
        public IReadOnlyDictionary<string, string> NavigationProperties { get; }

        public bool IsLookup => Kind == ColumnKind.Lookup || Kind == ColumnKind.Owner || Kind == ColumnKind.Customer;
    }

    /// <summary>A table, as plain data.</summary>
    public sealed class TableInfo
    {
        public TableInfo(string logicalName, string entitySetName, string primaryIdAttribute, IEnumerable<ColumnInfo> columns)
        {
            LogicalName = logicalName;
            EntitySetName = entitySetName;
            PrimaryIdAttribute = primaryIdAttribute;
            Columns = new Dictionary<string, ColumnInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var column in columns) Columns[column.LogicalName] = column;
        }

        public string LogicalName { get; }
        public string EntitySetName { get; }
        public string PrimaryIdAttribute { get; }
        public Dictionary<string, ColumnInfo> Columns { get; }

        public ColumnInfo? Column(string logicalName) => Columns.TryGetValue(logicalName, out var column) ? column : null;
    }

    /// <summary>Read-only table metadata, needed to write flow actions (entity set names, lookups).</summary>
    public interface IMetadataSource
    {
        /// <summary>Null when the table does not exist or cannot be read.</summary>
        TableInfo? GetTable(string logicalName);
    }
}
