using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DataverseWorkflowMigrator.Core.Abstractions;
using DataverseWorkflowMigrator.Core.Gaps;
using Newtonsoft.Json.Linq;
using Xrm.Workflow.Core.Model;

namespace DataverseWorkflowMigrator.Core.Flow
{
    /// <summary>
    /// Builds the definition of an automated cloud flow (Dataverse trigger) from a background workflow, with its gap report.
    /// Steps that cannot be converted become a "Manual step" Compose action at their exact place, so the flow stays valid and
    /// the gap is visible in the designer.
    /// </summary>
    /// <remarks>
    /// The JSON follows flows created in the designer and exported in a solution. Operation ids and parameter names are to be
    /// confirmed by golden files exported from the reference environment and by a real import test.
    /// </remarks>
    public sealed class FlowGenerator
    {
        public const string ConnectorName = "shared_commondataserviceforapps";
        public const string ConnectorApiId = "/providers/Microsoft.PowerApps/apis/shared_commondataserviceforapps";
        public const string TriggerName = "When_a_row_is_added,_modified_or_deleted";

        /// <summary>Trigger of flows converted from on-demand and child workflows: run manually or by "Run a Child Flow".</summary>
        public const string ManualTriggerName = "manual";

        /// <summary>Tables whose entity set name is the logical name followed by "s", for recipients that may be one of several tables.</summary>
        private static readonly HashSet<string> PartyTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "account", "contact", "systemuser", "team", "lead", "queue" };

        private readonly IMetadataSource _metadata;
        private readonly FlowGenerationSettings _settings;

        public FlowGenerator(IMetadataSource metadata, FlowGenerationSettings settings)
        {
            _metadata = metadata;
            _settings = settings;
        }

        public GeneratedFlow Generate(WorkflowModel model) => new Build(this, model, new FlowBuildOptions()).Run();

        /// <summary>Generates one flow of a conversion: the flow of the workflow, or the child flow called by a parent (see <see cref="FlowBundle"/>).</summary>
        public GeneratedFlow Generate(WorkflowModel model, FlowBuildOptions options) => new Build(this, model, options).Run();

        private sealed class Scope
        {
            public JObject Actions { get; } = new JObject();
            public string? Last { get; set; }
        }

        private sealed class Build
        {
            private static readonly Regex NameCleaner = new Regex(@"[^A-Za-z0-9_]+", RegexOptions.CultureInvariant);

            private readonly FlowGenerator _owner;
            private readonly WorkflowModel _model;
            private readonly GapReport _gaps;
            private readonly string _flowName;
            private readonly HashSet<string> _names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { TriggerName, ManualTriggerName };
            private readonly Dictionary<string, string> _actionOutputs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            /// <summary>On-demand or child workflow: manual trigger, and the primary row read by a first "Get a row by ID".</summary>
            private readonly bool _manual;
            private readonly bool _childCopy;
            private readonly FlowBuildOptions _options;
            private string? _primaryGet;

            /// <summary>Inside a wait-condition loop: the primary row is the one read again by the loop.</summary>
            private string? _primaryRefresh;
            private readonly Dictionary<string, string> _relatedGets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, (string Action, string Entity)> _created = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, TableInfo?> _tables = new Dictionary<string, TableInfo?>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _guessedSets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public Build(FlowGenerator owner, WorkflowModel model, FlowBuildOptions options)
            {
                _owner = owner;
                _model = model;
                _options = options;
                // An automatic workflow also used as a child gets a second flow, with a manual trigger and its own id.
                _childCopy = options.AsChildFlow && model.Trigger.IsAutomatic;
                _manual = options.AsChildFlow || !model.Trigger.IsAutomatic;
                _flowName = owner._settings.NamePrefix + model.Name + (_childCopy ? " (child flow)" : string.Empty);
                _gaps = new GapReport(model.Name, _flowName) { Language = owner._settings.Language };
            }

            public GeneratedFlow Run()
            {
                var root = new Scope();
                if (_manual) AddPrimaryRead(root);
                AddRelatedReads(root);
                foreach (var step in _model.Steps) Translate(step, root);
                if (_model.ParseError != null)
                    Manual(root, "Workflow", "The workflow XAML could not be read: " + _model.ParseError, null, null);
                if (_manual)
                {
                    var response = new JObject
                    {
                        ["type"] = "Response",
                        ["kind"] = "PowerApp",
                        ["inputs"] = new JObject { ["statusCode"] = 200, ["body"] = new JObject(), ["schema"] = new JObject { ["type"] = "object", ["properties"] = new JObject() } },
                    };
                    Add(root, "Respond_to_the_calling_flow", response, null, "Ends the run for a parent flow that called this one with \"Run a Child Flow\".");
                }

                // The trace goes in the metadata of the trigger: the designer drops the metadata of the definition when it saves.
                var trace = new ConversionTrace(_model.Id, _childCopy ? ConversionTrace.ChildFlowRole : ConversionTrace.FlowRole,
                    ConversionTrace.CurrentVersion, _owner._settings.ConvertedOn ?? DateTime.UtcNow);
                var trigger = _manual ? ManualTrigger() : Trigger();
                trigger["metadata"] = new JObject { [ConversionTrace.MetadataKey] = trace.ToJson() };

                var definition = new JObject
                {
                    ["$schema"] = "https://schema.management.azure.com/providers/Microsoft.Logic/schemas/2016-06-01/workflowdefinition.json#",
                    ["contentVersion"] = "1.0.0.0",
                    ["parameters"] = new JObject
                    {
                        ["$connections"] = new JObject { ["defaultValue"] = new JObject(), ["type"] = "Object" },
                        ["$authentication"] = new JObject { ["defaultValue"] = new JObject(), ["type"] = "SecureObject" },
                    },
                    ["triggers"] = new JObject { [_manual ? ManualTriggerName : TriggerName] = trigger },
                    ["actions"] = root.Actions,
                    ["outputs"] = new JObject(),
                };
                var clientData = new JObject
                {
                    ["properties"] = new JObject
                    {
                        ["connectionReferences"] = new JObject
                        {
                            [ConnectorName] = new JObject
                            {
                                ["runtimeSource"] = "embedded",
                                ["connection"] = new JObject { ["connectionReferenceLogicalName"] = _owner._settings.ConnectionReferenceLogicalName },
                                ["api"] = new JObject { ["name"] = ConnectorName },
                            },
                        },
                        ["definition"] = definition,
                        ["templateName"] = null,
                    },
                    ["schemaVersion"] = "1.0.0.0",
                };

                AddReportSections();
                var description = "Converted from the classic workflow \"" + _model.Name + "\" (" + _model.Id.ToString("D")
                    + ") by Dataverse Workflow Migrator. Review the gap report before turning it on.\n" + trace.DescriptionLine;
                return new GeneratedFlow(FlowBundle.FlowId(_model.Id, _childCopy), _flowName, description, clientData, _gaps, _model);
            }

            // ----- Trigger -----

