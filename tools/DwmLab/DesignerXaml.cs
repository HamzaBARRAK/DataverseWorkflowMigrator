using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using System.Text;

namespace DwmLab
{
    /// <summary>A value typed in the designer: literal, column of the primary record, or text made of several parts.</summary>
    internal abstract class V
    {
        public static V Text(string text) => new TextValue(text);
        public static V Option(int value) => new OptionValue(value);
        public static V Bool(bool value) => new BoolValue(value);
        public static V Column(string attribute) => new ColumnValue(attribute, "x:String");
        public static V Lookup(string attribute) => new ColumnValue(attribute, "mxs:EntityReference");
        public static V Join(params V[] parts) => new JoinValue(parts);
    }

    internal sealed class TextValue : V { public TextValue(string text) { Value = text; } public string Value { get; } }
    internal sealed class OptionValue : V { public OptionValue(int value) { Value = value; } public int Value { get; } }
    internal sealed class BoolValue : V { public BoolValue(bool value) { Value = value; } public bool Value { get; } }
    internal sealed class ColumnValue : V
    {
        public ColumnValue(string attribute, string type) { Attribute = attribute; Type = type; }
        public string Attribute { get; }
        public string Type { get; }
    }
    internal sealed class JoinValue : V { public JoinValue(V[] parts) { Parts = parts; } public V[] Parts { get; } }

    /// <summary>
    /// Writes workflow XAML in the shape produced by the classic designer, copied from Microsoft workflows read in a trial
    /// environment (corpus/.local/scan): step sequences, CreateCrmType literals, SelectFirstNonNull around dynamic values,
    /// Add for text with several parts, ConditionSequence / ConditionBranch, TerminateWorkflow.
    /// </summary>
    internal sealed class DesignerXaml
    {
        private const string Crm = "Microsoft.Crm.Workflow, Version=9.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35";
        private readonly string _entity;
        private int _step;

        public DesignerXaml(string primaryEntity)
        {
            _entity = primaryEntity;
        }

        public static string Workflow(Guid id, IEnumerable<string> steps)
        {
            var cls = "XrmWorkflow" + id.ToString("N");
            return "<Activity x:Class=\"" + cls + "\" xmlns=\"http://schemas.microsoft.com/netfx/2009/xaml/activities\""
                + " xmlns:mva=\"clr-namespace:Microsoft.VisualBasic.Activities;assembly=System.Activities, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35\""
                + " xmlns:mxs=\"clr-namespace:Microsoft.Xrm.Sdk;assembly=Microsoft.Xrm.Sdk, Version=9.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35\""
                + " xmlns:mxsq=\"clr-namespace:Microsoft.Xrm.Sdk.Query;assembly=Microsoft.Xrm.Sdk, Version=9.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35\""
                + " xmlns:mxsw=\"clr-namespace:Microsoft.Xrm.Sdk.Workflow;assembly=Microsoft.Xrm.Sdk.Workflow, Version=9.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35\""
                + " xmlns:mxswa=\"clr-namespace:Microsoft.Xrm.Sdk.Workflow.Activities;assembly=Microsoft.Xrm.Sdk.Workflow, Version=9.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35\""
                + " xmlns:s=\"clr-namespace:System;assembly=mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\""
                + " xmlns:scg=\"clr-namespace:System.Collections.Generic;assembly=mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\""
                + " xmlns:sco=\"clr-namespace:System.Collections.ObjectModel;assembly=mscorlib, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\""
                + " xmlns:srs=\"clr-namespace:System.Runtime.Serialization;assembly=System.Runtime.Serialization, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089\""
                + " xmlns:this=\"clr-namespace:\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">"
                + "<x:Members><x:Property Name=\"InputEntities\" Type=\"InArgument(scg:IDictionary(x:String, mxs:Entity))\" />"
                + "<x:Property Name=\"CreatedEntities\" Type=\"InArgument(scg:IDictionary(x:String, mxs:Entity))\" /></x:Members>"
                + "<this:" + cls + ".InputEntities><InArgument x:TypeArguments=\"scg:IDictionary(x:String, mxs:Entity)\" /></this:" + cls + ".InputEntities>"
                + "<this:" + cls + ".CreatedEntities><InArgument x:TypeArguments=\"scg:IDictionary(x:String, mxs:Entity)\" /></this:" + cls + ".CreatedEntities>"
                + "<mva:VisualBasic.Settings>Assembly references and imported namespaces for internal implementation</mva:VisualBasic.Settings>"
                + "<mxswa:Workflow>" + string.Concat(steps) + "</mxswa:Workflow></Activity>";
        }

