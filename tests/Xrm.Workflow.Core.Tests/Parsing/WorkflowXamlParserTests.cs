using System;
using System.Linq;
using Xrm.Workflow.Core.Model;
using Xrm.Workflow.Core.Parsing;
using Xunit;

namespace Xrm.Workflow.Core.Tests.Parsing
{
    /// <summary>Parser behaviour on the synthetic corpus (corpus/synthetic). Not yet checked against exported workflows.</summary>
    public class WorkflowXamlParserTests
    {
        [Fact]
        public void Update_step_reads_literals_and_text_with_dynamic_parts()
        {
            var result = Corpus.ParseSynthetic("syn-01-update-create.xaml");

            Assert.Null(result.Error);
            var update = Assert.IsType<UpdateStep>(result.Steps[0]);
            Assert.Equal("UpdateStep1", update.Id);
            Assert.Equal("Flag the account", update.Description);
            Assert.Equal(RecordKind.Primary, update.Record.Kind);
            Assert.Equal("account", update.Record.Entity);
            Assert.Equal(new[] { "description", "creditonhold", "industrycode" }, update.Assignments.Select(a => a.Attribute));

            var text = Assert.IsType<TextTemplate>(update.Assignments[0].Value);
            Assert.Equal("Reviewed: {name}", text.ToString());
            Assert.Equal("name", Assert.Single(text.Fields).Attribute);

            var flag = Assert.IsType<LiteralValue>(update.Assignments[1].Value);
            Assert.Equal(LiteralType.Boolean, flag.Type);
            Assert.Equal("true", flag.Text);

            var industry = Assert.IsType<LiteralValue>(update.Assignments[2].Value);
            Assert.Equal(LiteralType.OptionSet, industry.Type);
            Assert.Equal("7", industry.Text);
        }

        [Fact]
        public void Create_step_reads_lookup_date_operation_and_related_value()
        {
            var result = Corpus.ParseSynthetic("syn-01-update-create.xaml");

            var create = Assert.IsType<CreateStep>(result.Steps[1]);
            Assert.Equal("CreateStep2", create.Id);
            Assert.Equal("task", create.Entity);

            var subject = Assert.IsType<LiteralValue>(create.Assignments.Single(a => a.Attribute == "subject").Value);
            Assert.Equal("Call the \"new\" account", subject.Text);

            var regarding = Assert.IsType<FieldValue>(create.Assignments.Single(a => a.Attribute == "regardingobjectid").Value);
            Assert.Equal(RecordKind.Primary, regarding.Record.Kind);
            Assert.Equal("accountid", regarding.Attribute);

            var due = Assert.IsType<OperationValue>(create.Assignments.Single(a => a.Attribute == "scheduledend").Value);
            Assert.Equal("AddDays", due.Operator);
            Assert.IsType<CurrentTimeValue>(due.Operands[0]);
            Assert.Equal("3", Assert.IsType<LiteralValue>(due.Operands[1]).Text);

            var related = Assert.IsType<FieldValue>(create.Assignments.Single(a => a.Attribute == "description").Value);
            Assert.Equal(RecordKind.Related, related.Record.Kind);
            Assert.Equal("primarycontactid", related.Record.LookupAttribute);
            Assert.Equal("contact", related.Record.Entity);
        }

        [Fact]
        public void Update_of_a_related_record_targets_the_lookup()
        {
            var result = Corpus.ParseSynthetic("syn-01-update-create.xaml");

            var update = Assert.IsType<UpdateStep>(result.Steps[2]);
            Assert.Equal(RecordKind.Related, update.Record.Kind);
            Assert.Equal("primarycontactid", update.Record.LookupAttribute);
            Assert.Equal("contact", update.Record.Entity);
            Assert.Equal("jobtitle", Assert.Single(update.Assignments).Attribute);
            Assert.Equal(3, result.Steps.Count);
        }

