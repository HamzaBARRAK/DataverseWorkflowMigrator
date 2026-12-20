using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using DataverseWorkflowMigrator.Core.Abstractions;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;

namespace DataverseWorkflowMigrator.Dataverse
{
    /// <summary>Table metadata read with RetrieveEntityRequest (read-only), cached for the life of the instance.</summary>
    public sealed class DataverseMetadataSource : IMetadataSource
    {
        private readonly IOrganizationService _service;
        private readonly Dictionary<string, TableInfo?> _cache = new Dictionary<string, TableInfo?>(StringComparer.OrdinalIgnoreCase);

        public DataverseMetadataSource(IOrganizationService service)
        {
            _service = service;
        }

        public TableInfo? GetTable(string logicalName)
        {
            if (_cache.TryGetValue(logicalName, out var cached)) return cached;
            TableInfo? table;
            try
            {
                var response = (RetrieveEntityResponse)_service.Execute(new RetrieveEntityRequest
                {
                    LogicalName = logicalName,
                    EntityFilters = EntityFilters.Attributes | EntityFilters.Relationships,
                    RetrieveAsIfPublished = false,
                });
                table = ToTable(response.EntityMetadata);
            }
            catch (FaultException<OrganizationServiceFault>)
            {
                // Unknown table (deleted, or not visible to the user): the generator falls back and reports it.
                table = null;
            }
            _cache[logicalName] = table;
            return table;
        }

        public static TableInfo ToTable(EntityMetadata metadata)
        {
            var navigation = (metadata.ManyToOneRelationships ?? Array.Empty<OneToManyRelationshipMetadata>())
                .Where(r => r.ReferencingAttribute != null && r.ReferencedEntity != null && r.ReferencingEntityNavigationPropertyName != null)
                .GroupBy(r => r.ReferencingAttribute!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.GroupBy(r => r.ReferencedEntity!, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(t => t.Key, t => t.First().ReferencingEntityNavigationPropertyName!, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);

            var columns = (metadata.Attributes ?? Array.Empty<AttributeMetadata>())
                .Where(a => a.LogicalName != null && a.AttributeOf == null)
                .Select(a => new ColumnInfo(
                    a.LogicalName,
                    Kind(a, metadata.PrimaryIdAttribute),
                    (a as LookupAttributeMetadata)?.Targets,
                    navigation.TryGetValue(a.LogicalName, out var targets) ? targets : null));

            return new TableInfo(metadata.LogicalName, metadata.EntitySetName ?? metadata.LogicalName + "s", metadata.PrimaryIdAttribute ?? metadata.LogicalName + "id", columns);
        }

        private static ColumnKind Kind(AttributeMetadata attribute, string? primaryId)
        {
            if (string.Equals(attribute.LogicalName, primaryId, StringComparison.OrdinalIgnoreCase)) return ColumnKind.PrimaryKey;
            switch (attribute.AttributeType)
            {
                case AttributeTypeCode.String:
                case AttributeTypeCode.Memo:
                    return ColumnKind.String;
                case AttributeTypeCode.Integer:
                case AttributeTypeCode.BigInt:
                    return ColumnKind.Integer;
                case AttributeTypeCode.Decimal: return ColumnKind.Decimal;
                case AttributeTypeCode.Double: return ColumnKind.Double;
                case AttributeTypeCode.Money: return ColumnKind.Money;
                case AttributeTypeCode.Boolean: return ColumnKind.Boolean;
                case AttributeTypeCode.DateTime: return ColumnKind.DateTime;
                case AttributeTypeCode.Picklist: return ColumnKind.Choice;
                case AttributeTypeCode.State: return ColumnKind.State;
                case AttributeTypeCode.Status: return ColumnKind.Status;
                case AttributeTypeCode.Lookup: return ColumnKind.Lookup;
                case AttributeTypeCode.Owner: return ColumnKind.Owner;
                case AttributeTypeCode.Customer: return ColumnKind.Customer;
                default: return ColumnKind.Other;
            }
        }
    }
}