        public string Create(string description, string entity, params (string Attribute, V Value)[] values)
        {
            var name = "CreateStep" + (++_step);
            var scope = new Scope(name);
            var key = name + "_localParameter";
            var body = new StringBuilder();
            body.Append("<Assign x:TypeArguments=\"mxs:Entity\" To=\"[CreatedEntities(&quot;" + key + "#Temp&quot;)]\" Value=\"[New Entity(&quot;" + entity + "&quot;)]\" />");
            foreach (var (attribute, value) in values) body.Append(Set(scope, key + "#Temp", entity, attribute, value));
            body.Append("<mxswa:CreateEntity EntityId=\"{x:Null}\" DisplayName=\"" + Escape(name + ": " + description) + "\" Entity=\"[CreatedEntities(&quot;" + key + "#Temp&quot;)]\" EntityName=\"" + entity + "\" />");
            body.Append("<Assign x:TypeArguments=\"mxs:Entity\" To=\"[CreatedEntities(&quot;" + key + "&quot;)]\" Value=\"[CreatedEntities(&quot;" + key + "#Temp&quot;)]\" />");
            body.Append("<Persist />");
            return Sequence(name + ": " + description, scope, body.ToString());
        }

        public string UpdatePrimary(string description, params (string Attribute, V Value)[] values)
        {
            var name = "UpdateStep" + (++_step);
            var scope = new Scope(name);
            var body = new StringBuilder();
            body.Append("<Assign x:TypeArguments=\"mxs:Entity\" To=\"[CreatedEntities(&quot;primaryEntity#Temp&quot;)]\" Value=\"[New Entity(&quot;" + _entity + "&quot;)]\" />");
            body.Append("<Assign x:TypeArguments=\"s:Guid\" To=\"[CreatedEntities(&quot;primaryEntity#Temp&quot;).Id]\" Value=\"[InputEntities(&quot;primaryEntity&quot;).Id]\" />");
            foreach (var (attribute, value) in values) body.Append(Set(scope, "primaryEntity#Temp", _entity, attribute, value));
            body.Append("<mxswa:UpdateEntity DisplayName=\"" + name + "\" Entity=\"[CreatedEntities(&quot;primaryEntity#Temp&quot;)]\" EntityName=\"" + _entity + "\" />");
            body.Append("<Assign x:TypeArguments=\"mxs:Entity\" To=\"[InputEntities(&quot;primaryEntity&quot;)]\" Value=\"[CreatedEntities(&quot;primaryEntity#Temp&quot;)]\" />");
            return Sequence(name + ": " + description, scope, body.ToString());
        }

        public string Stop(string description, bool canceled)
        {
            var name = "StopWorkflowStep" + (++_step);
            var scope = new Scope(name);
            var reason = Emit(scope, V.Text(string.Empty));
            var status = canceled ? "Canceled" : "Succeeded";
            var body = "<TerminateWorkflow DisplayName=\"" + Escape(name + ": " + description) + "\" Exception=\"[New Microsoft.Xrm.Sdk.InvalidPluginExecutionException(Microsoft.Xrm.Sdk.OperationStatus." + status + ")]\" Reason=\"[DirectCast(" + reason.Variable + ", System.String)]\" />";
            return Sequence(name + ": " + description, scope, reason.Xaml + body);
        }

        public string SetStatePrimary(string description, int state, int status)
        {
            var name = "SetStateStep" + (++_step);
            string Option(string property, int value) =>
                "<mxswa:SetState." + property + "><InArgument x:TypeArguments=\"mxs:OptionSetValue\"><mxswa:ReferenceLiteral x:TypeArguments=\"mxs:OptionSetValue\">"
                + "<mxs:OptionSetValue ExtensionData=\"{x:Null}\" Value=\"" + value + "\" /></mxswa:ReferenceLiteral></InArgument></mxswa:SetState." + property + ">";
            return "<mxswa:SetState DisplayName=\"" + Escape(name + ": " + description) + "\" Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\" EntityId=\"[InputEntities(&quot;primaryEntity&quot;).Id]\" EntityName=\"" + _entity + "\">"
                + Option("State", state) + Option("Status", status) + "</mxswa:SetState>";
        }

        /// <summary>Variants of the template e-mail step, and the wait condition, for the probe command.</summary>
        public static IEnumerable<(string, string)> TemplateProbes(Guid template, Guid user)
        {
            var full = new DesignerXaml("account").EmailFromTemplate("Probe", template, user, "primarycontactid");
            yield return ("template A full", full);
            yield return ("template B no regarding", full.Replace(" RegardingId=\"[InputEntities(&quot;primaryEntity&quot;).Id]\" RegardingType=\"[&quot;account&quot;]\"", string.Empty));
            yield return ("template C guid literal", full.Replace("TemplateId=\"[New System.Guid(&quot;" + template.ToString("D") + "&quot;)]\"", "TemplateId=\"" + template.ToString("D") + "\""));
            yield return ("template D send email", full.Replace("<mxswa:SendEmailFromTemplate", "<mxswa:SendEmail").Replace(" TemplateId=", " TemplateIdX=").Replace(" TemplateIdX=\"[New System.Guid(&quot;" + template.ToString("D") + "&quot;)]\"", string.Empty)
                .Replace(" RegardingId=\"[InputEntities(&quot;primaryEntity&quot;).Id]\" RegardingType=\"[&quot;account&quot;]\"", " EntityId=\"{x:Null}\""));
            yield return ("wait condition", new DesignerXaml("account").WaitUntilEquals("Probe", "creditonhold", V.Bool(true), () => new[] { new DesignerXaml("account").UpdatePrimary("x", ("description", V.Text("x"))) }));
        }

