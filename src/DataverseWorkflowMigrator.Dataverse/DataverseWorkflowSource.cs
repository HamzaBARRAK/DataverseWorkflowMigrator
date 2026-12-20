using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.ServiceModel;
using System.Threading;
using System.Xml.Linq;
using DataverseWorkflowMigrator.Core.Abstractions;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using SolutionInfo = DataverseWorkflowMigrator.Core.Abstractions.SolutionInfo;

namespace DataverseWorkflowMigrator.Dataverse
{
    /// <summary>
    /// Reads classic workflows, their execution history and the solutions of an environment. Read-only: it only sends
    /// RetrieveMultiple requests.
    /// </summary>
    public sealed class DataverseWorkflowSource : IWorkflowSource
    {
        /// <summary>asyncoperation.operationtype for workflows.</summary>
        private const int WorkflowOperation = 10;

        /// <summary>Platform error when an aggregate query reads more than 50,000 records.</summary>
        private const int AggregateLimitError = unchecked((int)0x8004E023);

        private const int StatusFailed = 31;
        private static readonly int[] WaitingStatuses = { 0, 10, 20, 21 };

        /// <summary>Definitions per aggregate query, to keep each one under the 50,000 records limit.</summary>
        private const int IdsPerQuery = 50;

        private readonly IOrganizationService _service;

        public DataverseWorkflowSource(IOrganizationService service)
        {
            _service = service;
        }

        public IReadOnlyList<WorkflowDefinition> GetWorkflows(WorkflowQuery query, CancellationToken cancellationToken)
        {
            var expression = new QueryExpression("workflow")
            {
                ColumnSet = new ColumnSet(WorkflowMapper.Columns),
                PageInfo = new PagingInfo { Count = 250, PageNumber = 1 },
            };
            expression.Criteria.AddCondition("type", ConditionOperator.Equal, 1);
            expression.Criteria.AddCondition("category", ConditionOperator.Equal, 0);
            if (!query.IncludeDeactivated) expression.Criteria.AddCondition("statecode", ConditionOperator.Equal, 1);
            if (!string.IsNullOrEmpty(query.NamePrefix)) expression.Criteria.AddCondition("name", ConditionOperator.BeginsWith, query.NamePrefix);
            if (query.Ids != null)
            {
                if (query.Ids.Count == 0) return Array.Empty<WorkflowDefinition>();
                expression.Criteria.AddCondition("workflowid", ConditionOperator.In, query.Ids.Cast<object>().ToArray());
            }
            expression.AddOrder("name", OrderType.Ascending);

            if (query.SolutionId != null)
            {
                var component = expression.AddLink("solutioncomponent", "workflowid", "objectid");
                component.LinkCriteria.AddCondition("componenttype", ConditionOperator.Equal, 29);
                component.LinkCriteria.AddCondition("solutionid", ConditionOperator.Equal, query.SolutionId.Value);
            }

            return RetrieveAll(expression, cancellationToken).Select(WorkflowMapper.ToDefinition).ToList();
        }

