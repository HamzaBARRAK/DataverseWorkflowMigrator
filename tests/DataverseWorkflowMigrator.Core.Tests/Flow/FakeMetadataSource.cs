using System.Collections.Generic;
using DataverseWorkflowMigrator.Core.Abstractions;

namespace DataverseWorkflowMigrator.Core.Tests.Flow
{
    /// <summary>Synthetic metadata of the few standard tables used by the synthetic corpus.</summary>
    internal sealed class FakeMetadataSource : IMetadataSource
    {
        private readonly Dictionary<string, TableInfo> _tables = new Dictionary<string, TableInfo>
        {
            ["account"] = new TableInfo("account", "accounts", "accountid", new[]
            {
                new ColumnInfo("accountid", ColumnKind.PrimaryKey),
                new ColumnInfo("name", ColumnKind.String),
                new ColumnInfo("description", ColumnKind.String),
                new ColumnInfo("creditonhold", ColumnKind.Boolean),
                new ColumnInfo("industrycode", ColumnKind.Choice),
                new ColumnInfo("customertypecode", ColumnKind.Choice),
                new ColumnInfo("revenue", ColumnKind.Money),
                new ColumnInfo("createdon", ColumnKind.DateTime),
                new ColumnInfo("primarycontactid", ColumnKind.Lookup, new[] { "contact" }, new Dictionary<string, string> { ["contact"] = "primarycontactid" }),
                new ColumnInfo("ownerid", ColumnKind.Owner, new[] { "systemuser", "team" }),
            }),
            ["contact"] = new TableInfo("contact", "contacts", "contactid", new[]
            {
                new ColumnInfo("contactid", ColumnKind.PrimaryKey),
                new ColumnInfo("fullname", ColumnKind.String),
                new ColumnInfo("jobtitle", ColumnKind.String),
            }),
            ["task"] = new TableInfo("task", "tasks", "activityid", new[]
            {
                new ColumnInfo("activityid", ColumnKind.PrimaryKey),
                new ColumnInfo("subject", ColumnKind.String),
                new ColumnInfo("description", ColumnKind.String),
                new ColumnInfo("scheduledend", ColumnKind.DateTime),
                new ColumnInfo("regardingobjectid", ColumnKind.Lookup, new[] { "account", "contact" },
                    new Dictionary<string, string> { ["account"] = "regardingobjectid_account_task", ["contact"] = "regardingobjectid_contact_task" }),
            }),
            ["systemuser"] = new TableInfo("systemuser", "systemusers", "systemuserid", new[] { new ColumnInfo("systemuserid", ColumnKind.PrimaryKey) }),
            ["team"] = new TableInfo("team", "teams", "teamid", new[] { new ColumnInfo("teamid", ColumnKind.PrimaryKey) }),
            ["email"] = new TableInfo("email", "emails", "activityid", new[]
            {
                new ColumnInfo("subject", ColumnKind.String),
                new ColumnInfo("regardingobjectid", ColumnKind.Lookup, new[] { "account", "contact" },
                    new Dictionary<string, string> { ["account"] = "regardingobjectid_account_email", ["contact"] = "regardingobjectid_contact_email" }),
            }),
        };

        public TableInfo? GetTable(string logicalName) => _tables.TryGetValue(logicalName, out var table) ? table : null;
    }
}