        [Fact]
        public void Condition_reads_if_otherwise_if_and_otherwise_branches()
        {
            var result = Corpus.ParseSynthetic("syn-02-conditions.xaml");

            Assert.Null(result.Error);
            var condition = Assert.IsType<ConditionStep>(Assert.Single(result.Steps));
            Assert.Equal("ConditionStep1", condition.Id);
            Assert.Equal("Segment by revenue", condition.Description);
            Assert.Equal(3, condition.Branches.Count);

            var and = Assert.IsType<LogicalCondition>(condition.Branches[0].Condition);
            Assert.False(and.IsOr);
            var revenue = Assert.IsType<ComparisonCondition>(and.Left);
            Assert.Equal("revenue", Assert.IsType<FieldValue>(revenue.Operand).Attribute);
            Assert.Equal("GreaterThan", revenue.Operator);
            var amount = Assert.IsType<LiteralValue>(Assert.Single(revenue.Values));
            Assert.Equal(LiteralType.Money, amount.Type);
            Assert.Equal("1000000", amount.Text);
            var industry = Assert.IsType<ComparisonCondition>(and.Right);
            Assert.Equal(LiteralType.OptionSet, Assert.IsType<LiteralValue>(Assert.Single(industry.Values)).Type);

            var isNull = Assert.IsType<ComparisonCondition>(condition.Branches[1].Condition);
            Assert.Equal("Null", isNull.Operator);
            Assert.Empty(isNull.Values);

            Assert.Null(condition.Branches[2].Condition);
        }

        [Fact]
        public void Condition_branches_hold_their_steps_including_a_nested_condition()
        {
            var condition = (ConditionStep)Corpus.ParseSynthetic("syn-02-conditions.xaml").Steps[0];

            var then = condition.Branches[0].Steps;
            Assert.IsType<UpdateStep>(then[0]);
            var nested = Assert.IsType<ConditionStep>(then[1]);
            Assert.Equal("ConditionStep4", nested.Id);
            var nestedBranch = Assert.Single(nested.Branches);
            Assert.Equal("NotNull", Assert.IsType<ComparisonCondition>(nestedBranch.Condition).Operator);
            var child = Assert.IsType<ChildWorkflowStep>(Assert.Single(nestedBranch.Steps));
            Assert.Equal(Guid.Parse("11111111-2222-4333-8444-555555555555"), child.WorkflowId);

            var assign = Assert.IsType<AssignStep>(Assert.Single(condition.Branches[1].Steps));
            Assert.Equal("To the review team", assign.Description);
            var team = Assert.IsType<LiteralValue>(assign.Owner);
            Assert.Equal(LiteralType.EntityReference, team.Type);
            Assert.Equal("team", team.Entity);
            Assert.Equal("aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee", team.Text);

            var otherwise = condition.Branches[2].Steps;
            var state = Assert.IsType<SetStateStep>(otherwise[0]);
            Assert.Equal(1, state.State);
            Assert.Equal(2, state.Status);
            var stop = Assert.IsType<StopStep>(otherwise[1]);
            Assert.True(stop.Canceled);
            Assert.Equal("The account is not eligible", Assert.IsType<LiteralValue>(stop.Message).Text);
        }

        [Fact]
        public void Assembly_version_5_reads_like_version_9()
        {
            var result = Corpus.ParseSynthetic("syn-03-waits-custom-v5.xaml");

            Assert.Null(result.Error);
            Assert.Equal(new[] { "WaitStep1", "UpdateStep4", "WaitStep5" }, result.Steps.Select(s => s.Id));
        }

