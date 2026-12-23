using System;
using System.Linq;
using DataverseWorkflowMigrator.Core.Audit;
using DataverseWorkflowMigrator.Core.Flow;
using DataverseWorkflowMigrator.Core.Gaps;
using Newtonsoft.Json.Linq;
using Xrm.Workflow.Core.Model;
using Xunit;

namespace DataverseWorkflowMigrator.Core.Tests.Flow
{
    /// <summary>
    /// Flow JSON generated from the synthetic corpus. These tests fix the shape we expect; the shape itself is still to be
    /// confirmed against flows exported from the reference environment and by a real import.
    /// </summary>
    public class FlowGeneratorTests
    {
        private static GeneratedFlow Generate(string file, WorkflowTrigger? trigger = null, FlowGenerationSettings? settings = null)
        {
            var definition = TestData.Definition("WMREF test " + file, TestData.Synthetic(file), trigger: trigger);
            definition.Id = Guid.Parse("33333333-3333-4333-8333-333333333333");
            return new FlowGenerator(new FakeMetadataSource(), settings ?? new FlowGenerationSettings()).Generate(AuditService.BuildModel(definition));
        }

        private static JObject Inputs(JObject action) => (JObject)action["inputs"]!["parameters"]!;

        [Fact]
        public void Trigger_maps_table_message_scope_filtering_columns_and_run_as()
        {
            var flow = Generate("syn-01-update-create.xaml", WorkflowTrigger.FromColumns(true, false, "revenue,name"));

            var trigger = (JObject)flow.Definition["triggers"]![FlowGenerator.TriggerName]!;
            Assert.Equal("OpenApiConnectionWebhook", (string?)trigger["type"]);
            Assert.Equal("SubscribeWebhookTrigger", (string?)trigger["inputs"]!["host"]!["operationId"]);
            var parameters = Inputs(trigger);
            Assert.Equal(4, (int)parameters["subscriptionRequest/message"]!);
            Assert.Equal("account", (string?)parameters["subscriptionRequest/entityname"]);
            Assert.Equal(4, (int)parameters["subscriptionRequest/scope"]!);
            Assert.Equal("revenue,name", (string?)parameters["subscriptionRequest/filteringattributes"]);
            Assert.Equal(3, (int)parameters["subscriptionRequest/runas"]!);
        }

        [Theory]
        [InlineData(true, false, false, 1)]
        [InlineData(false, true, false, 2)]
        [InlineData(false, false, true, 3)]
        [InlineData(true, false, true, 4)]
        [InlineData(true, true, false, 5)]
        [InlineData(false, true, true, 6)]
        [InlineData(true, true, true, 7)]
        public void Trigger_message_combines_create_delete_and_update(bool create, bool delete, bool update, int expected)
        {
            var flow = Generate("syn-01-update-create.xaml", WorkflowTrigger.FromColumns(create, delete, update ? string.Empty : null));

            Assert.Equal(expected, (int)Inputs((JObject)flow.Definition["triggers"]![FlowGenerator.TriggerName]!)["subscriptionRequest/message"]!);
        }

        [Fact]
        public void Related_record_is_read_once_right_after_the_trigger()
        {
            var actions = (JObject)Generate("syn-01-update-create.xaml").Definition["actions"]!;

            var get = (JObject)actions["Get_primarycontactid"]!;
            Assert.Empty((JObject)get["runAfter"]!);
            Assert.Equal("GetItem", (string?)get["inputs"]!["host"]!["operationId"]);
            Assert.Equal("contacts", (string?)Inputs(get)["entityName"]);
            Assert.Equal("@triggerOutputs()?['body/_primarycontactid_value']", (string?)Inputs(get)["recordId"]);
        }

        [Fact]
        public void Update_of_the_primary_record_writes_literals_and_interpolated_text()
        {
            var actions = (JObject)Generate("syn-01-update-create.xaml").Definition["actions"]!;

            var update = (JObject)actions["Update_account_UpdateStep1"]!;
            Assert.Equal("UpdateRecord", (string?)update["inputs"]!["host"]!["operationId"]);
            Assert.Equal("Get_primarycontactid", ((JObject)update["runAfter"]!).Properties().Single().Name);
            Assert.Equal("Workflow step UpdateStep1: Flag the account", (string?)update["description"]);
            var parameters = Inputs(update);
            Assert.Equal("accounts", (string?)parameters["entityName"]);
            Assert.Equal("@triggerOutputs()?['body/accountid']", (string?)parameters["recordId"]);
            Assert.Equal("Reviewed: @{triggerOutputs()?['body/name']}", (string?)parameters["item/description"]);
            Assert.Equal(JTokenType.Boolean, parameters["item/creditonhold"]!.Type);
            Assert.Equal(7, (int)parameters["item/industrycode"]!);
        }

