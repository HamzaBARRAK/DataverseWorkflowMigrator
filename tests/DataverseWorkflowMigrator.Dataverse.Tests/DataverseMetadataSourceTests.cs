using System.Reflection;
using DataverseWorkflowMigrator.Core.Abstractions;
using Microsoft.Xrm.Sdk.Metadata;
using Xunit;

namespace DataverseWorkflowMigrator.Dataverse.Tests
{
    public class DataverseMetadataSourceTests
    {
        /// <summary>Several metadata properties have internal setters in the SDK.</summary>
        private static void Set(object target, string property, object? value) =>
            target.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
                .GetSetMethod(true)!.Invoke(target, new[] { value });

        [Fact]
        public void Maps_entity_set_primary_key_lookups_and_navigation_properties()
        {
            var metadata = new EntityMetadata { LogicalName = "task" };
            Set(metadata, "EntitySetName", "tasks");
            Set(metadata, "PrimaryIdAttribute", "activityid");

            var id = new AttributeMetadata();
            Set(id, "LogicalName", "activityid");
            Set(id, "AttributeType", AttributeTypeCode.Uniqueidentifier);
            var regarding = new LookupAttributeMetadata { Targets = new[] { "account", "contact" } };
            Set(regarding, "LogicalName", "regardingobjectid");
            var subject = new StringAttributeMetadata();
            Set(subject, "LogicalName", "subject");
            Set(metadata, "Attributes", new AttributeMetadata[] { id, regarding, subject });

            var toAccount = new OneToManyRelationshipMetadata { ReferencingAttribute = "regardingobjectid", ReferencedEntity = "account", ReferencingEntityNavigationPropertyName = "regardingobjectid_account_task" };
            var toContact = new OneToManyRelationshipMetadata { ReferencingAttribute = "regardingobjectid", ReferencedEntity = "contact", ReferencingEntityNavigationPropertyName = "regardingobjectid_contact_task" };
            Set(metadata, "ManyToOneRelationships", new[] { toAccount, toContact });

            var table = DataverseMetadataSource.ToTable(metadata);

            Assert.Equal("tasks", table.EntitySetName);
            Assert.Equal("activityid", table.PrimaryIdAttribute);
            Assert.Equal(ColumnKind.PrimaryKey, table.Column("activityid")!.Kind);
            Assert.Equal(ColumnKind.String, table.Column("subject")!.Kind);
            var lookup = table.Column("regardingobjectid")!;
            Assert.Equal(ColumnKind.Lookup, lookup.Kind);
            Assert.Equal(new[] { "account", "contact" }, lookup.Targets);
            Assert.Equal("regardingobjectid_contact_task", lookup.NavigationProperties["contact"]);
        }
    }
}