            private JObject Trigger()
            {
                var trigger = _model.Trigger;
                var message = (trigger.OnCreate ? 1 : 0) | (trigger.OnUpdate ? 2 : 0) | (trigger.OnDelete ? 4 : 0);
                // Added 1, Deleted 2, Modified 3, Added or Modified 4, Added or Deleted 5, Modified or Deleted 6, all 7.
                var code = message switch
                {
                    1 => 1,
                    4 => 2,
                    2 => 3,
                    3 => 4,
                    5 => 5,
                    6 => 6,
                    7 => 7,
                    _ => 0,
                };
                var parameters = new JObject
                {
                    ["subscriptionRequest/message"] = code,
                    ["subscriptionRequest/entityname"] = _model.PrimaryEntity,
                    ["subscriptionRequest/scope"] = (int)_model.Scope,
                };
                if (trigger.OnUpdate && trigger.UpdateAttributes.Count > 0)
                    parameters["subscriptionRequest/filteringattributes"] = string.Join(",", trigger.UpdateAttributes);
                parameters["subscriptionRequest/runas"] = (int)_owner._settings.EffectiveRunAs(_model.RunAs);

                return new JObject
                {
                    ["type"] = "OpenApiConnectionWebhook",
                    ["inputs"] = new JObject
                    {
                        ["host"] = Host("SubscribeWebhookTrigger"),
                        ["parameters"] = parameters,
                        ["authentication"] = "@parameters('$authentication')",
                    },
                };
            }