        [Fact]
        public void Create_binds_lookups_and_converts_date_operations()
        {
            var actions = (JObject)Generate("syn-01-update-create.xaml").Definition["actions"]!;

            var parameters = Inputs((JObject)actions["Create_task_CreateStep2"]!);
            Assert.Equal("tasks", (string?)parameters["entityName"]);
            Assert.Equal("Call the \"new\" account", (string?)parameters["item/subject"]);
            Assert.Equal("/accounts(@{triggerOutputs()?['body/accountid']})", (string?)parameters["item/regardingobjectid_account_task@odata.bind"]);
            Assert.Equal("@addToTime(utcNow(), 3, 'Day')", (string?)parameters["item/scheduledend"]);
            Assert.Equal("@outputs('Get_primarycontactid')?['body/fullname']", (string?)parameters["item/description"]);
        }

        [Fact]
        public void Update_of_a_related_record_uses_the_lookup_value()
        {
            var actions = (JObject)Generate("syn-01-update-create.xaml").Definition["actions"]!;

            var parameters = Inputs((JObject)actions["Update_contact_UpdateStep3"]!);
            Assert.Equal("contacts", (string?)parameters["entityName"]);
            Assert.Equal("@triggerOutputs()?['body/_primarycontactid_value']", (string?)parameters["recordId"]);
        }

        [Fact]
        public void Gap_report_lists_every_step_with_its_result()
        {
            var gaps = Generate("syn-01-update-create.xaml").Gaps;

            Assert.Equal(new[] { "UpdateStep1", "CreateStep2", "UpdateStep3" }, gaps.Steps.Select(s => s.StepId));
            Assert.Equal(StepSupport.Automatic, gaps.Steps[0].Support);
            Assert.Equal(StepSupport.Partial, gaps.Steps[1].Support);
            Assert.Contains(gaps.Assumptions, a => a.Contains("Get_primarycontactid"));
            Assert.Contains(gaps.SuggestedTests, t => t.StartsWith("Create a row in the account table"));
        }

        [Fact]
        public void Conditions_become_nested_if_actions_with_otherwise_in_the_last_else()
        {
            var actions = (JObject)Generate("syn-02-conditions.xaml").Definition["actions"]!;

            var condition = (JObject)actions["Condition_ConditionStep1"]!;
            Assert.Equal("If", (string?)condition["type"]);
            var and = (JArray)condition["expression"]!["and"]!;
            Assert.Equal("@triggerOutputs()?['body/revenue']", (string?)and[0]!["greater"]![0]);
            Assert.Equal(1000000m, (decimal)and[0]!["greater"]![1]!);
            Assert.Equal(7, (int)and[1]!["equals"]![1]!);

            var then = (JObject)condition["actions"]!;
            Assert.NotNull(then["Update_account_UpdateStep3"]);
            var nested = (JObject)then["Condition_ConditionStep4"]!;
            Assert.Equal("Update_account_UpdateStep3", ((JObject)nested["runAfter"]!).Properties().Single().Name);
            Assert.Equal("Workflow", (string?)nested["actions"]!["Run_child_flow_ChildWorkflowStep6"]!["type"]);

            var elseIf = (JObject)condition["else"]!["actions"]!["Else_if_ConditionStep1_1"]!;
            Assert.Equal(JTokenType.Null, elseIf["expression"]!["and"]![0]!["equals"]![1]!.Type);
            var assign = Inputs((JObject)elseIf["actions"]!["Assign_account_AssignStep7"]!);
            Assert.Equal("/teams(aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee)", (string?)assign["item/ownerid@odata.bind"]);

            var otherwise = (JObject)elseIf["else"]!["actions"]!;
            var state = Inputs((JObject)otherwise["Change_status_account_SetStateStep9"]!);
            Assert.Equal(1, (int)state["item/statecode"]!);
            Assert.Equal(2, (int)state["item/statuscode"]!);
            Assert.Equal("Cancelled", (string?)otherwise["Stop_cancelled_StopWorkflowStep10"]!["inputs"]!["runStatus"]);
        }