        /// <summary>Raw step wrapped like the designer does, for probing activity shapes: {OWNER} is an EntityReference variable.</summary>
        public static IEnumerable<(string, string)> AssignProbes(Guid user)
        {
            string With(string activity) =>
                "<Sequence DisplayName=\"AssignStep1: Probe\"><Sequence.Variables><Variable x:TypeArguments=\"x:Object\" Name=\"AssignStep1_1\" /><Variable x:TypeArguments=\"x:Object\" Name=\"AssignStep1_2\" /></Sequence.Variables>"
                + Expression("AssignStep1_2", "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.Guid, " + Vb(user.ToString("D")) + ", \"Key\"", "mxs:EntityReference")
                + Expression("AssignStep1_1", "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.EntityReference, \"systemuser\", \"Owner\", AssignStep1_2, \"Owner\"", "mxs:EntityReference")
                + activity + "</Sequence>";
            yield return ("control set state", new DesignerXaml("account").SetStatePrimary("Probe", 1, 2));
            yield return ("control update", new DesignerXaml("account").UpdatePrimary("Probe", ("description", V.Text("x"))));
            yield return ("assign H lookup type", With("<mxswa:AssignEntity DisplayName=\"AssignStep1: Probe\" Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\" EntityId=\"[InputEntities(&quot;primaryEntity&quot;).Id]\" EntityName=\"account\" Owner=\"[DirectCast(AssignStep1_1, Microsoft.Xrm.Sdk.EntityReference)]\" />")
                .Replace(", \"Owner\" }", ", \"Lookup\" }"));
            yield return ("assign I no wrapper", "<mxswa:AssignEntity DisplayName=\"AssignStep1: Probe\" Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\" EntityId=\"[InputEntities(&quot;primaryEntity&quot;).Id]\" EntityName=\"account\""
                + " Owner=\"[New Microsoft.Xrm.Sdk.EntityReference(&quot;systemuser&quot;, New System.Guid(&quot;" + user.ToString("D") + "&quot;))]\" />");
            const string id = "EntityId=\"[InputEntities(&quot;primaryEntity&quot;).Id]\"";
            const string entity = "Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\"";
            yield return ("assign A full", With("<mxswa:AssignEntity DisplayName=\"AssignStep1: Probe\" " + entity + " " + id + " EntityName=\"account\" Owner=\"[DirectCast(AssignStep1_1, Microsoft.Xrm.Sdk.EntityReference)]\" />"));
            yield return ("assign B no Entity", With("<mxswa:AssignEntity DisplayName=\"AssignStep1: Probe\" " + id + " EntityName=\"account\" Owner=\"[DirectCast(AssignStep1_1, Microsoft.Xrm.Sdk.EntityReference)]\" />"));
            yield return ("assign C short cast", With("<mxswa:AssignEntity DisplayName=\"AssignStep1: Probe\" " + entity + " " + id + " EntityName=\"account\" Owner=\"[DirectCast(AssignStep1_1, EntityReference)]\" />"));
            yield return ("assign D no cast", With("<mxswa:AssignEntity DisplayName=\"AssignStep1: Probe\" " + entity + " " + id + " EntityName=\"account\" Owner=\"[AssignStep1_1]\" />"));
            yield return ("assign E Entity only", With("<mxswa:AssignEntity DisplayName=\"AssignStep1: Probe\" " + entity + " Owner=\"[DirectCast(AssignStep1_1, Microsoft.Xrm.Sdk.EntityReference)]\" />"));
            yield return ("assign F element args", With("<mxswa:AssignEntity DisplayName=\"AssignStep1: Probe\" EntityName=\"account\"><mxswa:AssignEntity.EntityId><InArgument x:TypeArguments=\"s:Guid\">[InputEntities(\"primaryEntity\").Id]</InArgument></mxswa:AssignEntity.EntityId>"
                + "<mxswa:AssignEntity.Owner><InArgument x:TypeArguments=\"mxs:EntityReference\">[DirectCast(AssignStep1_1, Microsoft.Xrm.Sdk.EntityReference)]</InArgument></mxswa:AssignEntity.Owner></mxswa:AssignEntity>"));
            yield return ("assign G activity reference", With("<mxswa:ActivityReference AssemblyQualifiedName=\"Microsoft.Crm.Workflow.Activities.AssignEntity, " + Crm + "\" DisplayName=\"AssignStep1: Probe\"><mxswa:ActivityReference.Arguments>"
                + "<InArgument x:TypeArguments=\"mxs:EntityReference\" x:Key=\"Owner\">[DirectCast(AssignStep1_1, Microsoft.Xrm.Sdk.EntityReference)]</InArgument>"
                + "<InArgument x:TypeArguments=\"mxs:Entity\" x:Key=\"Entity\">[InputEntities(\"primaryEntity\")]</InArgument></mxswa:ActivityReference.Arguments></mxswa:ActivityReference>"));
        }