        [Fact]
        public void Timeout_wait_reads_the_date_and_the_steps_after_it()
        {
            var wait = Assert.IsType<WaitStep>(Corpus.ParseSynthetic("syn-03-waits-custom-v5.xaml").Steps[0]);

            Assert.True(wait.IsTimeout);
            var until = Assert.IsType<OperationValue>(wait.Until);
            Assert.Equal("AddDays", until.Operator);
            Assert.Equal("createdon", Assert.IsType<FieldValue>(until.Operands[0]).Attribute);

            var custom = Assert.IsType<CustomActivityStep>(Assert.Single(wait.Steps));
            Assert.Equal("WMRef.Activities.CalculateDiscount", custom.TypeName);
            Assert.Equal("WMRef.Activities", custom.AssemblyName);
            Assert.Equal(new[] { "Revenue", "Employees", "Account" }, custom.Inputs.Select(i => i.Key));
            Assert.Equal("revenue", Assert.IsType<FieldValue>(custom.Inputs[0].Value).Attribute);
            Assert.Equal(new[] { "DiscountRate", "Summary" }, custom.Outputs);
        }

        [Fact]
        public void Output_of_a_custom_activity_is_a_step_output_value()
        {
            var update = Assert.IsType<UpdateStep>(Corpus.ParseSynthetic("syn-03-waits-custom-v5.xaml").Steps[1]);

            var output = Assert.IsType<StepOutputValue>(Assert.Single(update.Assignments).Value);
            Assert.Equal("CustomActivityStep3", output.StepId);
            Assert.Equal("Summary", output.Output);
        }

        [Fact]
        public void Wait_condition_holds_send_email_custom_element_and_unknown_activity()
        {
            var wait = Assert.IsType<WaitStep>(Corpus.ParseSynthetic("syn-03-waits-custom-v5.xaml").Steps[2]);

            Assert.False(wait.IsTimeout);
            var condition = Assert.IsType<ComparisonCondition>(wait.Condition);
            Assert.Equal("statecode", Assert.IsType<FieldValue>(condition.Operand).Attribute);

            Assert.Equal(3, wait.Steps.Count);
            var email = Assert.IsType<SendEmailStep>(wait.Steps[0]);
            Assert.False(email.UsesTemplate);
            Assert.Equal("Account closed", Assert.IsType<LiteralValue>(Assert.Single(email.Assignments).Value).Text);

            var legacy = Assert.IsType<CustomActivityStep>(wait.Steps[1]);
            Assert.Equal("Legacy.Tools.ArchiveRecord", legacy.TypeName);

            var unknown = Assert.IsType<UnknownStep>(wait.Steps[2]);
            Assert.Equal("SomethingNew", unknown.Activity);
            Assert.Equal("FutureStep8", unknown.Id);
            Assert.Equal("Not known yet", unknown.Description);
        }

        [Fact]
        public void Text_joined_with_add_is_a_text_template_and_lookup_in_first_non_null_keeps_its_field()
        {
            var result = Corpus.ParseSynthetic("syn-05-action-text-add.xaml");

            Assert.Null(result.Error);
            var create = Assert.IsType<CreateStep>(result.Steps[0]);
            var subject = Assert.IsType<TextTemplate>(create.Assignments.Single(a => a.Attribute == "subject").Value);
            Assert.Equal("Account: {name}", subject.ToString());

            var regarding = Assert.IsType<FirstNonNullValue>(create.Assignments.Single(a => a.Attribute == "regardingobjectid").Value);
            Assert.Equal("accountid", Assert.IsType<FieldValue>(Assert.Single(regarding.Candidates)).Attribute);
        }

        [Fact]
        public void Perform_action_reads_message_inputs_through_conversions_and_output_reused_in_a_condition()
        {
            var result = Corpus.ParseSynthetic("syn-05-action-text-add.xaml");

            var action = Assert.IsType<ActionStep>(result.Steps[1]);
            Assert.Equal("InvokeSdkMessageStep2", action.Id);
            Assert.Equal("Ask for approval", action.Description);
            Assert.Equal("syn_RequestApproval", action.MessageName);
            Assert.Equal("account", action.Entity);
            Assert.Equal(new[] { "DelayDays", "Target" }, action.Inputs.Select(i => i.Key));
            Assert.Equal("30", Assert.IsType<LiteralValue>(action.Inputs[0].Value).Text);
            var target = Assert.IsType<FirstNonNullValue>(action.Inputs[1].Value);
            Assert.Equal("accountid", Assert.IsType<FieldValue>(Assert.Single(target.Candidates)).Attribute);
            Assert.Equal("Approved", Assert.Single(action.Outputs));

            var condition = Assert.IsType<ConditionStep>(result.Steps[2]);
            var comparison = Assert.IsType<ComparisonCondition>(condition.Branches[0].Condition);
            var output = Assert.IsType<StepOutputValue>(comparison.Operand);
            Assert.Equal("InvokeSdkMessageStep2", output.StepId);
            Assert.Equal("Approved", output.Output);
            Assert.Equal(3, result.Steps.Count);
        }