            /// <summary>Manual trigger with the id of the row: started by hand, or by a parent flow with "Run a Child Flow".</summary>
            private JObject ManualTrigger() => new JObject
            {
                ["type"] = "Request",
                ["kind"] = "Button",
                ["inputs"] = new JObject
                {
                    ["schema"] = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["text"] = new JObject
                            {
                                ["title"] = "Row ID",
                                ["type"] = "string",
                                ["x-ms-dynamically-added"] = true,
                                ["description"] = "Id of the " + _model.PrimaryEntity + " row to run the flow on",
                                ["x-ms-content-hint"] = "TEXT",
                            },
                        },
                        ["required"] = new JArray("text"),
                    },
                },
            };

            /// <summary>Manual trigger: the row is read once, and its columns are used like the trigger outputs of an automated flow.</summary>
            private void AddPrimaryRead(Scope root)
            {
                var parameters = new JObject { ["entityName"] = EntitySet(_model.PrimaryEntity), ["recordId"] = "@triggerBody()?['text']" };
                _primaryGet = Add(root, "Get_" + _model.PrimaryEntity + "_row", Connector("GetItem", parameters), null,
                    "Reads the " + _model.PrimaryEntity + " row the flow runs on (Row ID of the trigger).");
            }

            /// <summary>A column of the primary row: trigger outputs, or the first "Get a row by ID" of a manual flow.</summary>
            private string PrimaryColumn(string column) =>
                (_primaryRefresh != null ? "outputs('" + _primaryRefresh + "')" : _primaryGet == null ? "triggerOutputs()" : "outputs('" + _primaryGet + "')") + "?['body/" + column + "']";

            // ----- Steps -----

            private void Translate(Step step, Scope scope)
            {
                var baseline = StepSupportClassifier.Classify(step, out var reason);
                var issues = new List<string>();
                if (reason != null && baseline != StepSupport.Automatic) issues.Add(reason);
                string? action = null;
                var support = baseline;

                switch (step)
                {
                    case CreateStep create:
                    {
                        var parameters = new JObject { ["entityName"] = EntitySet(create.Entity) };
                        Items(parameters, create.Entity, create.Assignments, issues);
                        action = Add(scope, "Create_" + create.Entity, Connector("CreateRecord", parameters), step);
                        _created[create.Id] = (action, create.Entity);
                        break;
                    }
                    case UpdateStep update:
                    {
                        var entity = update.Record.Entity ?? _model.PrimaryEntity;
                        var parameters = new JObject { ["entityName"] = EntitySet(entity), ["recordId"] = RecordId(update.Record, issues) };
                        Items(parameters, entity, update.Assignments, issues);
                        action = Add(scope, "Update_" + entity, Connector("UpdateRecord", parameters), step);
                        break;
                    }
                    case AssignStep assign:
                    {
                        var entity = assign.Record.Entity ?? _model.PrimaryEntity;
                        var parameters = new JObject { ["entityName"] = EntitySet(entity), ["recordId"] = RecordId(assign.Record, issues) };
                        Items(parameters, entity, new[] { new FieldAssignment("ownerid", assign.Owner) }, issues);
                        action = Add(scope, "Assign_" + entity, Connector("UpdateRecord", parameters), step);
                        break;
                    }
                    case SetStateStep state:
                    {
                        var entity = state.Record.Entity ?? _model.PrimaryEntity;
                        var parameters = new JObject { ["entityName"] = EntitySet(entity), ["recordId"] = RecordId(state.Record, issues) };
                        if (state.State != null) parameters["item/statecode"] = state.State.Value;
                        if (state.Status != null) parameters["item/statuscode"] = state.Status.Value;
                        if (state.State == null) issues.Add("The status value could not be read.");
                        action = Add(scope, "Change_status_" + entity, Connector("UpdateRecord", parameters), step);
                        break;
                    }
                    case StopStep stop:
                    {
                        var terminate = new JObject
                        {
                            ["type"] = "Terminate",
                            ["inputs"] = new JObject { ["runStatus"] = stop.Canceled ? "Cancelled" : "Succeeded" },
                        };
                        if (stop.Canceled && stop.Message != null && !(stop.Message is LiteralValue empty && string.IsNullOrEmpty(empty.Text)))
                            issues.Add("The cancel message (" + stop.Message + ") is not shown by a flow; it only appears in the run history as Cancelled.");
                        action = Add(scope, stop.Canceled ? "Stop_cancelled" : "Stop_succeeded", terminate, step);
                        break;
                    }
                    case ConditionStep condition:
                        action = Condition(condition, 0, scope, step, issues);
                        break;
                    case SendEmailStep email:
                        action = Email(email, scope, issues);
                        break;
                    case WaitStep wait when wait.IsTimeout && wait.Until != null:
                    {
                        var until = Expression(wait.Until, issues);
                        if (until == null) support = StepSupport.Partial;
                        var delay = new JObject
                        {
                            ["type"] = "Wait",
                            ["inputs"] = new JObject { ["until"] = new JObject { ["timestamp"] = until == null ? "DWM: set the date" : "@{" + until + "}" } },
                        };
                        action = Add(scope, "Delay_until", delay, step);
                        if (wait.OtherBranches.Count > 0) issues.Add(ParallelBranchesNote(wait));
                        if (issues.Count > 0 && support == StepSupport.Automatic) support = StepSupport.Partial;
                        Record(step, support, issues, action);
                        foreach (var child in wait.Steps) Translate(child, scope);
                        OtherWaitBranches(wait, scope);
                        return;
                    }
                    case WaitStep wait when !wait.IsTimeout && wait.Condition != null:
                    {
                        action = WaitCondition(wait, scope, issues);
                        if (wait.OtherBranches.Count > 0) issues.Add(ParallelBranchesNote(wait));
                        if (issues.Count > 0 && support == StepSupport.Automatic) support = StepSupport.Partial;
                        Record(step, support, issues, action);
                        foreach (var child in wait.Steps) Translate(child, scope);
                        OtherWaitBranches(wait, scope);
                        return;
                    }
                    case CustomActivityStep custom:
                        action = CustomApi(custom, scope, issues);
                        break;
                    case ChildWorkflowStep child when child.WorkflowId != null:
                    {
                        // The child flow is either generated in the same solution (FlowBundle), or expected from the conversion of the child workflow.
                        var included = _options.ChildFlowIds != null && _options.ChildFlowIds.ContainsKey(child.WorkflowId.Value);
                        var childFlowId = included ? _options.ChildFlowIds![child.WorkflowId.Value] : FlowBundle.FlowId(child.WorkflowId.Value, false);
                        var run = new JObject
                        {
                            ["type"] = "Workflow",
                            ["inputs"] = new JObject
                            {
                                ["host"] = new JObject { ["workflowReferenceName"] = childFlowId.ToString("D") },
                                ["body"] = new JObject { ["text"] = RecordId(child.Record, issues) },
                            },
                        };
                        action = Add(scope, "Run_child_flow", run, step);
                        if (!included)
                        {
                            issues.Add("The child workflow " + child.WorkflowId.Value.ToString("D") + " is not in this solution: convert it and import it first.");
                            _gaps.ActionsToDo.Add("Convert the child workflow " + child.WorkflowId.Value.ToString("D") + " and import it before this flow: "
                                + action + " calls its flow " + childFlowId.ToString("D") + ".");
                        }
                        break;
                    }
                    case ActionStep perform:
                        action = PerformAction(perform, scope, issues);
                        break;
                    default:
                        action = Manual(scope, step.Id, step.Summary, step, issues.FirstOrDefault());
                        support = StepSupport.NotConverted;
                        Record(step, support, issues, action);
                        foreach (var child in step.Children) RecordSkipped(child, "Inside a step that is not converted (" + step.Id + ").");
                        return;
                }

                if (issues.Count > 0 && support == StepSupport.Automatic) support = StepSupport.Partial;
                Record(step, support, issues, action);
            }

            /// <summary>If / Otherwise if / Otherwise: nested If actions, the next branch in the Else of the previous one.</summary>
            private string Condition(ConditionStep condition, int branchIndex, Scope scope, Step step, List<string> issues)
            {
                var branch = condition.Branches[branchIndex];
                var then = new Scope();
                foreach (var child in branch.Steps) Translate(child, then);
                var @else = new Scope();
                if (branchIndex + 1 < condition.Branches.Count)
                {
                    var next = condition.Branches[branchIndex + 1];
                    if (next.Condition == null)
                        foreach (var child in next.Steps) Translate(child, @else);
                    else
                        Condition(condition, branchIndex + 1, @else, step, issues);
                }

                var ifAction = new JObject
                {
                    ["type"] = "If",
                    ["expression"] = Wrap(ConditionExpression(branch.Condition!, issues)),
                    ["actions"] = then.Actions,
                    ["else"] = new JObject { ["actions"] = @else.Actions },
                };
                var label = branchIndex == 0 ? "Condition" : "Else_if_" + condition.Id + "_" + branchIndex;
                return Add(scope, label, ifAction, branchIndex == 0 ? step : null);
            }

            /// <summary>
            /// Create the e-mail row with its activity parties, then send it (bound action SendEmail). From a template: the subject and
            /// body are rendered first by the InstantiateTemplate action.
            /// </summary>
            private string Email(SendEmailStep email, Scope scope, List<string> issues)
            {
                var parameters = new JObject { ["entityName"] = EntitySet("email") };
                var partyMasks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["from"] = 1, ["to"] = 2, ["cc"] = 3, ["bcc"] = 4 };
                string? first = null;
                if (email.UsesTemplate)
                {
                    if (email.TemplateId == null) issues.Add("The e-mail template id could not be read: set it in the InstantiateTemplate action.");
                    var instantiate = new JObject
                    {
                        ["actionName"] = "InstantiateTemplate",
                        ["item/TemplateId"] = email.TemplateId?.ToString("D") ?? "DWM: set the template id",
                        ["item/ObjectType"] = _model.PrimaryEntity,
                        ["item/ObjectId"] = "@" + PrimaryIdExpression(),
                    };
                    first = Add(scope, "Render_template", Connector("PerformUnboundAction", instantiate), email);
                    var rendered = "first(outputs('" + first + "')?['body/value'])";
                    parameters["item/subject"] = "@" + rendered + "?['subject']";
                    parameters["item/description"] = "@" + rendered + "?['description']";
                }

                var columns = email.Assignments.Where(a => !partyMasks.ContainsKey(a.Attribute)
                    && !(email.UsesTemplate && (a.Attribute == "subject" || a.Attribute == "description"))).ToList();
                // SendEmailFromTemplate makes the e-mail regard the row of the workflow (RegardingId, RegardingType).
                if (email.UsesTemplate && !columns.Any(a => a.Attribute == "regardingobjectid"))
                    columns.Add(new FieldAssignment("regardingobjectid", new FieldValue(RecordReference.Primary(_model.PrimaryEntity), Table(_model.PrimaryEntity)?.PrimaryIdAttribute ?? _model.PrimaryEntity + "id")));
                Items(parameters, "email", columns, issues);

                var parties = new JArray();
                foreach (var assignment in email.Assignments.Where(a => partyMasks.ContainsKey(a.Attribute)))
                {
                    var values = assignment.Value is PartyListValue list ? list.Parties : new[] { assignment.Value };
                    foreach (var value in values)
                    {
                        var party = Party(partyMasks[assignment.Attribute], value, issues);
                        if (party != null) parties.Add(party);
                    }
                }
                if (parties.Count > 0) parameters["item/email_activity_parties"] = parties;
                if (!email.Assignments.Any(a => a.Attribute == "to"))
                    issues.Add("The e-mail has no To recipient: add one in the Create e-mail action.");

                var create = Add(scope, "Create_email", Connector("CreateRecord", parameters), first == null ? email : null);
                var send = new JObject
                {
                    ["entityName"] = EntitySet("email"),
                    ["actionName"] = "Microsoft.Dynamics.CRM.SendEmail",
                    ["recordId"] = "@outputs('" + create + "')?['body/activityid']",
                    ["item/IssueSend"] = true,
                };
                Add(scope, "Send_email", Connector("PerformBoundAction", send), null);
                return first ?? create;
            }

            /// <summary>One activity party: <c>{ participationtypemask, partyid_table@odata.bind }</c>.</summary>
            private JToken? Party(int mask, ValueExpression value, List<string> issues)
            {
                if (value is FirstNonNullValue single && single.Candidates.Count == 1) value = single.Candidates[0];
                switch (value)
                {
                    case LiteralValue literal when literal.Type == LiteralType.EntityReference && literal.Entity != null:
                        return new JObject { ["participationtypemask"] = mask, ["partyid_" + literal.Entity + "@odata.bind"] = "/" + EntitySet(literal.Entity) + "(" + literal.Text + ")" };
                    case FieldValue field:
                    {
                        var id = FieldExpression(field, issues);
                        if (id == null) return null;
                        var target = FieldTarget(field);
                        if (target != null)
                            return new JObject { ["participationtypemask"] = mask, ["partyid_" + target + "@odata.bind"] = "/" + EntitySet(target) + "(@{" + id + "})" };

                        // A customer or owner column: the table of the row is read from the lookuplogicalname annotation.
                        var entity = field.Record.Entity ?? (field.Record.Kind == RecordKind.Primary ? _model.PrimaryEntity : null);
                        var targets = entity == null ? null : Table(entity)?.Column(field.Attribute)?.Targets;
                        if (targets != null && targets.Count > 0 && targets.All(t => PartyTables.Contains(t) && EntitySet(t) == t + "s") && id.EndsWith("']", StringComparison.Ordinal))
                        {
                            var table = id.Substring(0, id.Length - 2) + "@Microsoft.Dynamics.CRM.lookuplogicalname']";
                            return "@json(concat('{\"participationtypemask\":" + mask + ",\"partyid_', " + table + ", '@odata.bind\":\"/', " + table + ", 's(', " + id + ", ')\"}'))";
                        }
                        issues.Add("Recipient " + field + ": its table is unknown; add it in the activity parties.");
                        return null;
                    }
                    default:
                        issues.Add("Recipient " + value + " is not converted: add it in the activity parties.");
                        return null;
                }
            }

            /// <summary>"Perform action": bound action on a row (Target input) or unbound action, with its outputs reusable later.</summary>
            private string PerformAction(ActionStep perform, Scope scope, List<string> issues)
            {
                var parameters = new JObject();
                string operation;
                if (perform.Entity != null)
                {
                    operation = "PerformBoundAction";
                    parameters["entityName"] = EntitySet(perform.Entity);
                    parameters["actionName"] = "Microsoft.Dynamics.CRM." + perform.MessageName;
                    var target = perform.Inputs.FirstOrDefault(i => i.Key == "Target").Value;
                    string? id = null;
                    if (target != null)
                    {
                        var candidate = target is FirstNonNullValue single && single.Candidates.Count == 1 ? single.Candidates[0] : target;
                        id = candidate is FieldValue field ? FieldExpression(field, issues) : null;
                    }
                    parameters["recordId"] = id == null ? "@" + PrimaryIdExpression() : "@" + id;
                    if (target == null) issues.Add("The Target row of the action is assumed to be the " + _model.PrimaryEntity + " row of the flow.");
                }
                else
                {
                    operation = "PerformUnboundAction";
                    parameters["actionName"] = perform.MessageName;
                }

                foreach (var input in perform.Inputs.Where(i => i.Key != "Target"))
                {
                    var value = input.Value is FirstNonNullValue single && single.Candidates.Count == 1 ? single.Candidates[0] : input.Value;
                    if (value is LiteralValue { Type: LiteralType.Null }) continue;
                    if (value is LiteralValue { Type: LiteralType.EntityReference } || value is FieldValue f && FieldTarget(f) != null && !IsPrimaryKey(f))
                    {
                        issues.Add("Input " + input.Key + " is a row reference: set it in the action (table and id).");
                        continue;
                    }
                    var token = Token(value, issues);
                    if (token != null) parameters["item/" + input.Key] = token;
                }

                var name = Add(scope, "Perform_" + perform.MessageName, Connector(operation, parameters), perform);
                _actionOutputs[perform.Id] = name;
                return name;
            }

            /// <summary>
            /// "Wait until a column changes": a Do until loop that reads the row again, and pauses while the condition is false.
            /// The steps after the wait follow the loop.
            /// </summary>
            private string WaitCondition(WaitStep wait, Scope scope, List<string> issues)
            {
                var minutes = Math.Max(1, _owner._settings.WaitPollingMinutes);
                var loop = new Scope();
                var refresh = Add(loop, "Read_" + _model.PrimaryEntity + "_again",
                    Connector("GetItem", new JObject { ["entityName"] = EntitySet(_model.PrimaryEntity), ["recordId"] = "@" + PrimaryIdExpression() }), null,
                    "Reads the row again to test the wait condition.");

                _primaryRefresh = refresh;
                JObject condition;
                try
                {
                    condition = Wrap(ConditionExpression(wait.Condition!, issues));
                }
                finally
                {
                    _primaryRefresh = null;
                }

                var pause = new Scope { Last = null };
                Add(pause, "Pause", new JObject { ["type"] = "Wait", ["inputs"] = new JObject { ["interval"] = new JObject { ["count"] = minutes, ["unit"] = "Minute" } } }, null);
                Add(loop, "Pause_if_not_met", new JObject
                {
                    ["type"] = "If",
                    ["expression"] = condition.DeepClone(),
                    ["actions"] = new JObject(),
                    ["else"] = new JObject { ["actions"] = pause.Actions },
                }, null);

                if (wait.Condition!.Fields.Any(f => f.Record.Kind == RecordKind.Related))
                    issues.Add("The wait condition reads a related row: only the row of the flow is read again by the loop; add a Get a row action in the loop for the related row.");
                if (wait.Until != null)
                    issues.Add("The timeout branch of the wait is not converted: the loop ends after 30 days at most.");
                issues.Add("The row is read every " + minutes + " minutes, for 30 days at most.");

                var until = new JObject
                {
                    ["type"] = "Until",
                    ["expression"] = condition,
                    ["limit"] = new JObject { ["count"] = 5000, ["timeout"] = "P30D" },
                    ["actions"] = loop.Actions,
                };
                return Add(scope, "Wait_until", until, wait);
            }

            /// <summary>Custom workflow activity: an unbound action that calls the Custom API to create with the code of the activity.</summary>
            private string CustomApi(CustomActivityStep custom, Scope scope, List<string> issues)
            {
                var className = custom.TypeName.Split('.').Last();
                var apiName = (_owner._settings.CustomApiPrefix ?? "dwm").Trim().TrimEnd('_') + "_" + NameCleaner.Replace(className, string.Empty);
                var parameters = new JObject { ["actionName"] = apiName };
                foreach (var input in custom.Inputs)
                {
                    var value = input.Value is FirstNonNullValue single && single.Candidates.Count == 1 ? single.Candidates[0] : input.Value;
                    if (value is LiteralValue { Type: LiteralType.Null }) continue;
                    if (value is LiteralValue { Type: LiteralType.EntityReference } || value is FieldValue f && FieldTarget(f) != null && !IsPrimaryKey(f))
                    {
                        issues.Add("Input " + input.Key + " is a row reference: set it in the action (table and id).");
                        continue;
                    }
                    var token = Token(value, issues);
                    if (token != null) parameters["item/" + input.Key] = token;
                }

                var name = Add(scope, "Call_" + apiName, Connector("PerformUnboundAction", parameters), custom);
                _actionOutputs[custom.Id] = name;
                _gaps.ActionsToDo.Add("Create the unbound Custom API " + apiName + " that runs the code of " + custom.TypeName
                    + " (inputs: " + (custom.Inputs.Count == 0 ? "none" : string.Join(", ", custom.Inputs.Select(i => i.Key)))
                    + "; outputs: " + (custom.Outputs.Count == 0 ? "none" : string.Join(", ", custom.Outputs)) + "), then check the parameters of " + name + ".");
                return name;
            }

            private bool IsPrimaryKey(FieldValue field)
            {
                var entity = field.Record.Entity ?? (field.Record.Kind == RecordKind.Primary ? _model.PrimaryEntity : null);
                var table = entity == null ? null : Table(entity);
                return table != null && string.Equals(table.PrimaryIdAttribute, field.Attribute, StringComparison.OrdinalIgnoreCase);
            }

            /// <summary>
            /// A flow started by the update of a row that updates this row too. It starts itself again only when it writes a column
            /// its trigger watches (or the trigger watches every column): the workflow engine stopped such loops, a flow does not.
            /// Otherwise the designer warns all the same ("may result in an infinite trigger loop"), which the report explains.
            /// </summary>
            private void AddSelfUpdateNote()
            {
                if (_manual || !_model.Trigger.OnUpdate) return;
                var written = new List<string>();
                foreach (var step in _model.AllSteps)
                {
                    switch (step)
                    {
                        case UpdateStep update when update.Record.Kind == RecordKind.Primary:
                            written.AddRange(update.Assignments.Select(a => a.Attribute));
                            break;
                        case AssignStep assign when assign.Record.Kind == RecordKind.Primary:
                            written.Add("ownerid");
                            break;
                        case SetStateStep state when state.Record.Kind == RecordKind.Primary:
                            written.Add("statecode");
                            written.Add("statuscode");
                            break;
                    }
                }
                written = written.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (written.Count == 0) return;

                var watched = _model.Trigger.UpdateAttributes;
                var looping = watched.Count == 0 ? written : written.Where(c => watched.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
                if (looping.Count > 0)
                    _gaps.ActionsToDo.Add("Infinite loop: the flow updates the row that starts it, on "
                        + (watched.Count == 0 ? "a trigger that watches every column" : "a column its trigger watches") + " (" + string.Join(", ", looping)
                        + "), so each run starts it again; the workflow engine stopped such loops, a flow does not. Before turning it on, add a trigger condition or leave these columns out of the update.");
                else
                    _gaps.Assumptions.Add("The flow updates the row that starts it (" + string.Join(", ", written) + "), but no column its trigger watches ("
                        + string.Join(", ", watched) + "): it does not start itself again. The designer still warns that it \"may result in an infinite trigger loop\"; this warning can be ignored.");
            }

            private static string ParallelBranchesNote(WaitStep wait) =>
                "The parallel branches of the wait are not converted (" + wait.OtherBranches.Count + "): the flow only waits for the first branch.";

            /// <summary>
            /// Parallel branches of a wait, after the first: the flow only waits for the first branch, so each other branch is a
            /// Manual step and each of its steps is reported as not converted.
            /// </summary>
            private void OtherWaitBranches(WaitStep wait, Scope scope)
            {
                for (var i = 0; i < wait.OtherBranches.Count; i++)
                {
                    var branch = wait.OtherBranches[i];
                    var number = (i + 2).ToString(CultureInfo.InvariantCulture);
                    // A timeout branch tests a variable of the designer ("WaitTimeoutStep7_condition"), not a column.
                    var until = branch.Condition is UnknownCondition timeout && timeout.ToString().IndexOf("WaitTimeoutStep", StringComparison.Ordinal) >= 0 ? " (timeout)"
                        : branch.Condition == null ? string.Empty : " (until " + branch.Condition + ")";
                    var summary = "Parallel wait branch " + number + " of " + wait.Id + until
                        + ": " + (branch.Steps.Count == 0 ? "no step" : string.Join("; ", branch.Steps.Select(s => s.Summary)));
                    Manual(scope, wait.Id + "_branch_" + number, summary, null, null);
                    foreach (var child in branch.Steps) RecordSkipped(child, "In a parallel wait branch of " + wait.Id + ": not converted.");
                }
            }

            private string Manual(Scope scope, string id, string summary, Step? step, string? reason)
            {
                var language = _owner._settings.Language;
                var text = GapText.Translate(language, "MANUAL STEP " + id) + (step?.Description == null ? string.Empty : " (" + step.Description + ")") + ": " + summary
                    + (reason == null ? string.Empty : ". " + GapText.Translate(language, reason));
                var compose = new JObject { ["type"] = "Compose", ["inputs"] = text };
                return Add(scope, step == null ? "Manual_step_" + id : "Manual_step", compose, step);
            }

            private void Record(Step step, StepSupport support, List<string> issues, string? action) =>
                _gaps.Steps.Add(new StepOutcome(step.Id, step.Description, step.Kind, support, issues, action));

            private void RecordSkipped(Step step, string reason)
            {
                _gaps.Steps.Add(new StepOutcome(step.Id, step.Description, step.Kind, StepSupport.NotConverted, reason, null));
                foreach (var child in step.Children) RecordSkipped(child, reason);
            }

            // ----- Related records -----

            /// <summary>One "Get a row by ID" per distinct lookup read, right after the trigger (specification, step 3).</summary>
            private void AddRelatedReads(Scope root)
            {
                var lookups = _model.AllSteps
                    .SelectMany(s => s.Fields)
                    .Concat(_model.AllSteps.OfType<ConditionStep>().SelectMany(c => c.Branches).Where(b => b.Condition != null).SelectMany(b => b.Condition!.Fields))
                    .Where(f => f.Record.Kind == RecordKind.Related && f.Record.LookupAttribute != null)
                    .Select(f => f.Record)
                    .GroupBy(r => r.LookupAttribute!, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First());
                foreach (var record in lookups)
                {
                    var entity = record.Entity ?? LookupTarget(_model.PrimaryEntity, record.LookupAttribute!) ?? record.LookupAttribute!;
                    var parameters = new JObject
                    {
                        ["entityName"] = EntitySet(entity),
                        ["recordId"] = "@" + PrimaryColumn("_" + record.LookupAttribute + "_value"),
                    };
                    var name = Add(root, "Get_" + record.LookupAttribute, Connector("GetItem", parameters), null,
                        "Reads " + record.LookupAttribute + " (" + entity + "), used by the steps below.");
                    _relatedGets[record.LookupAttribute!] = name;
                    _gaps.Assumptions.Add("\"" + name + "\" fails when " + record.LookupAttribute + " is empty, where the workflow read an empty value: add a condition if the lookup is optional.");
                }
            }

            // ----- Values -----

            private void Items(JObject parameters, string entity, IEnumerable<FieldAssignment> assignments, List<string> issues)
            {
                var table = Table(entity);
                foreach (var assignment in assignments)
                {
                    var column = table?.Column(assignment.Attribute);
                    var value = assignment.Value;
                    if (column != null && column.IsLookup || value is LiteralValue { Type: LiteralType.EntityReference })
                    {
                        Lookup(parameters, entity, assignment.Attribute, column, value, issues);
                        continue;
                    }
                    var token = Token(value, issues);
                    if (token != null) parameters["item/" + assignment.Attribute] = token;
                }
            }

            /// <summary>Lookups are written <c>item/navigation@odata.bind = /entityset(id)</c>.</summary>
            private void Lookup(JObject parameters, string entity, string attribute, ColumnInfo? column, ValueExpression value, List<string> issues)
            {
                string? target;
                string? id;
                switch (value)
                {
                    case LiteralValue literal when literal.Type == LiteralType.EntityReference:
                        target = literal.Entity ?? SingleTarget(column);
                        id = literal.Text;
                        break;
                    case LiteralValue literal when literal.Type == LiteralType.Null:
                        issues.Add("Clearing the lookup " + attribute + " is not generated: set it to null in the flow.");
                        return;
                    case FieldValue field:
                        target = FieldTarget(field);
                        var expression = Expression(field, issues);
                        id = expression == null ? null : "@{" + expression + "}";
                        break;
                    // The designer wraps every dynamic lookup value in SelectFirstNonNull, with one candidate or several.
                    case FirstNonNullValue first when first.Candidates.Count > 0 && first.Candidates.All(c => c is FieldValue):
                    {
                        var targets = first.Candidates.Cast<FieldValue>().Select(FieldTarget).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        target = targets.Count == 1 ? targets[0] : null;
                        var candidates = Expression(first, issues);
                        id = candidates == null ? null : "@{" + candidates + "}";
                        break;
                    }
                    default:
                        issues.Add("The value of the lookup " + attribute + " (" + value + ") is not converted.");
                        return;
                }

                if (target == null || id == null)
                {
                    issues.Add("The target table of the lookup " + attribute + " is unknown.");
                    return;
                }
                string navigation;
                if (column?.Kind == ColumnKind.Owner || string.Equals(attribute, "ownerid", StringComparison.OrdinalIgnoreCase))
                    navigation = "ownerid";
                else if (column != null && column.NavigationProperties.TryGetValue(target, out var known))
                    navigation = known;
                else
                {
                    navigation = attribute;
                    issues.Add("The navigation property of " + entity + "." + attribute + " to " + target + " is assumed to be \"" + attribute + "\".");
                }
                parameters["item/" + navigation + "@odata.bind"] = "/" + EntitySet(target) + "(" + id + ")";
            }

            /// <summary>A value as JSON: native for literals, <c>@expression</c> or an interpolated string otherwise.</summary>
            private JToken? Token(ValueExpression value, List<string> issues)
            {
                switch (value)
                {
                    case LiteralValue literal:
                        return LiteralToken(literal);
                    case TextTemplate text:
                    {
                        var builder = new StringBuilder();
                        foreach (var part in text.Parts)
                        {
                            if (part is LiteralValue l) builder.Append((l.Text ?? string.Empty).Replace("@{", "@@{"));
                            else
                            {
                                var expression = Expression(part, issues);
                                if (expression == null) return null;
                                builder.Append("@{").Append(expression).Append('}');
                            }
                        }
                        return builder.ToString();
                    }
                    default:
                    {
                        var expression = Expression(value, issues);
                        return expression == null ? null : "@" + expression;
                    }
                }
            }

            private static JToken LiteralToken(LiteralValue literal)
            {
                switch (literal.Type)
                {
                    case LiteralType.Null:
                        return JValue.CreateNull();
                    case LiteralType.Boolean:
                        return string.Equals(literal.Text, "true", StringComparison.OrdinalIgnoreCase);
                    case LiteralType.Integer:
                    case LiteralType.OptionSet:
                        return long.TryParse(literal.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole) ? whole : (JToken)(literal.Text ?? string.Empty);
                    case LiteralType.Decimal:
                    case LiteralType.Money:
                    case LiteralType.Double:
                        return decimal.TryParse(literal.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : (JToken)(literal.Text ?? string.Empty);
                    default:
                        var text = literal.Text ?? string.Empty;
                        return text.StartsWith("@", StringComparison.Ordinal) ? "@" + text : text;
                }
            }

            /// <summary>A workflow expression as a flow expression (without the leading @), or null when it cannot be written.</summary>
            private string? Expression(ValueExpression value, List<string> issues)
            {
                switch (value)
                {
                    case LiteralValue literal:
                        return LiteralExpression(literal);
                    case FieldValue field:
                        return FieldExpression(field, issues);
                    case CurrentTimeValue _:
                        return "utcNow()";
                    case FirstNonNullValue first:
                    {
                        var parts = first.Candidates.Select(c => Expression(c, issues)).ToList();
                        if (parts.Any(p => p == null)) return null;
                        // The designer wraps every single dynamic value in SelectFirstNonNull: only several candidates need coalesce.
                        return parts.Count == 1 ? parts[0] : "coalesce(" + string.Join(", ", parts) + ")";
                    }
                    case TextTemplate text:
                    {
                        var parts = text.Parts.Select(p => p is LiteralValue l ? LiteralExpression(l) : "string(" + Expression(p, issues) + ")").ToList();
                        return parts.Any(p => p == null || p == "string()") ? null : "concat(" + string.Join(", ", parts) + ")";
                    }
                    case OperationValue operation:
                        return Operation(operation, issues);
                    case StepOutputValue output when _actionOutputs.TryGetValue(output.StepId, out var performed):
                        return "outputs('" + performed + "')?['body/" + output.Output + "']";
                    case StepOutputValue output:
                        issues.Add("Output " + output.Output + " of " + output.StepId + " is not available at this place of the flow.");
                        return null;
                    case DurationValue duration:
                        issues.Add("Duration " + duration + " used outside a date calculation is not converted.");
                        return null;
                    default:
                        issues.Add("Value not converted: " + value + ".");
                        return null;
                }
            }

            private static string LiteralExpression(LiteralValue literal)
            {
                switch (literal.Type)
                {
                    case LiteralType.Null: return "null";
                    case LiteralType.Boolean: return string.Equals(literal.Text, "true", StringComparison.OrdinalIgnoreCase) ? "true" : "false";
                    case LiteralType.Integer:
                    case LiteralType.OptionSet:
                    case LiteralType.Decimal:
                    case LiteralType.Money:
                    case LiteralType.Double:
                        return decimal.TryParse(literal.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? literal.Text! : Quote(literal.Text);
                    default:
                        return Quote(literal.Text);
                }
            }

            private static string Quote(string? text) => "'" + (text ?? string.Empty).Replace("'", "''") + "'";

            private string? Operation(OperationValue operation, List<string> issues)
            {
                // Date plus or minus a duration typed in the designer ("7 days after", "1 hour before"): exact with addToTime.
                var span = operation.Operands.OfType<DurationValue>().FirstOrDefault();
                if (span != null && operation.Operands.Count == 2 && (operation.Operator == "Add" || operation.Operator == "Subtract"))
                {
                    var date = Expression(operation.Operands.First(o => !ReferenceEquals(o, span)), issues);
                    if (date == null) return null;
                    var sign = operation.Operator == "Subtract" ? -1 : 1;
                    return span.Parts.Aggregate(date, (current, part) =>
                        "addToTime(" + current + ", " + (sign * part.Value).ToString(CultureInfo.InvariantCulture) + ", '" + part.Key + "')");
                }

                var operands = operation.Operands.Select(o => Expression(o, issues)).ToList();
                if (operands.Any(o => o == null)) return null;
                string? Unit(string unit, bool subtract) =>
                    operands.Count == 2 ? "addToTime(" + operands[0] + ", " + (subtract ? "mul(-1, " + operands[1] + ")" : operands[1]) + ", '" + unit + "')" : null;
                string? Binary(string function) => operands.Count == 2 ? function + "(" + operands[0] + ", " + operands[1] + ")" : null;

                string? result;
                switch (operation.Operator)
                {
                    case "AddMinutes": result = Unit("Minute", false); break;
                    case "AddHours": result = Unit("Hour", false); break;
                    case "AddDays": result = Unit("Day", false); break;
                    case "AddWeeks": result = Unit("Week", false); break;
                    case "AddMonths": result = Unit("Month", false); break;
                    case "AddYears": result = Unit("Year", false); break;
                    case "SubtractMinutes": result = Unit("Minute", true); break;
                    case "SubtractHours": result = Unit("Hour", true); break;
                    case "SubtractDays": result = Unit("Day", true); break;
                    case "SubtractWeeks": result = Unit("Week", true); break;
                    case "SubtractMonths": result = Unit("Month", true); break;
                    case "SubtractYears": result = Unit("Year", true); break;
                    case "Add": result = Binary("add"); break;
                    case "Subtract": result = Binary("sub"); break;
                    case "Multiply": result = Binary("mul"); break;
                    case "Divide": result = Binary("div"); break;
                    default: result = null; break;
                }
                if (result == null) issues.Add("Operation " + operation.Operator + " is not converted.");
                else issues.Add("Operation " + operation.Operator + " converted to a flow expression: check time zones and rounding.");
                return result;
            }

            private string? FieldExpression(FieldValue field, List<string> issues)
            {
                if (field.Attribute.StartsWith("!", StringComparison.Ordinal))
                {
                    // Designer-only values such as "!process_custom_attribute_posturl_" (the URL of the row).
                    issues.Add("Dynamic value " + field + " (process value such as the record URL) has no direct equivalent: build it in the flow.");
                    return null;
                }
                var entity = field.Record.Entity ?? (field.Record.Kind == RecordKind.Primary ? _model.PrimaryEntity : null);
                var column = ColumnName(entity, field.Attribute);
                switch (field.Record.Kind)
                {
                    case RecordKind.Primary:
                        return PrimaryColumn(column);
                    case RecordKind.Related when field.Record.LookupAttribute != null && _relatedGets.TryGetValue(field.Record.LookupAttribute, out var get):
                        return "outputs('" + get + "')?['body/" + column + "']";
                    case RecordKind.CreatedByStep when field.Record.StepId != null && _created.TryGetValue(field.Record.StepId, out var created):
                        return "outputs('" + created.Action + "')?['body/" + ColumnName(created.Entity, field.Attribute) + "']";
                    default:
                        issues.Add("The record of " + field + " is not available in the flow.");
                        return null;
                }
            }

            /// <summary>Lookups are read as <c>_column_value</c> in Web API payloads.</summary>
            private string ColumnName(string? entity, string attribute)
            {
                var column = entity == null ? null : Table(entity)?.Column(attribute);
                return column != null && column.IsLookup ? "_" + attribute + "_value" : attribute;
            }

            private string? FieldTarget(FieldValue field)
            {
                var entity = field.Record.Entity ?? (field.Record.Kind == RecordKind.Primary ? _model.PrimaryEntity : null);
                if (entity == null) return null;
                var table = Table(entity);
                if (table != null && string.Equals(table.PrimaryIdAttribute, field.Attribute, StringComparison.OrdinalIgnoreCase)) return entity;
                var column = table?.Column(field.Attribute);
                if (column?.Kind == ColumnKind.PrimaryKey) return entity;
                return SingleTarget(column);
            }

            private static string? SingleTarget(ColumnInfo? column) => column != null && column.Targets.Count == 1 ? column.Targets[0] : null;

            private string? LookupTarget(string entity, string attribute) => SingleTarget(Table(entity)?.Column(attribute));

            // ----- Conditions -----

            private JObject ConditionExpression(ConditionExpression condition, List<string> issues)
            {
                switch (condition)
                {
                    case LogicalCondition logical:
                        return new JObject { [logical.IsOr ? "or" : "and"] = new JArray(ConditionExpression(logical.Left, issues), ConditionExpression(logical.Right, issues)) };
                    case ComparisonCondition comparison:
                    {
                        var left = Expression(comparison.Operand, issues);
                        var values = comparison.Values.Select(v => v is LiteralValue l ? LiteralToken(l) : Operand(Expression(v, issues))).ToList();
                        if (left == null || values.Any(v => v == null)) return Placeholder(issues, comparison);
                        var operand = (JToken)("@" + left);
                        JObject Compare(string function, JToken value) => new JObject { [function] = new JArray(operand.DeepClone(), value) };
                        JObject Not(JObject inner) => new JObject { ["not"] = inner };
                        var first = values.FirstOrDefault();
                        switch (comparison.Operator)
                        {
                            case "Equal" when first != null: return Compare("equals", first);
                            case "NotEqual" when first != null: return Not(Compare("equals", first));
                            case "GreaterThan" when first != null: return Compare("greater", first);
                            case "GreaterEqual" when first != null:
                            case "GreaterThanOrEqual" when first != null: return Compare("greaterOrEquals", first);
                            case "LessThan" when first != null: return Compare("less", first);
                            case "LessEqual" when first != null:
                            case "LessThanOrEqual" when first != null: return Compare("lessOrEquals", first);
                            case "Null": return Compare("equals", JValue.CreateNull());
                            case "NotNull": return Not(Compare("equals", JValue.CreateNull()));
                            case "Contains" when first != null: return Compare("contains", first);
                            case "DoesNotContain" when first != null: return Not(Compare("contains", first));
                            case "BeginsWith" when first != null: return Compare("startsWith", first);
                            case "DoesNotBeginWith" when first != null: return Not(Compare("startsWith", first));
                            case "EndsWith" when first != null: return Compare("endsWith", first);
                            case "DoesNotEndWith" when first != null: return Not(Compare("endsWith", first));
                            case "In" when values.Count > 0: return new JObject { ["or"] = new JArray(values.Select(v => Compare("equals", v!))) };
                            case "NotIn" when values.Count > 0: return new JObject { ["and"] = new JArray(values.Select(v => Not(Compare("equals", v!)))) };
                            default: return Placeholder(issues, comparison);
                        }
                    }
                    default:
                        return Placeholder(issues, condition);
                }
            }

            private static JToken? Operand(string? expression) => expression == null ? null : (JToken)("@" + expression);

            /// <summary>A condition that cannot be written: always false, so nothing runs until it is rewritten.</summary>
            private static JObject Placeholder(List<string> issues, ConditionExpression condition)
            {
                issues.Add("Condition \"" + condition + "\" is not converted: it is replaced by an always-false test to rewrite.");
                return new JObject { ["equals"] = new JArray("DWM: rewrite this condition", "") };
            }

            private static JObject Wrap(JObject expression) =>
                expression.ContainsKey("and") || expression.ContainsKey("or") ? expression : new JObject { ["and"] = new JArray(expression) };

            // ----- Records and tables -----

            private string RecordId(RecordReference record, List<string> issues)
            {
                switch (record.Kind)
                {
                    case RecordKind.Primary:
                        return "@" + PrimaryIdExpression();
                    case RecordKind.Related when record.LookupAttribute != null:
                        return "@" + PrimaryColumn("_" + record.LookupAttribute + "_value");
                    case RecordKind.CreatedByStep when record.StepId != null && _created.TryGetValue(record.StepId, out var created):
                        return "@outputs('" + created.Action + "')?['body/" + (Table(created.Entity)?.PrimaryIdAttribute ?? created.Entity + "id") + "']";
                    default:
                        issues.Add("The record to update (" + record + ") is not available in the flow.");
                        return "DWM: set the record id";
                }
            }

            private string PrimaryIdExpression() =>
                PrimaryColumn(Table(_model.PrimaryEntity)?.PrimaryIdAttribute ?? _model.PrimaryEntity + "id");

            private TableInfo? Table(string entity)
            {
                if (!_tables.TryGetValue(entity, out var table))
                    _tables[entity] = table = _owner._metadata.GetTable(entity);
                return table;
            }

            private string EntitySet(string entity)
            {
                var table = Table(entity);
                if (table != null) return table.EntitySetName;
                if (_guessedSets.Add(entity))
                    _gaps.Assumptions.Add("Metadata of " + entity + " not found: entity set name guessed as \"" + entity + "s\".");
                return entity + "s";
            }

            // ----- Actions -----

            private static JObject Host(string operationId) => new JObject
            {
                ["connectionName"] = ConnectorName,
                ["operationId"] = operationId,
                ["apiId"] = ConnectorApiId,
            };

            private static JObject Connector(string operationId, JObject parameters) => new JObject
            {
                ["type"] = "OpenApiConnection",
                ["inputs"] = new JObject
                {
                    ["host"] = Host(operationId),
                    ["parameters"] = parameters,
                    ["authentication"] = "@parameters('$authentication')",
                },
            };

            /// <summary>Adds an action after the last one of the scope, with a readable unique name and a note naming the original step.</summary>
            private string Add(Scope scope, string label, JObject action, Step? step, string? note = null)
            {
                var name = UniqueName(label + (step == null ? string.Empty : "_" + step.Id));
                action["runAfter"] = scope.Last == null ? new JObject() : new JObject { [scope.Last] = new JArray("Succeeded") };
                var description = note ?? (step == null ? null : "Workflow step " + step);
                if (description != null) action["description"] = description;
                scope.Actions[name] = action;
                scope.Last = name;
                return name;
            }

            private string UniqueName(string label)
            {
                var clean = NameCleaner.Replace(label, "_").Trim('_');
                if (clean.Length == 0) clean = "Action";
                if (clean.Length > 70) clean = clean.Substring(0, 70);
                var name = clean;
                for (var i = 2; !_names.Add(name); i++) name = clean + "_" + i;
                return name;
            }

            // ----- Report -----

            private void AddReportSections()
            {
                var runAs = _owner._settings.EffectiveRunAs(_model.RunAs);
                if (_model.Mode == WorkflowMode.RealTime)
                {
                    _gaps.BehaviourDifferences.Add("The workflow was real-time (synchronous, in the save transaction); the flow is asynchronous: it runs after the save, "
                        + "cannot block it nor roll it back, and users do not see its changes immediately on the form.");
                    if (_model.Trigger.OnCreate && _model.Trigger.CreateStage == WorkflowStage.PreOperation
                        || _model.Trigger.OnUpdate && _model.Trigger.UpdateStage == WorkflowStage.PreOperation
                        || _model.Trigger.OnDelete && _model.Trigger.DeleteStage == WorkflowStage.PreOperation)
                        _gaps.BehaviourDifferences.Add("The workflow ran before the operation (pre-operation): its updates of the row were part of the same save; the flow updates the row again afterwards.");
                    _gaps.ActionsToDo.Add("Check that the process does not need to be synchronous; otherwise a C# plug-in is the right target.");
                }
                else if (_manual)
                    _gaps.BehaviourDifferences.Add("The workflow was started " + (_model.Trigger.OnDemand ? "on demand" : string.Empty)
                        + (_model.Trigger.OnDemand && _model.Trigger.AsChildWorkflow ? " or " : string.Empty) + (_model.Trigger.AsChildWorkflow ? "as a child workflow" : string.Empty)
                        + "; the flow has a manual trigger with the row id: run it from the flow list, from another flow (\"Run a Child Flow\") or from a button.");
                else
                    _gaps.BehaviourDifferences.Add("Both run asynchronously, but the flow is started by a webhook trigger and has its own quotas and request limits.");
                if (!_manual && (_model.Trigger.OnDemand || _model.Trigger.AsChildWorkflow))
                    _gaps.BehaviourDifferences.Add("The workflow could also be started on demand or as a child workflow; the flow only runs on its Dataverse trigger. "
                        + "Create a separate flow with a manual trigger if that use is still needed.");
                if (_model.AllSteps.OfType<WaitStep>().Any(w => w.IsTimeout))
                    _gaps.BehaviourDifferences.Add("A flow run lasts at most 30 days: a Delay until a later date fails, where the workflow waited. Waits on a date column that is empty fail too, where the workflow waited forever.");
                if (_manual && _model.AllSteps.OfType<StopStep>().Any())
                    _gaps.BehaviourDifferences.Add("A Stop step ends the flow before its response: a parent flow calling it with \"Run a Child Flow\" then sees the call fail or cancelled.");
                _gaps.BehaviourDifferences.Add("Security context: the workflow ran as " + (_model.RunAs == WorkflowRunAs.CallingUser ? "the calling user" : "its owner")
                    + "; the flow runs as " + RunAsLabel(runAs) + " (trigger setting \"Run as\").");
                _gaps.BehaviourDifferences.Add("History: runs appear in the flow run history, no longer in the system jobs.");
                _gaps.BehaviourDifferences.Add("Order of execution is not guaranteed between several flows or workflows on the same event.");
                if (_model.Trigger.OnUpdate && _model.Trigger.UpdateAttributes.Count == 0)
                    _gaps.BehaviourDifferences.Add("The workflow started on any column change; the flow does too (no filtering columns): consider adding some.");
                AddSelfUpdateNote();

                _gaps.Assumptions.Add("Run as: " + RunAsLabel(runAs) + (_owner._settings.RunAs == null ? " (closest to the workflow setting)." : " (chosen)."));

                _gaps.ActionsToDo.Add("Import the solution, then bind the connection reference " + _owner._settings.ConnectionReferenceLogicalName + " to a Dataverse connection.");
                // Seen in a trial environment: turning the flow on fails with MissingAdequateQuotaPolicy without such a licence.
                _gaps.ActionsToDo.Add("Check licences before turning the flow on: the Dataverse connector is Premium, so the flow owner needs Power Automate Premium "
                    + "or a licence that covers it (for example a Dynamics 365 licence for flows in the context of its apps).");
                if (_gaps.Steps.Any(s => s.Support != StepSupport.Automatic))
                    _gaps.ActionsToDo.Add("Open the flow in the designer and handle every \"Manual_step\" action and every partial step listed above.");
                _gaps.ActionsToDo.Add("Test the flow in a development environment, then turn it on and deactivate the original workflow (never both at once).");

                var entity = _model.PrimaryEntity;
                if (_model.Trigger.OnCreate) _gaps.SuggestedTests.Add("Create a row in the " + entity + " table and check every column the flow sets.");
                if (_model.Trigger.OnUpdate)
                    _gaps.SuggestedTests.Add("Update a row of the " + entity + " table" + (_model.Trigger.UpdateAttributes.Count == 0 ? string.Empty : " (" + string.Join(", ", _model.Trigger.UpdateAttributes) + ")")
                        + ", then change another column and check the flow does not run.");
                if (_model.Trigger.OnDelete) _gaps.SuggestedTests.Add("Delete a row of the " + entity + " table and check the flow run.");
                if (_manual) _gaps.SuggestedTests.Add("Run the flow with the id of a row of the " + entity + " table and check every column it sets.");
                foreach (var condition in _model.AllSteps.OfType<ConditionStep>())
                    for (var i = 0; i < condition.Branches.Count; i++)
                    {
                        var branch = condition.Branches[i];
                        _gaps.SuggestedTests.Add(condition.Id + ", branch " + (i + 1) + ": "
                            + (branch.Condition == null ? "none of the conditions above is true" : branch.Condition.ToString())
                            + " → expect " + (branch.Steps.Count == 0 ? "no action" : string.Join(", ", branch.Steps.Select(s => s.Id))) + ".");
                    }
                _gaps.SuggestedTests.Add("Run the original workflow and the flow on the same data and compare the rows column by column.");
            }

            private static string RunAsLabel(FlowRunAs runAs) =>
                runAs == FlowRunAs.TriggeringUser ? "the user who made the change" : runAs == FlowRunAs.RecordOwner ? "the owner of the row" : "the owner of the flow";
        }
    }
}