        /// <summary>Assign the primary record to a fixed user (AssignEntity: EntityId, EntityName, Owner, per the SDK reference).</summary>
        public string AssignPrimary(string description, Guid user)
        {
            var name = "AssignStep" + (++_step);
            var scope = new Scope(name);
            var owner = scope.Next();
            var id = scope.Next();
            var body = Expression(id, "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.Guid, " + Vb(user.ToString("D")) + ", \"Key\"", "mxs:EntityReference")
                + Expression(owner, "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.EntityReference, \"systemuser\", \"Owner\", " + id + ", \"Owner\"", "mxs:EntityReference")
                + "<mxswa:AssignEntity DisplayName=\"" + Escape(name + ": " + description) + "\" Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\" EntityId=\"[InputEntities(&quot;primaryEntity&quot;).Id]\""
                + " EntityName=\"" + _entity + "\" Owner=\"[DirectCast(" + owner + ", Microsoft.Xrm.Sdk.EntityReference)]\" />";
            return Sequence(name + ": " + description, scope, body);
        }

        /// <summary>
        /// E-mail from a template (SendEmailFromTemplate: Entity, TemplateId, RegardingId, RegardingType, per the SDK reference),
        /// from a fixed user to the row of a lookup column.
        /// </summary>
        public string EmailFromTemplate(string description, Guid template, Guid fromUser, string toLookup)
        {
            var name = "SendEmailStep" + (++_step);
            var scope = new Scope(name);
            var key = name + "_localParameter#Temp";
            var body = new StringBuilder();
            body.Append("<Assign x:TypeArguments=\"mxs:Entity\" To=\"[CreatedEntities(&quot;" + key + "&quot;)]\" Value=\"[New Entity(&quot;email&quot;)]\" />");
            var from = scope.Next();
            var reference = scope.Next();
            var id = scope.Next();
            body.Append(Expression(id, "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.Guid, " + Vb(fromUser.ToString("D")) + ", \"Key\"", "mxs:EntityReference"));
            body.Append(Expression(reference, "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.EntityReference, \"systemuser\", \"Sender\", " + id + ", \"Lookup\"", "mxs:EntityReference"));
            body.Append(Expression(from, "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.PartyList, " + reference, "mxs:EntityCollection"));
            body.Append(SetRaw(key, "email", "from", from, "mxs:EntityCollection"));
            var to = scope.Next();
            var read = scope.Next();
            body.Append("<mxswa:GetEntityProperty Attribute=\"" + toLookup + "\" Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\" EntityName=\"" + _entity + "\" Value=\"[" + read + "]\">"
                + "<mxswa:GetEntityProperty.TargetType><InArgument x:TypeArguments=\"s:Type\"><mxswa:ReferenceLiteral x:TypeArguments=\"s:Type\" Value=\"mxs:EntityCollection\" /></InArgument></mxswa:GetEntityProperty.TargetType></mxswa:GetEntityProperty>");
            body.Append(Expression(to, "SelectFirstNonNull", read, "mxs:EntityCollection"));
            body.Append(SetRaw(key, "email", "to", to, "mxs:EntityCollection"));
            body.Append("<mxswa:SendEmailFromTemplate DisplayName=\"" + Escape(name + ": " + description) + "\" Entity=\"[CreatedEntities(&quot;" + key + "&quot;)]\""
                + " RegardingId=\"[InputEntities(&quot;primaryEntity&quot;).Id]\" RegardingType=\"[&quot;" + _entity + "&quot;]\""
                + " TemplateId=\"[New System.Guid(&quot;" + template.ToString("D") + "&quot;)]\" />");
            body.Append("<Persist />");
            return Sequence(name + ": " + description, scope, body.ToString());
        }

        public string Child(string description, Guid workflowId)
        {
            var name = "ChildWorkflowStep" + (++_step);
            var parameters = name + "_1";
            return "<Sequence DisplayName=\"" + Escape(name + ": " + description) + "\"><Sequence.Variables>"
                + "<Variable x:TypeArguments=\"scg:Dictionary(x:String, x:Object)\" Default=\"[New Dictionary(Of System.String, System.Object)]\" Name=\"" + parameters + "\" />"
                + "</Sequence.Variables><mxswa:StartChildWorkflow DisplayName=\"" + Escape(name + ": " + description) + "\" EntityId=\"[InputEntities(&quot;primaryEntity&quot;).Id]\" EntityName=\"" + _entity
                + "\" InputParameters=\"[" + parameters + "]\" WorkflowId=\"" + workflowId.ToString("D") + "\" /></Sequence>";
        }