        [Fact]
        public void Wait_for_a_duration_is_the_start_time_plus_the_designer_time_span()
        {
            var result = Corpus.ParseSynthetic("syn-06-waits-email-child.xaml");

            Assert.Null(result.Error);
            var wait = Assert.IsType<WaitStep>(result.Steps[0]);
            Assert.True(wait.IsTimeout);
            Assert.Equal("Wait a day", wait.Description);
            var until = Assert.IsType<OperationValue>(wait.Until);
            Assert.Equal("Add", until.Operator);
            Assert.IsType<CurrentTimeValue>(until.Operands[0]);
            var span = Assert.IsType<DurationValue>(until.Operands[1]);
            Assert.Equal(1, span.Days);
            Assert.Equal("1 day", span.ToString());

            var child = Assert.IsType<ChildWorkflowStep>(Assert.Single(wait.Steps));
            Assert.Equal(Guid.Parse("66666666-6666-4666-8666-666666666666"), child.WorkflowId);
            Assert.Equal(RecordKind.Primary, child.Record.Kind);
        }

        [Fact]
        public void Wait_until_a_date_column_plus_an_offset_ignores_the_empty_date_guard()
        {
            var result = Corpus.ParseSynthetic("syn-06-waits-email-child.xaml");

            var wait = Assert.IsType<WaitStep>(result.Steps[1]);
            Assert.True(wait.IsTimeout);
            var until = Assert.IsType<OperationValue>(wait.Until);
            Assert.Equal("Add", until.Operator);
            var column = Assert.IsType<FieldValue>(Assert.IsType<FirstNonNullValue>(until.Operands[0]).Candidates.Single());
            Assert.Equal("createdon", column.Attribute);
            Assert.Equal("2 hours 30 minutes", Assert.IsType<DurationValue>(until.Operands[1]).ToString());
        }

        [Fact]
        public void Email_reads_a_fixed_sender_and_a_lookup_recipient()
        {
            var result = Corpus.ParseSynthetic("syn-06-waits-email-child.xaml");

            var email = Assert.IsType<SendEmailStep>(Assert.Single(((WaitStep)result.Steps[1]).Steps));
            Assert.False(email.UsesTemplate);
            var from = Assert.IsType<LiteralValue>(email.Assignments.Single(a => a.Attribute == "from").Value);
            Assert.Equal(LiteralType.EntityReference, from.Type);
            Assert.Equal("systemuser", from.Entity);
            Assert.Equal("bbbbbbbb-cccc-4ddd-8eee-ffffffffffff", from.Text);
            var to = Assert.IsType<FirstNonNullValue>(email.Assignments.Single(a => a.Attribute == "to").Value);
            Assert.Equal("primarycontactid", Assert.IsType<FieldValue>(Assert.Single(to.Candidates)).Attribute);
        }

        [Fact]
        public void Assign_to_a_fixed_user_keeps_the_owner_table_through_the_designer_wrappers()
        {
            var result = Corpus.ParseSynthetic("syn-07-assign-template.xaml");

            Assert.Null(result.Error);
            var assign = Assert.IsType<AssignStep>(result.Steps[0]);
            Assert.Equal(RecordKind.Primary, assign.Record.Kind);
            var owner = Assert.IsType<LiteralValue>(assign.Owner);
            Assert.Equal(LiteralType.EntityReference, owner.Type);
            Assert.Equal("systemuser", owner.Entity);
            Assert.Equal("dddddddd-1111-4222-8333-444444444444", owner.Text);
        }

