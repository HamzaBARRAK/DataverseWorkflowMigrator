using System;
using System.Linq;
using System.ServiceModel;
using System.Xml.Linq;
using DataverseWorkflowMigrator.Core.Abstractions;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Xrm.Workflow.Core.Model;
using Xunit;

namespace DataverseWorkflowMigrator.Dataverse.Tests
{
    public class DataverseWorkflowSourceTests
    {
        private static readonly Guid First = Guid.Parse("10000000-0000-4000-8000-000000000001");
        private static readonly Guid Second = Guid.Parse("20000000-0000-4000-8000-000000000002");

        [Fact]
        public void Maps_a_workflow_row_to_a_plain_definition()
        {
            var row = new Entity("workflow", First)
            {
                ["name"] = "WMREF-01 Update",
                ["primaryentity"] = "Account",
                ["category"] = new OptionSetValue(0),
                ["mode"] = new OptionSetValue(0),
                ["scope"] = new OptionSetValue(4),
                ["runas"] = new OptionSetValue(1),
                ["triggeroncreate"] = true,
                ["triggeronupdateattributelist"] = "revenue,name",
                ["updatestage"] = new OptionSetValue(20),
                ["statecode"] = new OptionSetValue(1),
                ["asyncautodelete"] = true,
                ["ownerid"] = new EntityReference("systemuser", Guid.NewGuid()) { Name = "Synthetic owner" },
                ["xaml"] = "<Activity />",
            };

            var definition = WorkflowMapper.ToDefinition(row);

            Assert.Equal(First, definition.Id);
            Assert.Equal("account", definition.PrimaryEntity);
            Assert.Equal(WorkflowScope.Organization, definition.Scope);
            Assert.Equal(WorkflowRunAs.CallingUser, definition.RunAs);
            Assert.True(definition.Trigger.OnCreate);
            Assert.Equal(new[] { "revenue", "name" }, definition.Trigger.UpdateAttributes);
            Assert.Equal(WorkflowStage.PreOperation, definition.Trigger.UpdateStage);
            Assert.True(definition.IsActivated);
            Assert.True(definition.DeletesCompletedJobs);
            Assert.Equal("Synthetic owner", definition.OwnerName);
        }

        [Fact]
        public void Cloud_flows_are_read_by_id_among_category_5_only()
        {
            var on = Guid.NewGuid();
            var service = new FakeOrganizationService(query =>
            {
                var result = new EntityCollection();
                result.Entities.Add(new Entity("workflow", on) { ["name"] = "[DWM] Flow", ["statecode"] = new OptionSetValue(1) });
                return result;
            });

            var flows = new DataverseWorkflowSource(service).GetCloudFlows(new[] { on, Guid.NewGuid() }, TestContext.Current.CancellationToken);

            Assert.Equal("[DWM] Flow", flows[on].Name);
            Assert.True(flows[on].IsOn);
            var conditions = ((QueryExpression)Assert.Single(service.Queries)).Criteria.Conditions.ToDictionary(c => c.AttributeName, c => c);
            Assert.Equal(5, conditions["category"].Values[0]);
            Assert.Equal(ConditionOperator.In, conditions["workflowid"].Operator);
            Assert.Equal(2, conditions["workflowid"].Values.Count);
        }

        [Fact]
        public void Reads_every_page_of_workflows_with_the_definition_filters()
        {
            var service = new FakeOrganizationService(query =>
            {
                var page = ((QueryExpression)query).PageInfo.PageNumber;
                var result = new EntityCollection { MoreRecords = page == 1, PagingCookie = "cookie" + page };
                result.Entities.Add(new Entity("workflow", Guid.NewGuid()) { ["name"] = "WMREF-0" + page, ["primaryentity"] = "account" });
                return result;
            });

            var workflows = new DataverseWorkflowSource(service).GetWorkflows(
                new WorkflowQuery { NamePrefix = "WMREF-", IncludeDeactivated = false, SolutionId = Second }, TestContext.Current.CancellationToken);

            Assert.Equal(new[] { "WMREF-01", "WMREF-02" }, workflows.Select(w => w.Name));
            var query = (QueryExpression)service.Queries[0];
            var conditions = query.Criteria.Conditions.ToDictionary(c => c.AttributeName, c => c);
            Assert.Equal(1, conditions["type"].Values[0]);
            Assert.Equal(0, conditions["category"].Values[0]);
            Assert.Equal(1, conditions["statecode"].Values[0]);
            Assert.Equal(ConditionOperator.BeginsWith, conditions["name"].Operator);
            var link = Assert.Single(query.LinkEntities);
            Assert.Equal("solutioncomponent", link.LinkToEntityName);
        }