        /// <summary>E-mail from a fixed user to the row of a lookup column of the primary record, with a subject.</summary>
        public string Email(string description, Guid fromUser, string toLookup, V subject)
        {
            var name = "SendEmailStep" + (++_step);
            var scope = new Scope(name);
            var key = name + "_localParameter#Temp";
            var body = new StringBuilder();
            body.Append("<Assign x:TypeArguments=\"mxs:Entity\" To=\"[CreatedEntities(&quot;" + key + "&quot;)]\" Value=\"[New Entity(&quot;email&quot;)]\" />");

            var from = scope.Next();
            var reference = scope.Next();
            var id = scope.Next();
            body.Append(Expression(id, "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.Guid, " + Vb(fromUser.ToString("D")) + ", \"Key\"", "mxs:EntityReference"));
            body.Append(Expression(reference, "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.EntityReference, \"systemuser\", \"Sender\", " + id + ", \"Lookup\"", "mxs:EntityReference"));
            body.Append(Expression(from, "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.PartyList, " + reference, "mxs:EntityCollection"));
            body.Append(SetRaw(key, "email", "from", from, "mxs:EntityCollection"));

            var to = scope.Next();
            var read = scope.Next();
            body.Append("<mxswa:GetEntityProperty Attribute=\"" + toLookup + "\" Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\" EntityName=\"" + _entity + "\" Value=\"[" + read + "]\">"
                + "<mxswa:GetEntityProperty.TargetType><InArgument x:TypeArguments=\"s:Type\"><mxswa:ReferenceLiteral x:TypeArguments=\"s:Type\" Value=\"mxs:EntityCollection\" /></InArgument></mxswa:GetEntityProperty.TargetType></mxswa:GetEntityProperty>");
            body.Append(Expression(to, "SelectFirstNonNull", read, "mxs:EntityCollection"));
            body.Append(SetRaw(key, "email", "to", to, "mxs:EntityCollection"));
            body.Append(Set(scope, key, "email", "subject", subject));

            body.Append("<mxswa:SendEmail EntityId=\"{x:Null}\" DisplayName=\"" + Escape(name + ": " + description) + "\" Entity=\"[CreatedEntities(&quot;" + key + "&quot;)]\" />");
            body.Append("<Persist />");
            return Sequence(name + ": " + description, scope, body.ToString());
        }

        /// <summary>Wait for a duration, then the steps (the designer's timeout branch, shape read in Microsoft workflows).</summary>
        public string WaitFor(string description, int days, int hours, int minutes, Func<IEnumerable<string>> then) =>
            Wait(description, (scope, span) => (string.Empty, span + ".Add(DateTime.UtcNow)"), days, hours, minutes, then);

        /// <summary>Wait until a date column of the primary record plus an offset, then the steps.</summary>
        public string WaitUntil(string description, string column, int days, int hours, int minutes, Func<IEnumerable<string>> then) =>
            Wait(description, (scope, span) =>
            {
                var date = scope.Next();
                var first = scope.Next();
                var read = scope.Next();
                var xaml = "<mxswa:GetEntityProperty Attribute=\"" + column + "\" Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\" EntityName=\"" + _entity + "\" Value=\"[" + read + "]\">"
                    + "<mxswa:GetEntityProperty.TargetType><InArgument x:TypeArguments=\"s:Type\"><mxswa:ReferenceLiteral x:TypeArguments=\"s:Type\"><x:Null /></mxswa:ReferenceLiteral></InArgument></mxswa:GetEntityProperty.TargetType></mxswa:GetEntityProperty>"
                    + ActivityReference("EvaluateExpression",
                        "<InArgument x:TypeArguments=\"x:String\" x:Key=\"ExpressionOperator\">SelectFirstNonNull</InArgument>"
                        + "<InArgument x:TypeArguments=\"s:Object[]\" x:Key=\"Parameters\">[New Object() { " + read + " }]</InArgument>"
                        + "<InArgument x:TypeArguments=\"s:Type\" x:Key=\"TargetType\"><mxswa:ReferenceLiteral x:TypeArguments=\"s:Type\"><x:Null /></mxswa:ReferenceLiteral></InArgument>"
                        + "<OutArgument x:TypeArguments=\"x:Object\" x:Key=\"Result\">[" + first + "]</OutArgument>")
                    + Expression(date, "Add", first + ", " + span, "s:DateTime")
                    + "<Assign x:TypeArguments=\"x:Object\" To=\"[" + date + "]\" Value=\"[Microsoft.VisualBasic.IIf(Microsoft.VisualBasic.IsNothing(" + date + "), DateTime.MaxValue, " + date + ")]\" />";
                return (xaml, "DirectCast(" + date + ", System.DateTime)");
            }, days, hours, minutes, then);