        [Fact]
        public void Send_email_from_template_reads_the_template_and_the_recipient()
        {
            var email = Assert.IsType<SendEmailStep>(Corpus.ParseSynthetic("syn-07-assign-template.xaml").Steps[1]);

            Assert.True(email.UsesTemplate);
            Assert.Equal(Guid.Parse("eeeeeeee-5555-4666-8777-888888888888"), email.TemplateId);
            Assert.Equal("primarycontactid", Assert.IsType<FieldValue>(Assert.IsType<FirstNonNullValue>(email.Assignments.Single(a => a.Attribute == "to").Value).Candidates.Single()).Attribute);
        }

        [Fact]
        public void Step_variable_declared_and_never_written_is_an_empty_value()
        {
            const string xaml = "<Activity xmlns=\"http://schemas.microsoft.com/netfx/2009/xaml/activities\" xmlns:mxs=\"clr-namespace:Microsoft.Xrm.Sdk;assembly=Microsoft.Xrm.Sdk\""
                + " xmlns:mxswa=\"clr-namespace:Microsoft.Xrm.Sdk.Workflow.Activities;assembly=Microsoft.Xrm.Sdk.Workflow\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><mxswa:Workflow>"
                + "<Sequence DisplayName=\"UpdateStep1: Clear\"><Sequence.Variables><Variable x:TypeArguments=\"x:Object\" Name=\"UpdateStep1_1\" /><Variable x:TypeArguments=\"x:Object\" Name=\"UpdateStep1_2\" /></Sequence.Variables>"
                + "<mxswa:SetEntityProperty Attribute=\"description\" Entity=\"[CreatedEntities(&quot;primaryEntity#Temp&quot;)]\" EntityName=\"account\" Value=\"[UpdateStep1_1]\" />"
                + "<mxswa:FutureActivity><OutArgument x:TypeArguments=\"x:Object\">[UpdateStep1_2]</OutArgument></mxswa:FutureActivity>"
                + "<mxswa:SetEntityProperty Attribute=\"name\" Entity=\"[CreatedEntities(&quot;primaryEntity#Temp&quot;)]\" EntityName=\"account\" Value=\"[UpdateStep1_2]\" />"
                + "<mxswa:UpdateEntity DisplayName=\"UpdateStep1\" Entity=\"[CreatedEntities(&quot;primaryEntity#Temp&quot;)]\" EntityName=\"account\" /></Sequence></mxswa:Workflow></Activity>";

            var update = Assert.IsType<UpdateStep>(WorkflowXamlParser.Parse(xaml, "account").Steps.OfType<UpdateStep>().Single());

            Assert.Equal(LiteralType.Null, Assert.IsType<LiteralValue>(update.Assignments.Single(a => a.Attribute == "description").Value).Type);
            Assert.IsType<UnknownValue>(update.Assignments.Single(a => a.Attribute == "name").Value);
        }

        [Fact]
        public void Invalid_xml_returns_an_error_and_no_step()
        {
            var result = Corpus.ParseSynthetic("syn-04-invalid.xaml");

            Assert.NotNull(result.Error);
            Assert.Empty(result.Steps);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Missing_xaml_returns_an_error(string? xaml)
        {
            var result = WorkflowXamlParser.Parse(xaml, "account");

            Assert.NotNull(result.Error);
            Assert.Empty(result.Steps);
        }

        [Fact]
        public void Unknown_root_content_never_throws()
        {
            var result = WorkflowXamlParser.Parse("<Activity><Workflow><Whatever DisplayName=\"OddStep1: odd\" /></Workflow></Activity>", "account");

            Assert.Null(result.Error);
            var unknown = Assert.IsType<UnknownStep>(Assert.Single(result.Steps));
            Assert.Equal("Whatever", unknown.Activity);
        }
    }
}