        [Fact]
        public void Custom_activity_calls_a_custom_api_whose_outputs_feed_the_next_steps()
        {
            var flow = Generate("syn-03-waits-custom-v5.xaml");
            var actions = (JObject)flow.Definition["actions"]!;

            Assert.Equal("@{addToTime(triggerOutputs()?['body/createdon'], 2, 'Day')}", (string?)actions["Delay_until_WaitStep1"]!["inputs"]!["until"]!["timestamp"]);
            var call = (JObject)actions["Call_dwm_CalculateDiscount_CustomActivityStep3"]!;
            Assert.Equal("PerformUnboundAction", (string?)call["inputs"]!["host"]!["operationId"]);
            Assert.Equal("dwm_CalculateDiscount", (string?)Inputs(call)["actionName"]);
            Assert.Equal("@triggerOutputs()?['body/revenue']", (string?)Inputs(call)["item/Revenue"]);
            var update = Inputs((JObject)actions["Update_account_UpdateStep4"]!);
            Assert.Equal("@outputs('Call_dwm_CalculateDiscount_CustomActivityStep3')?['body/Summary']", (string?)update["item/description"]);

            var gaps = flow.Gaps;
            Assert.Equal(StepSupport.Partial, gaps.Steps.Single(s => s.StepId == "CustomActivityStep3").Support);
            Assert.Equal(StepSupport.Automatic, gaps.Steps.Single(s => s.StepId == "UpdateStep4").Support);
            Assert.Contains(gaps.ActionsToDo, a => a.StartsWith("Create the unbound Custom API dwm_CalculateDiscount that runs the code of WMRef.Activities.CalculateDiscount (inputs: Revenue, Employees", StringComparison.Ordinal));
        }

        [Fact]
        public void Wait_condition_becomes_a_loop_that_reads_the_row_again_and_pauses()
        {
            var flow = Generate("syn-03-waits-custom-v5.xaml", settings: new FlowGenerationSettings { WaitPollingMinutes = 15 });
            var actions = (JObject)flow.Definition["actions"]!;

            var loop = (JObject)actions["Wait_until_WaitStep5"]!;
            Assert.Equal("Until", (string?)loop["type"]);
            Assert.Equal("P30D", (string?)loop["limit"]!["timeout"]);
            Assert.Equal("@outputs('Read_account_again')?['body/statecode']", (string?)loop["expression"]!["and"]![0]!["equals"]![0]);
            Assert.Equal(1, (int)loop["expression"]!["and"]![0]!["equals"]![1]!);
            var inside = (JObject)loop["actions"]!;
            Assert.Equal("GetItem", (string?)inside["Read_account_again"]!["inputs"]!["host"]!["operationId"]);
            var pause = (JObject)inside["Pause_if_not_met"]!["else"]!["actions"]!["Pause"]!;
            Assert.Equal(15, (int)pause["inputs"]!["interval"]!["count"]!);

            // The steps after the wait follow the loop, and the rest of the flow still reads the trigger outputs.
            Assert.Equal("Wait_until_WaitStep5", ((JObject)actions["Create_email_SendEmailStep7"]!["runAfter"]!).Properties().Single().Name);
            Assert.DoesNotContain("Read_account_again", actions["Create_email_SendEmailStep7"]!.ToString());
            var wait = flow.Gaps.Steps.Single(s => s.StepId == "WaitStep5");
            Assert.Equal(StepSupport.Partial, wait.Support);
            Assert.Contains("every 15 minutes", wait.Reason);
            Assert.Equal(StepSupport.NotConverted, flow.Gaps.Steps.Single(s => s.StepId == "FutureStep8").Support);
            Assert.Equal("Compose", (string?)actions["Manual_step_FutureStep8"]!["type"]);
        }

        [Fact]
        public void Child_workflows_are_generated_in_the_same_bundle_with_a_manual_trigger()
        {
            var childId = Guid.Parse("66666666-6666-4666-8666-666666666666");
            var parent = TestData.Definition("Parent", TestData.Synthetic("syn-06-waits-email-child.xaml"));
            parent.Id = Guid.Parse("33333333-3333-4333-8333-333333333333");
            var child = TestData.Definition("Child", TestData.Synthetic("syn-01-update-create.xaml"), trigger: WorkflowTrigger.FromColumns(true, false, null));
            child.Id = childId;
            var generator = new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings());

            var flows = FlowBundle.Build(generator, AuditService.BuildModel(parent), id => id == childId ? AuditService.BuildModel(child) : null);

