using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using DataverseWorkflowMigrator.Core.Abstractions;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Flow;
using DataverseWorkflowMigrator.Core.Gaps;
using DataverseWorkflowMigrator.Dataverse;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace DwmLab
{
    /// <summary>
    /// Writes in a TEST environment only: the WMRef publisher and solution, a few WMREF workflows (XAML in the designer's
    /// shape), sample accounts that make them run, and the import of a converted flow. Everything is named WMREF / WMRef.
    /// </summary>
    internal static class ReferenceSetup
    {
        public const string Solution = "WMReference";
        private const string Publisher = "wmref";
        private const string SamplePrefix = "WMRef sample";

        private sealed class Definition
        {
            public string Name = string.Empty;
            public string Description = string.Empty;
            public bool RealTime;
            public int Scope = 4;
            public bool OnCreate;
            public bool OnDemand;
            public bool Subprocess;
            public string? OnUpdate;
            public Func<DesignerXaml, IEnumerable<string>> Steps = _ => Array.Empty<string>();
        }

        private static readonly Definition[] Workflows =
        {
            new Definition
            {
                Name = "WMREF-01 Account create - follow-up task",
                Description = "Create record (task) with text made of several parts, lookup to the primary record and a choice.",
                OnCreate = true,
                Steps = x => new[]
                {
                    x.Create("Follow-up task", "task",
                        ("subject", V.Join(V.Text("Follow up: "), V.Column("name"))),
                        ("regardingobjectid", V.Lookup("accountid")),
                        ("prioritycode", V.Option(1))),
                },
            },
            new Definition
            {
                Name = "WMREF-02 Account phone change - update self",
                Description = "Update of the primary record on a column change, scope User.",
                Scope = 1,
                OnUpdate = "telephone1",
                Steps = x => new[] { x.UpdatePrimary("Trace the phone", ("description", V.Join(V.Text("Phone changed to "), V.Column("telephone1")))) },
            },
            new Definition
            {
                Name = "WMREF-07 Account credit hold - categorize",
                Description = "Check condition on a Boolean with a Default action that stops the workflow.",
                OnCreate = true,
                OnUpdate = "creditonhold",
                Steps = x => new[]
                {
                    x.IfEquals("Credit on hold", "creditonhold", V.Bool(true),
                        () => new[]
                        {
                            x.UpdatePrimary("Flag the account", ("description", V.Text("Credit on hold"))),
                            x.Create("Review task", "task",
                                ("subject", V.Join(V.Text("Review credit hold: "), V.Column("name"))),
                                ("regardingobjectid", V.Lookup("accountid"))),
                        },
                        () => new[] { x.Stop("Nothing to do", canceled: false) }),
                },
            },
            new Definition
            {
                Name = "WMREF-06 Account fax - deactivate",
                Description = "Change status of the primary record (inactive).",
                OnUpdate = "fax",
                Steps = x => new[] { x.SetStatePrimary("Deactivate the account", 1, 2) },
            },
            new Definition
            {
                Name = "WMREF-09 Account contact - welcome email",
                Description = "Send e-mail from a fixed user to the primary contact, subject with a dynamic part.",
                OnUpdate = "primarycontactid",
                Steps = x => new[] { x.Email("Welcome e-mail", _currentUser, "primarycontactid", V.Join(V.Text("Welcome to "), V.Column("name"))) },
            },
            new Definition
            {
                Name = "WMREF-11 Account create - timed waits",
                Description = "Wait until 2 minutes after the creation date, then wait for a day.",
                OnCreate = true,
                Steps = x => new[]
                {
                    x.WaitUntil("Two minutes after creation", "createdon", 0, 0, 2, () => new[]
                    {
                        x.UpdatePrimary("Trace the first wait", ("description", V.Text("Waited until 2 minutes after creation"))),
                        x.WaitFor("Wait a day", 1, 0, 0, () => new[]
                        {
                            x.Create("Day-after task", "task", ("subject", V.Join(V.Text("Day after: "), V.Column("name"))), ("regardingobjectid", V.Lookup("accountid"))),
                        }),
                    }),
                },
            },
            new Definition
            {
                Name = "WMREF-13a Account child - owner review task",
                Description = "Child workflow only: creates a review task.",
                Subprocess = true,
                Steps = x => new[] { x.Create("Owner review task", "task", ("subject", V.Join(V.Text("Owner review: "), V.Column("name"))), ("regardingobjectid", V.Lookup("accountid"))) },
            },
            new Definition
            {
                Name = "WMREF-13b Account website - start child",
                Description = "Start child workflow WMREF-13a on the primary record.",
                OnUpdate = "websiteurl",
                Steps = x => new[] { x.Child("Owner review", StableId("WMREF-13a Account child - owner review task")) },
            },
            new Definition
            {
                Name = "WMREF-18 Account on demand - verify",
                Description = "On-demand workflow only.",
                OnDemand = true,
                Steps = x => new[] { x.UpdatePrimary("Mark as verified", ("description", V.Text("Verified on demand"))) },
            },
            new Definition
            {
                Name = "WMREF-12 Account create - wait for credit hold",
                Description = "Wait condition on a column of the primary record, then an update.",
                OnCreate = true,
                Steps = x => new[]
                {
                    x.WaitUntilEquals("Until credit hold", "creditonhold", V.Bool(true), () => new[]
                    {
                        x.UpdatePrimary("Trace the wait", ("description", V.Text("Credit hold detected after the wait"))),
                    }),
                },
            },
            new Definition
            {
                Name = "WMREF-14 Account name - stop workflow",
                Description = "Stop workflow (canceled) inside a condition on a text column.",
                OnUpdate = "name",
                Steps = x => new[] { x.IfEquals("Name is STOP", "name", V.Text("STOP"), () => new[] { x.Stop("Stop requested", canceled: true) }) },
            },
            new Definition
            {
                Name = "WMREF-15 Account real-time - renamed",
                Description = "Real-time (post-operation) update of the primary record.",
                RealTime = true,
                OnUpdate = "name",
                Steps = x => new[] { x.UpdatePrimary("Trace the new name", ("description", V.Join(V.Text("Renamed to "), V.Column("name")))) },
            },
        };

        /// <summary>Sender of the WMREF-09 e-mail: the signed-in user.</summary>
        private static Guid _currentUser;

        public static void Setup(ServiceClient client)
        {
            _currentUser = ((WhoAmIResponse)client.Execute(new WhoAmIRequest())).UserId;
            _template = EnsureTemplate(client);
            var publisherId = EnsurePublisher(client);
            EnsureSolution(client, publisherId);
            foreach (var definition in Workflows) UpsertWorkflow(client, definition);
            CreateSamples(client);
        }

        /// <summary>Account e-mail template used by WMREF-10, in the base language of the organization.</summary>
        private static Guid _template;

        private static Guid EnsureTemplate(ServiceClient client)
        {
            const string title = "WMRef Account welcome";
            var existing = First(client, "template", "title", title);
            if (existing != null) return existing.Id;
            var language = client.RetrieveMultiple(new QueryExpression("organization") { ColumnSet = new ColumnSet("languagecode") }).Entities[0].GetAttributeValue<int>("languagecode");
            Console.WriteLine("Creating e-mail template " + title);
            return client.Create(new Entity("template")
            {
                ["title"] = title,
                ["templatetypecode"] = "account",
                ["ispersonal"] = false,
                ["languagecode"] = language,
                ["subject"] = "Welcome",
                ["body"] = "<p>Welcome, this is a WMRef reference e-mail.</p>",
            });
        }

        private static Guid EnsurePublisher(ServiceClient client)
        {
            var existing = First(client, "publisher", "uniquename", Publisher);
            if (existing != null) return existing.Id;
            Console.WriteLine("Creating publisher " + Publisher);
            return client.Create(new Entity("publisher")
            {
                ["uniquename"] = Publisher,
                ["friendlyname"] = "WMRef",
                ["customizationprefix"] = Publisher,
                ["customizationoptionvalueprefix"] = 10725,
                ["description"] = "Reference workflows of Dataverse Workflow Migrator (test environment only).",
            });
        }

        private static void EnsureSolution(ServiceClient client, Guid publisherId)
        {
            if (First(client, "solution", "uniquename", Solution) != null) return;
            Console.WriteLine("Creating solution " + Solution);
            client.Create(new Entity("solution")
            {
                ["uniquename"] = Solution,
                ["friendlyname"] = "WMReference",
                ["version"] = "1.0.0.0",
                ["publisherid"] = new EntityReference("publisher", publisherId),
            });
        }

        private static void UpsertWorkflow(ServiceClient client, Definition definition)
        {
            var id = StableId(definition.Name);
            var xaml = DesignerXaml.Workflow(id, definition.Steps(new DesignerXaml("account")));
            var workflow = new Entity("workflow", id)
            {
                ["name"] = definition.Name,
                ["description"] = definition.Description,
                ["type"] = new OptionSetValue(1),
                ["category"] = new OptionSetValue(0),
                ["primaryentity"] = "account",
                ["mode"] = new OptionSetValue(definition.RealTime ? 1 : 0),
                ["scope"] = new OptionSetValue(definition.Scope),
                ["ondemand"] = definition.OnDemand,
                ["subprocess"] = definition.Subprocess,
                ["triggeroncreate"] = definition.OnCreate,
                ["triggerondelete"] = false,
                ["triggeronupdateattributelist"] = definition.OnUpdate,
                ["asyncautodelete"] = false,
                ["xaml"] = xaml,
            };
            if (definition.RealTime)
            {
                workflow["createstage"] = new OptionSetValue(40);
                workflow["updatestage"] = new OptionSetValue(40);
                workflow["runas"] = new OptionSetValue(1);
            }

            var existing = client.RetrieveMultiple(new QueryExpression("workflow")
            {
                ColumnSet = new ColumnSet("statecode"),
                Criteria = { Conditions = { new ConditionExpression("workflowid", ConditionOperator.Equal, id) } },
            }).Entities.FirstOrDefault();

            if (existing == null)
            {
                Console.WriteLine("Creating " + definition.Name);
                client.Execute(new CreateRequest { Target = workflow, ["SolutionUniqueName"] = Solution });
            }
            else
            {
                Console.WriteLine("Updating " + definition.Name);
                if (existing.GetAttributeValue<OptionSetValue>("statecode")?.Value == 1) SetState(client, id, 0, 1);
                client.Update(workflow);
            }
            SetState(client, id, 1, 2);
            Console.WriteLine("  activated");
        }

        private static void SetState(ServiceClient client, Guid id, int state, int status) =>
            client.Execute(new SetStateRequest { EntityMoniker = new EntityReference("workflow", id), State = new OptionSetValue(state), Status = new OptionSetValue(status) });

        /// <summary>Sample accounts: each change below starts one of the workflows.</summary>
        private static void CreateSamples(ServiceClient client)
        {
            var stamp = DateTime.Now.ToString("HHmmss");
            for (var i = 1; i <= 3; i++)
            {
                var id = client.Create(new Entity("account") { ["name"] = SamplePrefix + " " + stamp + "-" + i, ["telephone1"] = "+33 1 00 00 00 0" + i });
                client.Update(new Entity("account", id) { ["telephone1"] = "+33 1 99 99 99 0" + i });
                if (i != 2) client.Update(new Entity("account", id) { ["creditonhold"] = true });
                if (i == 3) client.Update(new Entity("account", id) { ["name"] = "STOP" });
                else client.Update(new Entity("account", id) { ["name"] = SamplePrefix + " " + stamp + "-" + i + " renamed" });
            }
            Console.WriteLine("3 sample accounts created and changed (" + SamplePrefix + " " + stamp + ").");

            var account = client.Create(new Entity("account") { ["name"] = SamplePrefix + " " + stamp + "-4" });
            var contact = client.Create(new Entity("contact") { ["firstname"] = "WMRef", ["lastname"] = "Contact " + stamp, ["emailaddress1"] = "wmref.contact@example.com" });
            client.Update(new Entity("account", account) { ["primarycontactid"] = new EntityReference("contact", contact) });
            client.Update(new Entity("account", account) { ["websiteurl"] = "https://example.com/wmref" });
            client.Execute(new ExecuteWorkflowRequest { EntityId = account, WorkflowId = StableId("WMREF-18 Account on demand - verify") });
            client.Update(new Entity("account", account) { ["fax"] = "+33 1 00 00 00 99" });
            Console.WriteLine("Sample account 4: primary contact (e-mail), website (child workflow), on-demand run, fax (deactivation).");

            // Account 5: one change at a time, a few seconds apart, so the workflows do not update the row at the same moment.
            var fifth = client.Create(new Entity("account") { ["name"] = SamplePrefix + " " + stamp + "-5" });
            void Change(string column, object value)
            {
                System.Threading.Thread.Sleep(5000);
                client.Update(new Entity("account", fifth) { [column] = value });
            }
            Change("primarycontactid", new EntityReference("contact", contact));
            Change("creditonhold", true);
            Console.WriteLine("Sample account 5: credit hold (ends the WMREF-12 wait).");
        }

        /// <summary>Converts one WMREF workflow, writes the zip and the gap report, and imports the zip (unmanaged).</summary>
        public static void Convert(ServiceClient client, string namePrefix, string output)
        {
            var source = new DataverseWorkflowSource(client);
            // Several prefixes separated by "|" (WMREF workflows and Microsoft workflows with wait conditions or custom activities).
            var definitions = namePrefix.Split('|').SelectMany(p => source.GetWorkflows(new WorkflowQuery { NamePrefix = p }, CancellationToken.None)).ToList();
            namePrefix = namePrefix.Split('|')[0];
            if (definitions.Count == 0) throw new InvalidOperationException("No activated workflow starts with " + namePrefix);
            var settings = new FlowGenerationSettings();
            var generator = new FlowGenerator(new DataverseMetadataSource(client), settings);
            Directory.CreateDirectory(output);
            var flows = new List<GeneratedFlow>();
            foreach (var definition in definitions)
            {
                var bundle = FlowBundle.Build(generator, AuditService.BuildModel(definition), id => definitions.Where(d => d.Id == id).Select(AuditService.BuildModel).FirstOrDefault());
                var flow = bundle[0];
                flows.AddRange(bundle.Where(f => flows.All(existing => existing.FlowId != f.FlowId)));
                File.WriteAllText(Path.Combine(output, definition.Name + " - gap report.md"), GapReportWriter.ToMarkdown(flow.Gaps));
                Console.WriteLine(definition.Name + ": " + flow.Gaps.Converted + " converted, " + flow.Gaps.Partial + " partial, " + flow.Gaps.NotConverted + " not converted");
                foreach (var step in flow.Gaps.Steps.Where(s => s.Support != StepSupport.Automatic)) Console.WriteLine("  " + step.StepId + " " + step.Support + ": " + step.Reason);
            }
            var zip = Path.Combine(output, namePrefix.Trim() + " flows.zip");
            using (var stream = File.Create(zip)) SolutionPackageWriter.Write(stream, new SolutionSettings(), settings.ConnectionReferenceLogicalName, flows);

            Console.WriteLine("Importing the solution…");
            client.Execute(new ImportSolutionRequest
            {
                CustomizationFile = File.ReadAllBytes(zip),
                PublishWorkflows = false,
                OverwriteUnmanagedCustomizations = true,
                ImportJobId = Guid.NewGuid(),
            });
            foreach (var flow in flows)
            {
                var imported = client.RetrieveMultiple(new QueryExpression("workflow")
                {
                    ColumnSet = new ColumnSet("name", "statecode", "category"),
                    Criteria = { Conditions = { new ConditionExpression("workflowid", ConditionOperator.Equal, flow.FlowId) } },
                }).Entities.FirstOrDefault();
                Console.WriteLine(imported == null
                    ? "NOT FOUND after import: " + flow.Name
                    : "Imported: " + imported.GetAttributeValue<string>("name") + " (category " + imported.GetAttributeValue<OptionSetValue>("category")?.Value + ", state " + imported.GetAttributeValue<OptionSetValue>("statecode")?.Value + ")");
            }
        }

        /// <summary>
        /// Tries XAML variants of one step: each is created as a draft workflow (Dataverse validates the XAML on create), then
        /// deleted. Prints which variants Dataverse accepts.
        /// </summary>
        public static void ProbeAll(ServiceClient client)
        {
            _currentUser = ((WhoAmIResponse)client.Execute(new WhoAmIRequest())).UserId;
            _template = EnsureTemplate(client);
            Probe(client, DesignerXaml.TemplateProbes(_template, _currentUser).Concat(DesignerXaml.AssignProbes(_currentUser)));
        }

        public static void Probe(ServiceClient client, IEnumerable<(string Name, string Step)> variants)
        {
            foreach (var (name, step) in variants)
            {
                var id = StableId("WMREF-PROBE " + name);
                try
                {
                    client.Create(new Entity("workflow", id)
                    {
                        ["name"] = "WMREF-PROBE " + name,
                        ["type"] = new OptionSetValue(1),
                        ["category"] = new OptionSetValue(0),
                        ["primaryentity"] = "account",
                        ["mode"] = new OptionSetValue(0),
                        ["scope"] = new OptionSetValue(4),
                        ["ondemand"] = true,
                        ["xaml"] = DesignerXaml.Workflow(id, new[] { step }),
                    });
                    Console.WriteLine("ACCEPTED  " + name);
                    client.Delete("workflow", id);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("REJECTED  " + name + ": " + ex.Message.Split('\n')[0]);
                }
            }
        }

        /// <summary>Read-only: e-mail templates of the account table, with their language and type.</summary>
        public static void Templates(ServiceClient client)
        {
            var org = client.RetrieveMultiple(new QueryExpression("organization") { ColumnSet = new ColumnSet("languagecode") }).Entities[0].GetAttributeValue<int>("languagecode");
            Console.WriteLine("Organization language: " + org);
            var query = new QueryExpression("template") { ColumnSet = new ColumnSet("title", "templatetypecode", "languagecode", "ispersonal", "ownerid") };
            query.Criteria.AddCondition("templatetypecode", ConditionOperator.Equal, "account");
            foreach (var t in client.RetrieveMultiple(query).Entities)
                Console.WriteLine(t.GetAttributeValue<string>("title") + " | type " + t.GetAttributeValue<string>("templatetypecode") + " | language " + t.GetAttributeValue<int>("languagecode")
                    + " | personal " + t.GetAttributeValue<bool>("ispersonal") + " | owner " + t.GetAttributeValue<EntityReference>("ownerid")?.Name);
        }

        /// <summary>Recent system jobs of the WMREF workflows, with their status and error message (read-only).</summary>
        public static void Jobs(ServiceClient client)
        {
            var query = new QueryExpression("asyncoperation")
            {
                ColumnSet = new ColumnSet("name", "statuscode", "message", "createdon", "regardingobjectid"),
                TopCount = 60,
                Orders = { new OrderExpression("createdon", OrderType.Descending) },
                Criteria =
                {
                    Conditions =
                    {
                        new ConditionExpression("operationtype", ConditionOperator.Equal, 10),
                        new ConditionExpression("name", ConditionOperator.BeginsWith, "WMREF-"),
                    },
                },
            };
            foreach (var job in client.RetrieveMultiple(query).Entities.OrderBy(j => j.GetAttributeValue<string>("name")))
            {
                var status = job.FormattedValues.TryGetValue("statuscode", out var label) ? label : job.GetAttributeValue<OptionSetValue>("statuscode")?.Value.ToString();
                Console.WriteLine(job.GetAttributeValue<DateTime>("createdon").ToString("HH:mm:ss") + "  " + job.GetAttributeValue<string>("name") + "  [" + status + "]  "
                    + job.GetAttributeValue<EntityReference>("regardingobjectid")?.Name + "  " + job.GetAttributeValue<string>("message"));
            }

            Console.WriteLine();
            var accounts = client.RetrieveMultiple(new QueryExpression("account")
            {
                ColumnSet = new ColumnSet("name", "description", "statecode"),
                Criteria = { Conditions = { new ConditionExpression("name", ConditionOperator.BeginsWith, SamplePrefix) } },
                Orders = { new OrderExpression("createdon", OrderType.Descending) },
                TopCount = 8,
            }).Entities;
            foreach (var account in accounts)
            {
                var tasks = client.RetrieveMultiple(new QueryExpression("task")
                {
                    ColumnSet = new ColumnSet("subject"),
                    Criteria = { Conditions = { new ConditionExpression("regardingobjectid", ConditionOperator.Equal, account.Id) } },
                }).Entities.Select(t => t.GetAttributeValue<string>("subject"));
                var emails = client.RetrieveMultiple(new QueryExpression("email")
                {
                    ColumnSet = new ColumnSet("subject"),
                    Criteria = { Conditions = { new ConditionExpression("regardingobjectid", ConditionOperator.Equal, account.Id) } },
                }).Entities.Count;
                Console.WriteLine(account.GetAttributeValue<string>("name") + " | state " + account.GetAttributeValue<OptionSetValue>("statecode")?.Value
                    + " | " + account.GetAttributeValue<string>("description") + " | tasks: " + string.Join("; ", tasks) + " | e-mails: " + emails);
            }
        }

        private static Entity? First(ServiceClient client, string entity, string attribute, string value) =>
            client.RetrieveMultiple(new QueryExpression(entity)
            {
                ColumnSet = new ColumnSet(false),
                Criteria = { Conditions = { new ConditionExpression(attribute, ConditionOperator.Equal, value) } },
            }).Entities.FirstOrDefault();

        private static Guid StableId(string name)
        {
            using var md5 = MD5.Create();
            var bytes = md5.ComputeHash(Encoding.UTF8.GetBytes("WMREF/" + name));
            bytes[7] = (byte)((bytes[7] & 0x0F) | 0x30);
            return new Guid(bytes);
        }
    }
}