        private string Wait(string description, Func<Scope, string, (string Xaml, string Until)> until, int days, int hours, int minutes, Func<IEnumerable<string>> then)
        {
            var name = "WaitStep" + (++_step);
            var branch = "WaitTimeoutStep" + (++_step);
            var scope = new Scope(branch);
            var start = scope.Next();
            var computed = until(scope, "SPAN");
            var span = scope.Next();
            var untilExpression = computed.Until.Replace("SPAN", span);
            var xaml = computed.Xaml.Replace("SPAN", span);
            var condition = branch + "_condition";

            var activities = ActivityReference("EvaluateExpression",
                    "<InArgument x:TypeArguments=\"x:String\" x:Key=\"ExpressionOperator\">RetrieveLastExecutionTime</InArgument>"
                    + "<InArgument x:TypeArguments=\"s:Object[]\" x:Key=\"Parameters\">[New Object() { " + start + " }]</InArgument>"
                    + "<x:Null x:Key=\"TargetType\" /><OutArgument x:TypeArguments=\"x:Object\" x:Key=\"Result\">[" + start + "]</OutArgument>")
                + xaml
                + "<Assign x:TypeArguments=\"x:Boolean\" To=\"[" + condition + "]\" Value=\"[DateTime.UtcNow &gt;= " + Escape(untilExpression) + "]\" />"
                + "<mxswa:ActivityReference AssemblyQualifiedName=\"" + Type("ConditionBranch") + "\" DisplayName=\"" + branch + "\">"
                + "<mxswa:ActivityReference.Arguments><InArgument x:TypeArguments=\"x:Boolean\" x:Key=\"Condition\">[" + condition + "]</InArgument></mxswa:ActivityReference.Arguments>"
                + "<mxswa:ActivityReference.Properties><mxswa:ActivityReference x:Key=\"Then\" AssemblyQualifiedName=\"" + Type("Composite") + "\" DisplayName=\"" + branch + "\">"
                + "<mxswa:ActivityReference.Properties><sco:Collection x:TypeArguments=\"Variable\" x:Key=\"Variables\" /><sco:Collection x:TypeArguments=\"Activity\" x:Key=\"Activities\">"
                + string.Concat(then()) + "<Persist /></sco:Collection></mxswa:ActivityReference.Properties></mxswa:ActivityReference>"
                + "<mxswa:Postpone x:Key=\"Else\" BlockExecution=\"False\" PostponeUntil=\"[" + Escape(untilExpression) + "]\" />"
                + "<x:Null x:Key=\"Description\" /></mxswa:ActivityReference.Properties></mxswa:ActivityReference>";

            var variables = "<Variable x:TypeArguments=\"x:Boolean\" Default=\"False\" Name=\"" + condition + "\" />"
                + scope.Declarations(start, "[System.DateTime.MinValue]", span)
                + "<Variable x:TypeArguments=\"mxsw:XrmTimeSpan\" Name=\"" + span + "\"><Variable.Default><Literal x:TypeArguments=\"mxsw:XrmTimeSpan\">"
                + "<mxsw:XrmTimeSpan Days=\"" + days + "\" Hours=\"" + hours + "\" Minutes=\"" + minutes + "\" Months=\"0\" Years=\"0\" /></Literal></Variable.Default></Variable>";
            return "<mxswa:ActivityReference AssemblyQualifiedName=\"" + Type("ConditionSequence") + "\" DisplayName=\"" + Escape(name + ": " + description) + "\">"
                + "<mxswa:ActivityReference.Arguments><InArgument x:TypeArguments=\"x:Boolean\" x:Key=\"Wait\">True</InArgument></mxswa:ActivityReference.Arguments>"
                + "<mxswa:ActivityReference.Properties><sco:Collection x:TypeArguments=\"Variable\" x:Key=\"Variables\">" + variables + "</sco:Collection>"
                + "<sco:Collection x:TypeArguments=\"Activity\" x:Key=\"Activities\">" + activities + "</sco:Collection>"
                + "<x:Null x:Key=\"ContainsElseBranch\" /></mxswa:ActivityReference.Properties></mxswa:ActivityReference>";
        }

        private static string SetRaw(string key, string entity, string attribute, string variable, string type) =>
            "<mxswa:SetEntityProperty Attribute=\"" + attribute + "\" Entity=\"[CreatedEntities(&quot;" + key + "&quot;)]\" EntityName=\"" + entity + "\" Value=\"[" + variable + "]\">"
            + "<mxswa:SetEntityProperty.TargetType><InArgument x:TypeArguments=\"s:Type\"><mxswa:ReferenceLiteral x:TypeArguments=\"s:Type\" Value=\"" + type + "\" /></InArgument></mxswa:SetEntityProperty.TargetType></mxswa:SetEntityProperty>";

        /// <summary>Check condition "column equals value", then steps, and an optional Default action (a branch whose condition is True).</summary>
        public string IfEquals(string description, string attribute, V value, Func<IEnumerable<string>> then, Func<IEnumerable<string>>? otherwise = null) =>
            Conditional(false, description, attribute, value, then, otherwise);

        /// <summary>Wait until "column equals value", then the steps (same shape as a check condition, with Wait = True).</summary>
        public string WaitUntilEquals(string description, string attribute, V value, Func<IEnumerable<string>> then) =>
            Conditional(true, description, attribute, value, then, null);