            Assert.Equal(2, flows.Count);
            var childFlow = flows[1];
            Assert.Equal(FlowBundle.FlowId(childId, childCopy: true), childFlow.FlowId);
            Assert.EndsWith("(child flow)", childFlow.Name);
            Assert.NotNull(childFlow.Definition["triggers"]![FlowGenerator.ManualTriggerName]);
            var run = (JObject)flows[0].Definition["actions"]!["Run_child_flow_ChildWorkflowStep3"]!;
            Assert.Equal(childFlow.FlowId.ToString("D"), (string?)run["inputs"]!["host"]!["workflowReferenceName"]);
            Assert.Equal(StepSupport.Automatic, flows[0].Gaps.Steps.Single(s => s.StepId == "ChildWorkflowStep3").Support);
        }

        [Fact]
        public void Child_workflow_that_cannot_be_read_is_reported_on_the_parent()
        {
            var flows = FlowBundle.Build(new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings()),
                AuditService.BuildModel(TestData.Definition("Parent", TestData.Synthetic("syn-06-waits-email-child.xaml"))), _ => null);

            Assert.Single(flows);
            var outcome = flows[0].Gaps.Steps.Single(s => s.StepId == "ChildWorkflowStep3");
            Assert.Equal(StepSupport.Partial, outcome.Support);
            Assert.Contains("not in this solution", outcome.Reason);
        }

        [Fact]
        public void Gap_report_is_written_in_french_with_every_generated_note_translated()
        {
            foreach (var file in new[] { "syn-01-update-create.xaml", "syn-02-conditions.xaml", "syn-03-waits-custom-v5.xaml", "syn-05-action-text-add.xaml", "syn-06-waits-email-child.xaml", "syn-07-assign-template.xaml" })
            {
                var gaps = Generate(file, settings: new FlowGenerationSettings { Language = "fr" }).Gaps;

                var notes = gaps.Steps.SelectMany(s => s.Notes).Concat(gaps.BehaviourDifferences).Concat(gaps.Assumptions).Concat(gaps.ActionsToDo).Concat(gaps.SuggestedTests);
                Assert.All(notes, note => Assert.NotEqual(note, GapText.Translate("fr", note)));

                var markdown = GapReportWriter.ToMarkdown(gaps);
                Assert.StartsWith("# Rapport d'écarts : ", markdown);
                Assert.Contains("## Taux de conversion", markdown);
                Assert.Contains("## Tests suggérés", markdown);
            }
        }

        [Fact]
        public void Manual_step_text_in_the_flow_follows_the_language()
        {
            var actions = (JObject)Generate("syn-03-waits-custom-v5.xaml", settings: new FlowGenerationSettings { Language = "fr" }).Definition["actions"]!;

            Assert.StartsWith("ÉTAPE MANUELLE FutureStep8", (string?)actions["Manual_step_FutureStep8"]!["inputs"]);
        }

        [Fact]
        public void Client_data_references_the_connection_reference()
        {
            var flow = Generate("syn-01-update-create.xaml", settings: new FlowGenerationSettings { ConnectionReferenceLogicalName = "dwm_dataverse", NamePrefix = "[X] " });

            Assert.Equal("[X] WMREF test syn-01-update-create.xaml", flow.Name);
            Assert.Equal("dwm_dataverse", (string?)flow.ClientData["properties"]!["connectionReferences"]![FlowGenerator.ConnectorName]!["connection"]!["connectionReferenceLogicalName"]);
            Assert.Equal("1.0.0.0", (string?)flow.ClientData["schemaVersion"]);
        }

        [Fact]
        public void Flow_id_is_stable_for_a_workflow()
        {
            Assert.Equal(Generate("syn-01-update-create.xaml").FlowId, Generate("syn-02-conditions.xaml").FlowId);
            Assert.Equal('5', GeneratedFlow.StableId("x").ToString("D")[14]);
            Assert.NotEqual(GeneratedFlow.StableId("x"), GeneratedFlow.StableId("y"));
        }

        [Fact]
        public void Real_time_workflow_converted_to_a_flow_reports_that_it_becomes_asynchronous()
        {
            var definition = TestData.Definition("Real time", TestData.Synthetic("syn-01-update-create.xaml"), WorkflowMode.RealTime,
                WorkflowTrigger.FromColumns(true, false, null, createStage: 20));

            var gaps = new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings()).Generate(AuditService.BuildModel(definition)).Gaps;

            Assert.Contains(gaps.BehaviourDifferences, d => d.Contains("asynchronous") && d.Contains("real-time"));
            Assert.Contains(gaps.BehaviourDifferences, d => d.Contains("pre-operation"));
            Assert.Contains(gaps.ActionsToDo, a => a.Contains("C# plug-in"));
        }

        [Fact]
        public void Waits_become_delay_until_with_exact_date_arithmetic()
        {
            var flow = Generate("syn-06-waits-email-child.xaml");
            var actions = (JObject)flow.Definition["actions"]!;

            Assert.Equal("@{addToTime(utcNow(), 1, 'Day')}", (string?)actions["Delay_until_WaitStep1"]!["inputs"]!["until"]!["timestamp"]);
            Assert.Equal("@{addToTime(addToTime(triggerOutputs()?['body/createdon'], 2, 'Hour'), 30, 'Minute')}",
                (string?)actions["Delay_until_WaitStep4"]!["inputs"]!["until"]!["timestamp"]);
            Assert.Equal(StepSupport.Automatic, flow.Gaps.Steps.Single(s => s.StepId == "WaitStep1").Support);
            Assert.Equal(StepSupport.Automatic, flow.Gaps.Steps.Single(s => s.StepId == "WaitStep4").Support);
            Assert.Contains(flow.Gaps.BehaviourDifferences, d => d.Contains("30 days"));
        }

        [Fact]
        public void Nested_waits_of_WMREF_11_keep_their_own_dates()
        {
            // "Two minutes after creation", whose steps hold "Wait a day": read with the date of the inner wait up to 1.2026.12.23.
            var definition = TestData.Definition("WMREF-11", TestData.Reference("wmref-11-account-create-timed-waits.xaml"));
            var flow = new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings()).Generate(AuditService.BuildModel(definition));
            var actions = (JObject)flow.Definition["actions"]!;

            Assert.Equal("@{addToTime(triggerOutputs()?['body/createdon'], 2, 'Minute')}", (string?)actions["Delay_until_WaitStep1"]!["inputs"]!["until"]!["timestamp"]);
            Assert.Equal("@{addToTime(utcNow(), 1, 'Day')}", (string?)actions["Delay_until_WaitStep4"]!["inputs"]!["until"]!["timestamp"]);
            Assert.Equal(StepSupport.Automatic, flow.Gaps.Steps.Single(s => s.StepId == "WaitStep1").Support);
            Assert.Equal(StepSupport.Automatic, flow.Gaps.Steps.Single(s => s.StepId == "WaitStep4").Support);
        }

        [Fact]
        public void Steps_of_a_parallel_wait_branch_are_reported_not_lost()
        {
            var flow = Generate("syn-13-wait-several-branches.xaml");
            var actions = (JObject)flow.Definition["actions"]!;

            var wait = flow.Gaps.Steps.Single(s => s.StepId == "ConditionStep1");
            Assert.Equal(StepSupport.Partial, wait.Support);
            Assert.Contains(wait.Notes, n => n.Contains("parallel branches of the wait are not converted (1)"));

            // The first branch is converted after the wait; the second is a Manual step, and its step is reported.
            Assert.NotEqual(StepSupport.NotConverted, flow.Gaps.Steps.Single(s => s.StepId == "Step1").Support);
            Assert.Contains(actions.Properties(), p => p.Name.StartsWith("Update_contact", StringComparison.Ordinal));
            var other = flow.Gaps.Steps.Single(s => s.StepId == "Step2");
            Assert.Equal(StepSupport.NotConverted, other.Support);
            Assert.Contains("parallel wait branch of ConditionStep1", other.Reason);
            var manual = (string?)actions.Properties().Single(p => p.Name.StartsWith("Manual_step_ConditionStep1_branch_2", StringComparison.Ordinal)).Value["inputs"];
            Assert.Contains("Update account (name)", manual);
        }

        [Fact]
        public void Update_of_the_triggering_row_on_other_columns_explains_the_designer_warning()
        {
            // As WMREF-02, run for real: started by telephone1, it writes other columns and never starts itself again.
            var gaps = Generate("syn-01-update-create.xaml", WorkflowTrigger.FromColumns(false, false, "telephone1")).Gaps;

            var note = Assert.Single(gaps.Assumptions, a => a.Contains("infinite trigger loop"));
            Assert.Contains("(description, creditonhold, industrycode)", note);
            Assert.Contains("(telephone1)", note);
            Assert.DoesNotContain(gaps.ActionsToDo, a => a.StartsWith("Infinite loop", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("telephone1,creditonhold", "a column its trigger watches (creditonhold)")]
        [InlineData("", "a trigger that watches every column (description, creditonhold, industrycode)")]
        public void Update_of_a_watched_column_of_the_triggering_row_is_a_loop_to_fix(string watched, string expected)
        {
            var gaps = Generate("syn-01-update-create.xaml", WorkflowTrigger.FromColumns(false, false, watched)).Gaps;

            Assert.Contains(gaps.ActionsToDo, a => a.StartsWith("Infinite loop", StringComparison.Ordinal) && a.Contains(expected));
            Assert.DoesNotContain(gaps.Assumptions, a => a.Contains("infinite trigger loop"));
        }

        [Fact]
        public void Loop_notes_are_translated()
        {
            var gaps = Generate("syn-01-update-create.xaml", WorkflowTrigger.FromColumns(false, false, "creditonhold"), new FlowGenerationSettings { Language = "fr" }).Gaps;

            Assert.Contains(GapReportWriter.ToMarkdown(gaps).Split('\n'), l => l.Contains("Boucle infinie : le flow met à jour la ligne qui le déclenche, sur une colonne surveillée par son déclencheur (creditonhold)"));
            var safe = Generate("syn-01-update-create.xaml", WorkflowTrigger.FromColumns(false, false, "telephone1"), new FlowGenerationSettings { Language = "fr" }).Gaps;
            Assert.Contains(GapReportWriter.ToMarkdown(safe).Split('\n'), l => l.Contains("il ne se relance pas"));
        }

        [Fact]
        public void A_timeout_branch_of_a_wait_is_named_as_such()
        {
            // The shape of the Microsoft contract workflows: wait for a status, or a timeout branch with its own steps.
            var status = new ComparisonCondition(new FieldValue(RecordReference.Primary("account"), "statecode"), "Equal", new[] { new LiteralValue(LiteralType.OptionSet, "1") });
            var timeoutStep = new StopStep("StopWorkflowStep8", null, true, null);
            var wait = new WaitStep("WaitStep4", null, status, new CurrentTimeValue(), Array.Empty<Step>(),
                new[] { new ConditionBranch(new UnknownCondition("WaitTimeoutStep7_condition"), new Step[] { timeoutStep }) });
            var model = new WorkflowModel(Guid.Parse("44444444-4444-4444-8444-444444444444"), "Timeout branch", "account", WorkflowMode.Background,
                WorkflowScope.Organization, WorkflowRunAs.Owner, WorkflowTrigger.FromColumns(true, false, null), new Step[] { wait });

            var flow = new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings()).Generate(model);

            var manual = (string?)((JObject)flow.Definition["actions"]!)["Manual_step_WaitStep4_branch_2"]!["inputs"];
            Assert.Contains("Parallel wait branch 2 of WaitStep4 (timeout): Stop workflow (canceled)", manual);
            Assert.Equal(StepSupport.NotConverted, flow.Gaps.Steps.Single(s => s.StepId == "StopWorkflowStep8").Support);
        }

        [Fact]
        public void Child_workflow_runs_the_child_flow_derived_from_its_id()
        {
            var flow = Generate("syn-06-waits-email-child.xaml");
            var run = (JObject)flow.Definition["actions"]!["Run_child_flow_ChildWorkflowStep3"]!;

            Assert.Equal("Workflow", (string?)run["type"]);
            Assert.Equal(GeneratedFlow.StableId("66666666-6666-4666-8666-666666666666").ToString("D"), (string?)run["inputs"]!["host"]!["workflowReferenceName"]);
            Assert.Equal("@triggerOutputs()?['body/accountid']", (string?)run["inputs"]!["body"]!["text"]);
            Assert.Equal("Delay_until_WaitStep1", ((JObject)run["runAfter"]!).Properties().Single().Name);
            Assert.Contains(flow.Gaps.ActionsToDo, a => a.Contains("66666666-6666-4666-8666-666666666666"));
        }

        [Fact]
        public void Email_gets_activity_parties_and_is_sent()
        {
            var flow = Generate("syn-06-waits-email-child.xaml");
            var actions = (JObject)flow.Definition["actions"]!;

            var create = Inputs((JObject)actions["Create_email_SendEmailStep6"]!);
            Assert.Equal("Welcome", (string?)create["item/subject"]);
            var parties = (JArray)create["item/email_activity_parties"]!;
            Assert.Equal(2, parties.Count);
            Assert.Equal(1, (int)parties[0]!["participationtypemask"]!);
            Assert.Equal("/systemusers(bbbbbbbb-cccc-4ddd-8eee-ffffffffffff)", (string?)parties[0]!["partyid_systemuser@odata.bind"]);
            Assert.Equal(2, (int)parties[1]!["participationtypemask"]!);
            Assert.Equal("/contacts(@{triggerOutputs()?['body/_primarycontactid_value']})", (string?)parties[1]!["partyid_contact@odata.bind"]);

            var send = Inputs((JObject)actions["Send_email"]!);
            Assert.Equal("Microsoft.Dynamics.CRM.SendEmail", (string?)send["actionName"]);
            Assert.Equal(StepSupport.Automatic, flow.Gaps.Steps.Single(s => s.StepId == "SendEmailStep6").Support);
        }

        [Fact]
        public void Owner_recipient_reads_the_table_of_the_row_from_the_lookup_annotation()
        {
            var owner = new FieldValue(RecordReference.Primary("account"), "ownerid");
            var email = new SendEmailStep("SendEmailStep1", null, new[] { new FieldAssignment("to", new FirstNonNullValue(new[] { owner })) }, false, null);

            var flow = GenerateModel(email);
            var party = (string?)((JArray)Inputs((JObject)flow.Definition["actions"]!["Create_email_SendEmailStep1"]!)["item/email_activity_parties"]!)[0];

            Assert.Equal("@json(concat('{\"participationtypemask\":2,\"partyid_', triggerOutputs()?['body/_ownerid_value@Microsoft.Dynamics.CRM.lookuplogicalname'], "
                + "'@odata.bind\":\"/', triggerOutputs()?['body/_ownerid_value@Microsoft.Dynamics.CRM.lookuplogicalname'], 's(', triggerOutputs()?['body/_ownerid_value'], ')\"}'))", party);
        }

        [Fact]
        public void Email_from_a_template_is_rendered_by_instantiate_template_then_sent()
        {
            var template = Guid.Parse("77777777-7777-4777-8777-777777777777");
            var to = new FieldValue(RecordReference.Primary("account"), "primarycontactid");
            var email = new SendEmailStep("SendEmailStep1", "Template", new[] { new FieldAssignment("to", to) }, true, template);

            var flow = GenerateModel(email);
            var actions = (JObject)flow.Definition["actions"]!;

            var render = Inputs((JObject)actions["Render_template_SendEmailStep1"]!);
            Assert.Equal("InstantiateTemplate", (string?)render["actionName"]);
            Assert.Equal(template.ToString("D"), (string?)render["item/TemplateId"]);
            Assert.Equal("account", (string?)render["item/ObjectType"]);
            var create = Inputs((JObject)actions["Create_email"]!);
            Assert.Equal("@first(outputs('Render_template_SendEmailStep1')?['body/value'])?['subject']", (string?)create["item/subject"]);
            Assert.Equal("Render_template_SendEmailStep1", ((JObject)actions["Create_email"]!["runAfter"]!).Properties().Single().Name);
            Assert.Equal(StepSupport.Partial, flow.Gaps.Steps.Single().Support);
        }

        [Fact]
        public void Perform_action_is_a_bound_action_and_its_output_feeds_the_condition()
        {
            var flow = Generate("syn-05-action-text-add.xaml");
            var actions = (JObject)flow.Definition["actions"]!;

            var perform = Inputs((JObject)actions["Perform_syn_RequestApproval_InvokeSdkMessageStep2"]!);
            Assert.Equal("PerformBoundAction", (string?)actions["Perform_syn_RequestApproval_InvokeSdkMessageStep2"]!["inputs"]!["host"]!["operationId"]);
            Assert.Equal("accounts", (string?)perform["entityName"]);
            Assert.Equal("Microsoft.Dynamics.CRM.syn_RequestApproval", (string?)perform["actionName"]);
            Assert.Equal("@triggerOutputs()?['body/accountid']", (string?)perform["recordId"]);
            Assert.Equal(30L, (long)perform["item/DelayDays"]!);

            var condition = (JObject)actions["Condition_ConditionStep3"]!;
            Assert.Equal("@outputs('Perform_syn_RequestApproval_InvokeSdkMessageStep2')?['body/Approved']", (string?)condition["expression"]!["and"]![0]!["equals"]![0]);
            Assert.All(flow.Gaps.Steps, s => Assert.Equal(StepSupport.Automatic, s.Support));
        }

        [Fact]
        public void On_demand_workflow_gets_a_manual_trigger_reads_its_row_and_responds()
        {
            var flow = Generate("syn-01-update-create.xaml", WorkflowTrigger.FromColumns(false, false, null, onDemand: true));
            var definition = flow.Definition;

            var trigger = (JObject)definition["triggers"]![FlowGenerator.ManualTriggerName]!;
            Assert.Equal("Request", (string?)trigger["type"]);
            Assert.Equal("Button", (string?)trigger["kind"]);
            var actions = (JObject)definition["actions"]!;
            var read = (JObject)actions["Get_account_row"]!;
            Assert.Equal("@triggerBody()?['text']", (string?)Inputs(read)["recordId"]);
            var update = Inputs((JObject)actions["Update_account_UpdateStep1"]!);
            Assert.Equal("@outputs('Get_account_row')?['body/accountid']", (string?)update["recordId"]);
            Assert.DoesNotContain("triggerOutputs()", definition.ToString());
            var response = actions.Properties().Last();
            Assert.Equal("Response", (string?)response.Value["type"]);
            Assert.Contains(flow.Gaps.BehaviourDifferences, d => d.Contains("manual trigger"));
        }

        [Fact]
        public void Designer_assign_and_template_email_convert_with_owner_regarding_and_recipient()
        {
            var flow = Generate("syn-07-assign-template.xaml");
            var actions = (JObject)flow.Definition["actions"]!;

            var assign = Inputs((JObject)actions["Assign_account_AssignStep1"]!);
            Assert.Equal("/systemusers(dddddddd-1111-4222-8333-444444444444)", (string?)assign["item/ownerid@odata.bind"]);
            Assert.Equal(StepSupport.Automatic, flow.Gaps.Steps.Single(s => s.StepId == "AssignStep1").Support);

            var render = Inputs((JObject)actions["Render_template_SendEmailStep2"]!);
            Assert.Equal("eeeeeeee-5555-4666-8777-888888888888", (string?)render["item/TemplateId"]);
            var create = Inputs((JObject)actions["Create_email"]!);
            Assert.Equal("/accounts(@{triggerOutputs()?['body/accountid']})", (string?)create["item/regardingobjectid_account_email@odata.bind"]);
            Assert.Equal("/contacts(@{triggerOutputs()?['body/_primarycontactid_value']})", (string?)((JArray)create["item/email_activity_parties"]!)[0]!["partyid_contact@odata.bind"]);
            var template = flow.Gaps.Steps.Single(s => s.StepId == "SendEmailStep2");
            Assert.Equal(StepSupport.Partial, template.Support);
            Assert.Single(template.Notes);
        }

        [Fact]
        public void Record_url_value_is_reported_not_written()
        {
            var url = new FieldValue(RecordReference.Primary("account"), "!process_custom_attribute_posturl_");
            var create = new CreateStep("CreateStep1", null, "task", new[] { new FieldAssignment("description", new TextTemplate(new ValueExpression[] { new LiteralValue(LiteralType.String, "Open "), url })) });

            var flow = GenerateModel(create);

            var outcome = flow.Gaps.Steps.Single();
            Assert.Equal(StepSupport.Partial, outcome.Support);
            Assert.Contains("record URL", outcome.Reason);
            Assert.Null(Inputs((JObject)flow.Definition["actions"]!["Create_task_CreateStep1"]!)["item/description"]);
        }

        private static GeneratedFlow GenerateModel(params Step[] steps)
        {
            var model = new WorkflowModel(Guid.Parse("33333333-3333-4333-8333-333333333333"), "Model test", "account", WorkflowMode.Background,
                WorkflowScope.Organization, WorkflowRunAs.Owner, WorkflowTrigger.FromColumns(true, false, null), steps);
            return new FlowGenerator(new FakeMetadataSource(), new FlowGenerationSettings()).Generate(model);
        }

        [Fact]
        public void Markdown_report_has_the_sections_of_the_specification()
        {
            var markdown = GapReportWriter.ToMarkdown(Generate("syn-02-conditions.xaml").Gaps);

            Assert.Contains("## Conversion rate", markdown);
            Assert.Contains("| ChildWorkflowStep6: Notify | Start child workflow | Partial |", markdown);
            Assert.Contains("## Behaviour differences", markdown);
            Assert.Contains("## Suggested tests", markdown);
        }
    }
}
