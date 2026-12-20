using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseWorkflowMigrator.Dataverse.Tests
{
    /// <summary>Answers RetrieveMultiple with a callback and fails on any write: the source must stay read-only.</summary>
    internal sealed class FakeOrganizationService : IOrganizationService
    {
        private readonly Func<QueryBase, EntityCollection> _retrieveMultiple;

        public FakeOrganizationService(Func<QueryBase, EntityCollection> retrieveMultiple)
        {
            _retrieveMultiple = retrieveMultiple;
        }

        public List<QueryBase> Queries { get; } = new List<QueryBase>();

        public EntityCollection RetrieveMultiple(QueryBase query)
        {
            Queries.Add(query);
            return _retrieveMultiple(query);
        }

        public Guid Create(Entity entity) => throw new InvalidOperationException("Write attempted: Create");
        public void Update(Entity entity) => throw new InvalidOperationException("Write attempted: Update");
        public void Delete(string entityName, Guid id) => throw new InvalidOperationException("Write attempted: Delete");
        public OrganizationResponse Execute(OrganizationRequest request) => throw new InvalidOperationException("Unexpected request: " + request.RequestName);
        public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet) => throw new InvalidOperationException("Unexpected Retrieve");

        public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) =>
            throw new InvalidOperationException("Write attempted: Associate");

        public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) =>
            throw new InvalidOperationException("Write attempted: Disassociate");
    }
}