        private string Conditional(bool wait, string description, string attribute, V value, Func<IEnumerable<string>> then, Func<IEnumerable<string>>? otherwise)
        {
            var name = (wait ? "WaitStep" : "ConditionStep") + (++_step);
            var branch = (wait ? "WaitBranchStep" : "ConditionBranchStep") + (++_step);
            var scope = new Scope(branch);
            var condition = branch + "_condition";
            var operand = scope.Next();
            var activities = new StringBuilder();
            activities.Append("<mxswa:GetEntityProperty Attribute=\"" + attribute + "\" Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\" EntityName=\"" + _entity + "\" Value=\"[" + operand + "]\">"
                + "<mxswa:GetEntityProperty.TargetType><InArgument x:TypeArguments=\"s:Type\"><mxswa:ReferenceLiteral x:TypeArguments=\"s:Type\"><x:Null /></mxswa:ReferenceLiteral></InArgument></mxswa:GetEntityProperty.TargetType></mxswa:GetEntityProperty>");
            var literal = Emit(scope, value);
            activities.Append(literal.Xaml);
            activities.Append(ActivityReference("EvaluateCondition",
                "<InArgument x:TypeArguments=\"mxsq:ConditionOperator\" x:Key=\"ConditionOperator\">Equal</InArgument>"
                + "<InArgument x:TypeArguments=\"s:Object[]\" x:Key=\"Parameters\">[New Object() { " + literal.Variable + " }]</InArgument>"
                + "<InArgument x:TypeArguments=\"x:Object\" x:Key=\"Operand\">[" + operand + "]</InArgument>"
                + "<OutArgument x:TypeArguments=\"x:Boolean\" x:Key=\"Result\">[" + condition + "]</OutArgument>"));
            activities.Append(Branch(branch, "[" + condition + "]", then()));
            if (otherwise != null)
            {
                var defaultBranch = "ConditionBranchStep" + (++_step);
                activities.Append(Branch(defaultBranch, "True", otherwise()));
            }

            var variables = "<Variable x:TypeArguments=\"x:Boolean\" Default=\"False\" Name=\"" + condition + "\" />" + scope.Declarations();
            return "<mxswa:ActivityReference AssemblyQualifiedName=\"" + Type("ConditionSequence") + "\" DisplayName=\"" + Escape(name + ": " + description) + "\">"
                + "<mxswa:ActivityReference.Arguments><InArgument x:TypeArguments=\"x:Boolean\" x:Key=\"Wait\">" + (wait ? "True" : "False") + "</InArgument></mxswa:ActivityReference.Arguments>"
                + "<mxswa:ActivityReference.Properties><sco:Collection x:TypeArguments=\"Variable\" x:Key=\"Variables\">" + variables + "</sco:Collection>"
                + "<sco:Collection x:TypeArguments=\"Activity\" x:Key=\"Activities\">" + activities + "</sco:Collection>"
                + (wait ? "<x:Null x:Key=\"ContainsElseBranch\" />" : "<x:Boolean x:Key=\"ContainsElseBranch\">" + (otherwise != null ? "True" : "False") + "</x:Boolean>")
                + "</mxswa:ActivityReference.Properties></mxswa:ActivityReference>";
        }

        private static string Branch(string name, string condition, IEnumerable<string> steps) =>
            "<mxswa:ActivityReference AssemblyQualifiedName=\"" + Type("ConditionBranch") + "\" DisplayName=\"" + name + "\">"
            + "<mxswa:ActivityReference.Arguments><InArgument x:TypeArguments=\"x:Boolean\" x:Key=\"Condition\">" + condition + "</InArgument></mxswa:ActivityReference.Arguments>"
            + "<mxswa:ActivityReference.Properties><mxswa:ActivityReference x:Key=\"Then\" AssemblyQualifiedName=\"" + Type("Composite") + "\" DisplayName=\"" + name + "\">"
            + "<mxswa:ActivityReference.Properties><sco:Collection x:TypeArguments=\"Variable\" x:Key=\"Variables\" /><sco:Collection x:TypeArguments=\"Activity\" x:Key=\"Activities\">"
            + string.Concat(steps)
            + "</sco:Collection></mxswa:ActivityReference.Properties></mxswa:ActivityReference>"
            + "<x:Null x:Key=\"Else\" /><x:Null x:Key=\"Description\" /></mxswa:ActivityReference.Properties></mxswa:ActivityReference>";

        private string Set(Scope scope, string key, string entity, string attribute, V value)
        {
            var emitted = Emit(scope, value);
            return emitted.Xaml
                + "<mxswa:SetEntityProperty Attribute=\"" + attribute + "\" Entity=\"[CreatedEntities(&quot;" + key + "&quot;)]\" EntityName=\"" + entity + "\" Value=\"[" + emitted.Variable + "]\">"
                + "<mxswa:SetEntityProperty.TargetType><InArgument x:TypeArguments=\"s:Type\"><mxswa:ReferenceLiteral x:TypeArguments=\"s:Type\" Value=\"" + TargetType(value) + "\" /></InArgument></mxswa:SetEntityProperty.TargetType></mxswa:SetEntityProperty>";
        }