        [Fact]
        public void Fetch_groups_jobs_by_definition_through_the_activation()
        {
            var fetch = XElement.Parse(DataverseWorkflowSource.StatusFetchXml(new[] { First, Second }, 30));

            Assert.Equal("true", (string?)fetch.Attribute("aggregate"));
            var link = fetch.Descendants("link-entity").Single();
            Assert.Equal("workflowactivationid", (string?)link.Attribute("to"));
            Assert.Equal(2, link.Descendants("value").Count());
            Assert.Contains(fetch.Descendants("condition"), c => (string?)c.Attribute("operator") == "last-x-days" && (string?)c.Attribute("value") == "30");
        }

        [Fact]
        public void Merges_counts_by_status_and_last_run()
        {
            var lastRun = new DateTime(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc);
            var service = new FakeOrganizationService(query =>
            {
                var fetch = ((FetchExpression)query).Query;
                var result = new EntityCollection();
                if (fetch.Contains("statuscode"))
                {
                    result.Entities.Add(Aggregate(First, ("runs", 7), ("status", new OptionSetValue(30))));
                    result.Entities.Add(Aggregate(First, ("runs", 2), ("status", new OptionSetValue(31))));
                    result.Entities.Add(Aggregate(First, ("runs", 1), ("status", new OptionSetValue(10))));
                }
                else
                {
                    result.Entities.Add(Aggregate(First, ("runs", 25), ("last", lastRun)));
                }
                return result;
            });

            var stats = new DataverseWorkflowSource(service).GetExecutionStatistics(new[] { First, Second }, TestContext.Current.CancellationToken);

            var first = stats[First];
            Assert.Equal(10, first.Runs30Days);
            Assert.Equal(2, first.Failures30Days);
            Assert.Equal(1, first.Waiting30Days);
            Assert.Equal(25, first.Runs90Days);
            Assert.Equal(lastRun.ToLocalTime(), first.LastRun);
            Assert.False(stats.ContainsKey(Second));
        }

        [Fact]
        public void Aggregate_limit_falls_back_to_one_definition_at_a_time()
        {
            var service = new FakeOrganizationService(query =>
            {
                var fetch = XElement.Parse(((FetchExpression)query).Query);
                var ids = fetch.Descendants("value").Select(v => Guid.Parse(v.Value)).ToList();
                if (ids.Count > 1 || ids[0] == Second)
                    throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault { ErrorCode = unchecked((int)0x8004E023) });
                var result = new EntityCollection();
                result.Entities.Add(Aggregate(ids[0], ("runs", 3), ("status", new OptionSetValue(30))));
                return result;
            });

            var stats = new DataverseWorkflowSource(service).GetExecutionStatistics(new[] { First, Second }, TestContext.Current.CancellationToken);

            Assert.Equal(3, stats[First].Runs30Days);
            Assert.False(stats[First].Truncated);
            Assert.True(stats[Second].Truncated);
        }

        private static Entity Aggregate(Guid definition, params (string Alias, object Value)[] values)
        {
            var row = new Entity("asyncoperation") { ["definition"] = new AliasedValue("workflow", "parentworkflowid", new EntityReference("workflow", definition)) };
            foreach (var (alias, value) in values)
                row[alias] = new AliasedValue("asyncoperation", alias, value);
            return row;
        }
    }
}