        public IReadOnlyDictionary<Guid, ExecutionStatistics> GetExecutionStatistics(IReadOnlyCollection<Guid> workflowIds, CancellationToken cancellationToken)
        {
            var result = new Dictionary<Guid, ExecutionStatistics>();
            foreach (var chunk in workflowIds.Distinct().Select((id, index) => new { id, index }).GroupBy(x => x.index / IdsPerQuery, x => x.id))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var ids = chunk.ToList();
                try
                {
                    Merge(result, ids, cancellationToken);
                }
                catch (FaultException<OrganizationServiceFault> ex) when (ex.Detail?.ErrorCode == AggregateLimitError)
                {
                    // Too many jobs for the chunk: one definition at a time, and mark the ones still over the limit.
                    foreach (var id in ids)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        try
                        {
                            Merge(result, new List<Guid> { id }, cancellationToken);
                        }
                        catch (FaultException<OrganizationServiceFault> single) when (single.Detail?.ErrorCode == AggregateLimitError)
                        {
                            result[id] = new ExecutionStatistics { Runs30Days = 50000, Runs90Days = 50000, Truncated = true };
                        }
                    }
                }
            }
            return result;
        }

        public IReadOnlyList<SolutionInfo> GetSolutions(CancellationToken cancellationToken)
        {
            var expression = new QueryExpression("solution")
            {
                ColumnSet = new ColumnSet("uniquename", "friendlyname", "ismanaged"),
                PageInfo = new PagingInfo { Count = 500, PageNumber = 1 },
            };
            expression.Criteria.AddCondition("isvisible", ConditionOperator.Equal, true);
            expression.AddOrder("friendlyname", OrderType.Ascending);
            return RetrieveAll(expression, cancellationToken)
                .Select(s => new SolutionInfo(s.Id, s.GetAttributeValue<string>("uniquename") ?? string.Empty,
                    s.GetAttributeValue<string>("friendlyname") ?? string.Empty, s.GetAttributeValue<bool>("ismanaged")))
                .ToList();
        }

        public IReadOnlyDictionary<Guid, CloudFlowInfo> GetCloudFlows(IReadOnlyCollection<Guid> flowIds, CancellationToken cancellationToken)
        {
            var result = new Dictionary<Guid, CloudFlowInfo>();
            foreach (var chunk in flowIds.Distinct().Select((id, index) => new { id, index }).GroupBy(x => x.index / 100, x => x.id))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var expression = new QueryExpression("workflow") { ColumnSet = new ColumnSet("name", "statecode") };
                expression.Criteria.AddCondition("category", ConditionOperator.Equal, 5);
                expression.Criteria.AddCondition("workflowid", ConditionOperator.In, chunk.Cast<object>().ToArray());
                foreach (var flow in _service.RetrieveMultiple(expression).Entities)
                    result[flow.Id] = new CloudFlowInfo(flow.Id, flow.GetAttributeValue<string>("name") ?? string.Empty, flow.GetAttributeValue<OptionSetValue>("statecode")?.Value == 1);
            }
            return result;
        }

        private void Merge(Dictionary<Guid, ExecutionStatistics> result, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        {
            foreach (var row in _service.RetrieveMultiple(new FetchExpression(StatusFetchXml(ids, 30))).Entities)
            {
                var definition = Aliased<Guid?>(row, "definition") ?? (Aliased<EntityReference>(row, "definition")?.Id);
                if (definition == null) continue;
                var stats = Get(result, definition.Value);
                var count = Aliased<int>(row, "runs");
                var status = Aliased<OptionSetValue>(row, "status")?.Value ?? -1;
                stats.Runs30Days += count;
                if (status == StatusFailed) stats.Failures30Days += count;
                if (WaitingStatuses.Contains(status)) stats.Waiting30Days += count;
            }

            cancellationToken.ThrowIfCancellationRequested();
            EntityCollection lastRuns;
            try
            {
                lastRuns = _service.RetrieveMultiple(new FetchExpression(LastRunFetchXml(ids, 90)));
            }
            catch (FaultException<OrganizationServiceFault> ex) when (ex.Detail?.ErrorCode != AggregateLimitError)
            {
                // Max on a date column refused by this environment: keep the counts, without the date of the last run.
                lastRuns = _service.RetrieveMultiple(new FetchExpression(LastRunFetchXml(ids, 90, withLastRun: false)));
            }
            foreach (var row in lastRuns.Entities)
            {
                var definition = Aliased<Guid?>(row, "definition") ?? (Aliased<EntityReference>(row, "definition")?.Id);
                if (definition == null) continue;
                var stats = Get(result, definition.Value);
                stats.Runs90Days += Aliased<int>(row, "runs");
                var last = Aliased<DateTime?>(row, "last");
                if (last != null && (stats.LastRun == null || last.Value.ToLocalTime() > stats.LastRun)) stats.LastRun = last.Value.ToLocalTime();
            }
        }

        /// <summary>
        /// Jobs of the last <paramref name="days"/> days grouped by definition and status. A job points to an activation
        /// (workflow type 2) whose parentworkflowid is the definition: every activation since the last publish is counted.
        /// </summary>
        public static string StatusFetchXml(IEnumerable<Guid> definitionIds, int days) =>
            Fetch(definitionIds, days,
                new XElement("attribute", new XAttribute("name", "asyncoperationid"), new XAttribute("alias", "runs"), new XAttribute("aggregate", "count")),
                new XElement("attribute", new XAttribute("name", "statuscode"), new XAttribute("alias", "status"), new XAttribute("groupby", "true")));

        /// <summary>Number of jobs of the last <paramref name="days"/> days and date of the last one, by definition.</summary>
        public static string LastRunFetchXml(IEnumerable<Guid> definitionIds, int days, bool withLastRun = true)
        {
            var count = new XElement("attribute", new XAttribute("name", "asyncoperationid"), new XAttribute("alias", "runs"), new XAttribute("aggregate", "count"));
            return withLastRun
                ? Fetch(definitionIds, days, count, new XElement("attribute", new XAttribute("name", "createdon"), new XAttribute("alias", "last"), new XAttribute("aggregate", "max")))
                : Fetch(definitionIds, days, count);
        }

        private static string Fetch(IEnumerable<Guid> definitionIds, int days, params XElement[] attributes)
        {
            var link = new XElement("link-entity",
                new XAttribute("name", "workflow"),
                new XAttribute("from", "workflowid"),
                new XAttribute("to", "workflowactivationid"),
                new XAttribute("link-type", "inner"),
                new XAttribute("alias", "wf"),
                new XElement("attribute", new XAttribute("name", "parentworkflowid"), new XAttribute("alias", "definition"), new XAttribute("groupby", "true")),
                new XElement("filter",
                    new XElement("condition", new XAttribute("attribute", "parentworkflowid"), new XAttribute("operator", "in"),
                        definitionIds.Select(id => new XElement("value", id.ToString("D"))))));
            var entity = new XElement("entity", new XAttribute("name", "asyncoperation"));
            entity.Add(attributes.Cast<object>().ToArray());
            entity.Add(
                new XElement("filter",
                    new XElement("condition", new XAttribute("attribute", "operationtype"), new XAttribute("operator", "eq"), new XAttribute("value", WorkflowOperation.ToString(CultureInfo.InvariantCulture))),
                    new XElement("condition", new XAttribute("attribute", "createdon"), new XAttribute("operator", "last-x-days"), new XAttribute("value", days.ToString(CultureInfo.InvariantCulture)))),
                link);
            return new XElement("fetch", new XAttribute("aggregate", "true"), entity).ToString(SaveOptions.DisableFormatting);
        }

        private static ExecutionStatistics Get(Dictionary<Guid, ExecutionStatistics> result, Guid id)
        {
            if (!result.TryGetValue(id, out var stats)) result[id] = stats = new ExecutionStatistics();
            return stats;
        }

        private static T Aliased<T>(Entity row, string alias)
        {
            if (!row.Attributes.TryGetValue(alias, out var value) || !(value is AliasedValue aliased) || aliased.Value == null) return default!;
            if (aliased.Value is T typed) return typed;
            if (typeof(T) == typeof(Guid?) && aliased.Value is Guid guid) return (T)(object)guid;
            if (typeof(T) == typeof(DateTime?) && aliased.Value is DateTime date) return (T)(object)date;
            return default!;
        }

        private List<Entity> RetrieveAll(QueryExpression expression, CancellationToken cancellationToken)
        {
            var rows = new List<Entity>();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = _service.RetrieveMultiple(expression);
                rows.AddRange(page.Entities);
                if (!page.MoreRecords) return rows;
                expression.PageInfo.PageNumber++;
                expression.PageInfo.PagingCookie = page.PagingCookie;
            }
        }
    }
}