        private (string Xaml, string Variable) Emit(Scope scope, V value)
        {
            // The designer numbers the result variable before the variables it is computed from.
            var result = scope.Next();
            switch (value)
            {
                case TextValue text:
                    return (CreateCrmType(result, "String", Vb(text.Value) + ", \"String\"", "x:String"), result);
                case OptionValue option:
                    return (CreateCrmType(result, "OptionSetValue", Vb(option.Value.ToString()) + ", \"Picklist\"", "mxs:OptionSetValue"), result);
                case BoolValue boolean:
                    return (CreateCrmType(result, "Boolean", boolean.Value ? "\"1\"" : "\"0\"", "x:Boolean"), result);
                case ColumnValue column:
                {
                    var read = scope.Next();
                    var xaml = "<mxswa:GetEntityProperty Attribute=\"" + column.Attribute + "\" Entity=\"[InputEntities(&quot;primaryEntity&quot;)]\" EntityName=\"" + _entity + "\" Value=\"[" + read + "]\">"
                        + "<mxswa:GetEntityProperty.TargetType><InArgument x:TypeArguments=\"s:Type\"><mxswa:ReferenceLiteral x:TypeArguments=\"s:Type\" Value=\"" + column.Type + "\" /></InArgument></mxswa:GetEntityProperty.TargetType></mxswa:GetEntityProperty>"
                        + Expression(result, "SelectFirstNonNull", read, column.Type);
                    return (xaml, result);
                }
                case JoinValue join:
                {
                    var parts = join.Parts.Select(p => Emit(scope, p)).ToList();
                    return (string.Concat(parts.Select(p => p.Xaml)) + Expression(result, "Add", string.Join(", ", parts.Select(p => p.Variable)), "x:String"), result);
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(value));
            }
        }

        private static string TargetType(V value) => value switch
        {
            OptionValue _ => "mxs:OptionSetValue",
            BoolValue _ => "x:Boolean",
            ColumnValue column => column.Type,
            _ => "x:String",
        };

        private static string CreateCrmType(string result, string propertyType, string values, string targetType) =>
            Expression(result, "CreateCrmType", "Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType." + propertyType + ", " + values, targetType);

        private static string Expression(string result, string @operator, string parameters, string targetType) =>
            ActivityReference("EvaluateExpression",
                "<InArgument x:TypeArguments=\"x:String\" x:Key=\"ExpressionOperator\">" + @operator + "</InArgument>"
                + "<InArgument x:TypeArguments=\"s:Object[]\" x:Key=\"Parameters\">[New Object() { " + Escape(parameters) + " }]</InArgument>"
                + "<InArgument x:TypeArguments=\"s:Type\" x:Key=\"TargetType\"><mxswa:ReferenceLiteral x:TypeArguments=\"s:Type\" Value=\"" + targetType + "\" /></InArgument>"
                + "<OutArgument x:TypeArguments=\"x:Object\" x:Key=\"Result\">[" + result + "]</OutArgument>");

        private static string ActivityReference(string type, string arguments) =>
            "<mxswa:ActivityReference AssemblyQualifiedName=\"" + Type(type) + "\" DisplayName=\"" + type + "\"><mxswa:ActivityReference.Arguments>" + arguments + "</mxswa:ActivityReference.Arguments></mxswa:ActivityReference>";

        private static string Sequence(string displayName, Scope scope, string body) =>
            "<Sequence DisplayName=\"" + Escape(displayName) + "\"><Sequence.Variables>" + scope.Declarations() + "</Sequence.Variables>" + body + "</Sequence>";

        private static string Type(string name) => "Microsoft.Crm.Workflow.Activities." + name + ", " + Crm;

        private static string Vb(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";

        private static string Escape(string text) => SecurityElement.Escape(text)!;

        /// <summary>Variables of one step: Step_1, Step_2… in the order the designer numbers them.</summary>
        private sealed class Scope
        {
            private readonly string _prefix;
            private readonly List<string> _names = new List<string>();

            public Scope(string prefix)
            {
                _prefix = prefix;
            }

            public string Next()
            {
                var name = _prefix + "_" + (_names.Count + 1);
                _names.Add(name);
                return name;
            }

            public string Declarations() => string.Concat(_names.Select(n => "<Variable x:TypeArguments=\"x:Object\" Name=\"" + n + "\" />"));

            /// <summary>Declarations with a default value for one variable and without another one (declared apart with its own type).</summary>
            public string Declarations(string withDefault, string defaultValue, string skipped) => string.Concat(_names.Where(n => n != skipped).Select(n =>
                "<Variable x:TypeArguments=\"x:Object\"" + (n == withDefault ? " Default=\"" + defaultValue + "\"" : string.Empty) + " Name=\"" + n + "\" />"));
        }
    }
}
