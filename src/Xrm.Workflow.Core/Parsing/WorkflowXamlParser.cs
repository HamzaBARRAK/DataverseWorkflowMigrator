using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Xrm.Workflow.Core.Model;

namespace Xrm.Workflow.Core.Parsing
{
    /// <summary>Steps read from a workflow XAML, or the reason it could not be read.</summary>
    public sealed class XamlParseResult
    {
        public XamlParseResult(IEnumerable<Step> steps, string? error)
        {
            Steps = steps.ToList();
            Error = error;
        }

        public IReadOnlyList<Step> Steps { get; }
        public string? Error { get; }
    }

    /// <summary>
    /// Reads the XAML of a classic workflow into an ordered tree of <see cref="Step"/>. The XAML is loaded as XML and never
    /// executed. Activities are matched on their class name only, so the 5.0.0.0 and 9.0.0.0 versions of the Microsoft
    /// assemblies read the same. Anything not recognised becomes an <see cref="UnknownStep"/>: the parser never throws.
    /// </summary>
    /// <remarks>
    /// Activity and argument names come from workflows exported from Dataverse; the ones not yet seen in the reference corpus
    /// (corpus/reference) are hypotheses and are listed in docs/xaml-activities.md.
    /// </remarks>
    public static class WorkflowXamlParser
    {
        public static XamlParseResult Parse(string? xaml, string? primaryEntity)
        {
            if (string.IsNullOrWhiteSpace(xaml))
                return new XamlParseResult(Enumerable.Empty<Step>(), "The workflow has no XAML definition.");

            XDocument document;
            try
            {
                document = XDocument.Parse(xaml, LoadOptions.None);
            }
            catch (XmlException ex)
            {
                return new XamlParseResult(Enumerable.Empty<Step>(), "The XAML is not valid XML: " + ex.Message);
            }

            try
            {
                return new XamlParseResult(new Session(document, primaryEntity?.ToLowerInvariant()).Read(), null);
            }
            catch (Exception ex)
            {
                // Defensive: a parser bug must never stop an audit of hundreds of workflows.
                return new XamlParseResult(Enumerable.Empty<Step>(), "The XAML could not be read: " + ex.Message);
            }
        }

        private sealed class StepLabel
        {
            public StepLabel(string id, string? description)
            {
                Id = id;
                Description = description;
            }

            public string Id { get; }
            public string? Description { get; }
        }

        private sealed class Session
        {
            private static readonly Regex LabelRegex = new Regex(@"^\s*(?<id>[A-Za-z]+Step\d+(?:_\d+)?)\s*(?::\s*(?<d>.*))?$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
            private static readonly Regex EntityKeyRegex = new Regex(@"(?:InputEntities|UpdatedEntities|CreatedEntities)\(\s*""(?<key>[^""]+)""\s*\)", RegexOptions.CultureInvariant);
            private static readonly Regex GuidRegex = new Regex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.CultureInvariant);
            private static readonly Regex NumberRegex = new Regex(@"^(?<n>-?\d+(?:\.\d+)?(?:E[+-]?\d+)?)(?<s>[DRFLISUC@!#%&]?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            private static readonly Regex DurationAddRegex = new Regex(@"^(?<span>[A-Za-z_][A-Za-z0-9_]*)\.Add\((?<date>.+)\)$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
            private static readonly Regex OptionValueRegex = new Regex(@"OptionSetValue\(\s*(?<v>-?\d+)\s*\)", RegexOptions.CultureInvariant);

            /// <summary>Activities that only move data between variables: read through their outputs, never steps themselves.</summary>
            private static readonly HashSet<string> Plumbing = new HashSet<string>(StringComparer.Ordinal)
            {
                "GetEntityProperty", "EvaluateExpression", "EvaluateCondition", "EvaluateLogicalCondition", "ConvertCrmXrmTypes", "Assign", "Persist", "Variable",
                // x:Null: an empty Else branch.
                "Null",
            };

            /// <summary>Target type names the designer appends to the parameters of <c>CreateCrmType</c>.</summary>
            private static readonly HashSet<string> TargetTypeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "String", "Memo", "Picklist", "OptionSetValue", "Lookup", "Owner", "Customer", "EntityReference", "Money", "Integer", "Int32",
                "BigInt", "Boolean", "DateTime", "Decimal", "Float", "Double", "State", "Status", "PartyList", "EntityCollection", "UniqueIdentifier", "Key",
            };

            private readonly XDocument _document;
            private readonly string? _primaryEntity;
            private readonly Dictionary<string, XElement> _producers = new Dictionary<string, XElement>(StringComparer.Ordinal);
            private readonly Dictionary<string, string> _aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            private readonly Dictionary<string, ValueExpression> _stepOutputs = new Dictionary<string, ValueExpression>(StringComparer.Ordinal);
            private readonly Dictionary<string, List<FieldAssignment>> _pending = new Dictionary<string, List<FieldAssignment>>(StringComparer.Ordinal);
            private readonly Dictionary<string, DurationValue> _durations = new Dictionary<string, DurationValue>(StringComparer.Ordinal);
            private readonly HashSet<string> _empty = new HashSet<string>(StringComparer.Ordinal);

            /// <summary>Variables written by an output argument or an Assign: never read as empty values.</summary>
            private readonly HashSet<string> _written = new HashSet<string>(StringComparer.Ordinal);
            private readonly HashSet<string> _resolving = new HashSet<string>(StringComparer.Ordinal);
            private int _anonymous;

            public Session(XDocument document, string? primaryEntity)
            {
                _document = document;
                _primaryEntity = primaryEntity;
            }

            public List<Step> Read()
            {
                var root = _document.Root!;
                RegisterProducers(root);
                var workflow = root.DescendantsAndSelf().FirstOrDefault(e => e.Name.LocalName == "Workflow") ?? root;
                return ReadActivities(Activities(workflow));
            }

            // ----- Variables -----

            /// <summary>Every variable is written once by a known activity: index them so values can be resolved in any order.</summary>
            private void RegisterProducers(XElement root)
            {
                foreach (var el in root.Descendants())
                {
                    if (el.Name.LocalName == "OutArgument") _written.Add(VbExpression.Unwrap(el.Value));
                    if (el.Name.LocalName == "Assign" && Attr(el, "To") is string target) _written.Add(VbExpression.Unwrap(target));
                    var kind = Kind(el);
                    switch (kind)
                    {
                        case "GetEntityProperty":
                            Register(Attr(el, "Value"), el);
                            break;
                        case "EvaluateExpression":
                        case "EvaluateCondition":
                        case "EvaluateLogicalCondition":
                        case "ConvertCrmXrmTypes":
                            Register(Arg(el, "Result"), el);
                            break;
                        case "Assign":
                            var to = Attr(el, "To");
                            var value = Attr(el, "Value");
                            // "X = IIf(IsNothing(X), DateTime.MaxValue, X)" (wait until an empty date) refers to itself: X keeps its producer.
                            if (to != null && value != null && VbExpression.IsIdentifier(VbExpression.Unwrap(to))
                                && !Regex.IsMatch(value, @"\b" + Regex.Escape(VbExpression.Unwrap(to)) + @"\b"))
                                _aliases[VbExpression.Unwrap(to)] = value;
                            break;
                        case "Variable":
                            // Durations typed in the designer: <Variable x:TypeArguments="mxsw:XrmTimeSpan"> with an XrmTimeSpan default.
                            var span = el.Descendants().FirstOrDefault(d => d.Name.LocalName == "XrmTimeSpan");
                            var variable = Attr(el, "Name");
                            if (variable != null && Attr(el, "Default") == null && !el.Elements().Any()) _empty.Add(variable);
                            if (span != null && variable != null)
                                _durations[variable] = new DurationValue(Int(span, "Years"), Int(span, "Months"), Int(span, "Days"), Int(span, "Hours"), Int(span, "Minutes"));
                            break;
                    }

                    if ((IsCustomActivity(el) && el.Name.LocalName == "ActivityReference") || kind == "InvokeSdkMessageActivity")
                    {
                        var stepId = LabelOf(el)?.Id ?? TypeName(el).Split('.').Last();
                        foreach (var output in ArgumentElements(el).Where(a => a.Name.LocalName == "OutArgument"))
                        {
                            var key = Key(output);
                            var variable = VbExpression.Unwrap(output.Value);
                            if (key != null && VbExpression.IsIdentifier(variable))
                                _stepOutputs[variable] = new StepOutputValue(stepId, key, kind == "InvokeSdkMessageActivity");
                        }
                    }
                }
            }

            private static int Int(XElement el, string attribute) =>
                int.TryParse(Attr(el, attribute), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

            private void Register(string? expression, XElement producer)
            {
                if (expression == null) return;
                var name = VbExpression.Unwrap(expression);
                if (VbExpression.IsIdentifier(name)) _producers[name] = producer;
            }

            private ValueExpression ResolveValue(string? expression)
            {
                if (expression == null) return new LiteralValue(LiteralType.Null, null);
                var text = VbExpression.Unwrap(expression);
                return text.Length == 0 ? new LiteralValue(LiteralType.Null, null) : ParseItem(text);
            }

            private ValueExpression ResolveVariable(string name)
            {
                if (_stepOutputs.TryGetValue(name, out var output)) return output;
                if (_durations.TryGetValue(name, out var duration)) return duration;
                if (!_resolving.Add(name)) return new UnknownValue(name);
                try
                {
                    if (_aliases.TryGetValue(name, out var alias)) return ResolveValue(alias);
                    if (_producers.TryGetValue(name, out var producer)) return FromProducer(producer);
                    // A step variable declared and never written: the designer's way of setting an empty value.
                    if (_empty.Contains(name) && !_written.Contains(name)) return new LiteralValue(LiteralType.Null, null);
                    return new UnknownValue(name);
                }
                finally
                {
                    _resolving.Remove(name);
                }
            }

            private ValueExpression FromProducer(XElement producer)
            {
                switch (Kind(producer))
                {
                    case "GetEntityProperty":
                        var attribute = Attr(producer, "Attribute");
                        return attribute == null
                            ? (ValueExpression)new UnknownValue(producer.ToString(SaveOptions.DisableFormatting))
                            : new FieldValue(Record(Attr(producer, "Entity"), Attr(producer, "EntityName")), attribute.ToLowerInvariant());
                    case "EvaluateExpression":
                        return FromExpression(Arg(producer, "ExpressionOperator"), Arg(producer, "Parameters"), TargetType(producer));
                    case "ConvertCrmXrmTypes":
                        // Type conversion added by the designer before an action or custom activity input: same value.
                        return ResolveValue(Arg(producer, "Value"));
                    default:
                        return new UnknownValue(Kind(producer) ?? producer.Name.LocalName);
                }
            }

            /// <summary>An <c>EvaluateExpression</c> activity: typed constant, text with dynamic parts, default value, date or operation.</summary>
            private ValueExpression FromExpression(string? @operator, string? parameters, string? targetType)
            {
                var items = parameters == null ? new List<string>() : VbExpression.ArrayItems(parameters).Where(i => i.Length > 0).ToList();
                switch (@operator)
                {
                    case "CreateCrmType":
                        return CreateCrmType(items);
                    case "SelectFirstNonNull":
                        return new FirstNonNullValue(items.Select(ParseItem));
                    case "RetrieveCurrentTime":
                    // Start time of a wait: in the flow, the time the Delay action is reached.
                    case "RetrieveLastExecutionTime":
                        return new CurrentTimeValue();
                    case "Add" when string.Equals(targetType, "String", StringComparison.Ordinal):
                        // Several dynamic values typed in one text column: the designer joins them with Add.
                        return new TextTemplate(items.Select(ParseItem));
                    case null:
                        return new UnknownValue(parameters ?? "EvaluateExpression");
                    default:
                        return new OperationValue(@operator, items.Where(i => !IsPropertyType(i)).Select(ParseItem));
                }
            }

            /// <summary>
            /// <c>{ WorkflowPropertyType.X, value parts…, "TargetType" }</c>. String values may mix literal parts and variables.
            /// </summary>
            private ValueExpression CreateCrmType(List<string> items)
            {
                if (items.Count == 0) return new UnknownValue("CreateCrmType");
                var propertyType = IsPropertyType(items[0]) ? items[0].Split('.').Last() : null;
                var rest = propertyType == null ? items : items.Skip(1).ToList();
                if (rest.Count >= 2 && TargetTypeNames.Contains(VbExpression.StringLiteral(rest[rest.Count - 1]) ?? string.Empty))
                    rest.RemoveAt(rest.Count - 1);
                var values = rest.Select(ParseItem).ToList();

                switch (propertyType)
                {
                    case "String":
                        values = values.Where(v => !(v is LiteralValue l && l.Type == LiteralType.String && l.Text == string.Empty)).ToList();
                        if (values.Count == 0) return new LiteralValue(LiteralType.String, string.Empty);
                        if (values.Count == 1) return values[0];
                        return new TextTemplate(values);
                    case "OptionSetValue":
                        return Typed(values, LiteralType.OptionSet);
                    case "Money":
                        return Typed(values, LiteralType.Money);
                    case "Decimal":
                        return Typed(values, LiteralType.Decimal);
                    case "Int32":
                    case "Integer":
                        return Typed(values, LiteralType.Integer);
                    case "Double":
                    case "Float":
                        return Typed(values, LiteralType.Double);
                    case "Boolean":
                        var boolean = Typed(values, LiteralType.Boolean);
                        return boolean is LiteralValue b && b.Text != null
                            ? new LiteralValue(LiteralType.Boolean, b.Text == "1" || string.Equals(b.Text, "true", StringComparison.OrdinalIgnoreCase) ? "true" : "false")
                            : boolean;
                    case "DateTime":
                        return Typed(values, LiteralType.DateTime);
                    case "Guid":
                        return values.Count == 1 && values[0] is LiteralValue guid && guid.Text != null && GuidRegex.IsMatch(guid.Text)
                            ? new LiteralValue(LiteralType.Other, GuidRegex.Match(guid.Text).Value)
                            : new UnknownValue(string.Join(", ", items));
                    case "PartyList":
                        return values.Count == 1 ? values[0] : new PartyListValue(values);
                    case "EntityReference":
                        // The designer wraps a fixed owner twice: { EntityReference, <reference>, "Owner" }.
                        if (values.Count == 1 && (!(values[0] is LiteralValue) || ((LiteralValue)values[0]).Type == LiteralType.EntityReference)) return values[0];
                        var texts = values.OfType<LiteralValue>().Select(v => v.Text ?? string.Empty).ToList();
                        var id = texts.FirstOrDefault(t => GuidRegex.IsMatch(t));
                        var entity = texts.FirstOrDefault(t => t.Length > 0 && !GuidRegex.IsMatch(t));
                        return id == null ? new UnknownValue(string.Join(", ", items)) : new LiteralValue(LiteralType.EntityReference, GuidRegex.Match(id).Value, entity?.ToLowerInvariant());
                    default:
                        return values.Count == 1 ? values[0] : new UnknownValue(string.Join(", ", items));
                }
            }

            private static ValueExpression Typed(List<ValueExpression> values, LiteralType type)
            {
                if (values.Count != 1) return new UnknownValue(string.Join(", ", values));
                return values[0] is LiteralValue literal && literal.Type != LiteralType.Null ? new LiteralValue(type, literal.Text, literal.Entity) : values[0];
            }

            /// <summary>One VB item: literal, constructor (Money, OptionSetValue, EntityReference), variable or unknown text.</summary>
            private ValueExpression ParseItem(string token)
            {
                var text = token.Trim();
                var str = VbExpression.StringLiteral(text);
                if (str != null) return new LiteralValue(LiteralType.String, str);
                if (text == "Nothing" || text == "{x:Null}") return new LiteralValue(LiteralType.Null, null);
                if (text == "True" || text == "False") return new LiteralValue(LiteralType.Boolean, text.ToLowerInvariant());

                var number = NumberRegex.Match(text);
                if (number.Success)
                {
                    var suffix = number.Groups["s"].Value.ToUpperInvariant();
                    var type = suffix == "D" || suffix == "@" ? LiteralType.Decimal
                        : suffix == "R" || suffix == "F" || suffix == "!" || suffix == "#" || number.Groups["n"].Value.Contains(".") ? LiteralType.Double
                        : LiteralType.Integer;
                    return new LiteralValue(type, number.Groups["n"].Value);
                }

                // DirectCast(x, System.String) / CType(x, T): only the value matters.
                if (text.StartsWith("DirectCast(", StringComparison.OrdinalIgnoreCase) || text.StartsWith("CType(", StringComparison.OrdinalIgnoreCase))
                {
                    var cast = VbExpression.CallArguments(text);
                    return cast.Count > 0 ? ParseItem(cast[0]) : new UnknownValue(text);
                }

                if (text.StartsWith("New ", StringComparison.OrdinalIgnoreCase))
                {
                    var name = text.Substring(4).Split('(')[0].Trim().Split('.').Last();
                    var args = VbExpression.CallArguments(text);
                    switch (name)
                    {
                        case "Money":
                            return args.Count == 1 ? Typed(new List<ValueExpression> { ParseItem(args[0]) }, LiteralType.Money) : new UnknownValue(text);
                        case "OptionSetValue":
                            return args.Count == 1 ? Typed(new List<ValueExpression> { ParseItem(args[0]) }, LiteralType.OptionSet) : new UnknownValue(text);
                        case "Guid":
                            return args.Count == 1 ? new LiteralValue(LiteralType.Other, VbExpression.StringLiteral(args[0]) ?? args[0]) : new UnknownValue(text);
                        case "EntityReference":
                            var id = GuidRegex.Match(text);
                            var entity = args.Count > 0 ? VbExpression.StringLiteral(args[0]) : null;
                            return id.Success ? new LiteralValue(LiteralType.EntityReference, id.Value, entity?.ToLowerInvariant()) : new UnknownValue(text);
                        case "DateTime":
                            return new LiteralValue(LiteralType.DateTime, string.Join(", ", args));
                    }
                    return new UnknownValue(text);
                }

                if (text == "DateTime.UtcNow" || text == "DateTime.Now" || text == "System.DateTime.UtcNow") return new CurrentTimeValue();

                // ".ToUniversalTime()" on a date: same value.
                const string universal = ".ToUniversalTime()";
                if (text.EndsWith(universal, StringComparison.Ordinal)) return ParseItem(text.Substring(0, text.Length - universal.Length));

                // "duration.Add(date)": wait for a duration ("WaitTimeoutStep4_2.Add(DateTime.UtcNow)").
                var add = DurationAddRegex.Match(text);
                if (add.Success && _durations.TryGetValue(add.Groups["span"].Value, out var span))
                    return new OperationValue("Add", new[] { ParseItem(add.Groups["date"].Value), span });

                if (text.Length > 2 && text[0] == '#' && text[text.Length - 1] == '#')
                    return new LiteralValue(LiteralType.DateTime, text.Substring(1, text.Length - 2));
                if (VbExpression.IsIdentifier(text)) return ResolveVariable(text);
                if (IsPropertyType(text)) return new LiteralValue(LiteralType.Other, text.Split('.').Last());
                return new UnknownValue(text);
            }

            /// <summary>The TargetType argument of an activity, without its XAML prefix ("x:String" gives "String").</summary>
            private static string? TargetType(XElement el)
            {
                var argument = ArgumentElements(el).FirstOrDefault(a => Key(a) == "TargetType");
                var value = argument?.Descendants().Select(d => Attr(d, "Value")).FirstOrDefault(v => v != null);
                return value?.Split(':').Last();
            }

            private static bool IsPropertyType(string token) => token.Trim().IndexOf("WorkflowPropertyType.", StringComparison.Ordinal) >= 0;

            // ----- Conditions -----

            private ConditionExpression ResolveCondition(string? expression)
            {
                if (expression == null) return new UnknownCondition("(none)");
                var name = VbExpression.Unwrap(expression);
                if (!VbExpression.IsIdentifier(name) || !_producers.TryGetValue(name, out var producer) || !_resolving.Add(name))
                    return new UnknownCondition(name);
                try
                {
                    switch (Kind(producer))
                    {
                        case "EvaluateCondition":
                            var parameters = Arg(producer, "Parameters");
                            var values = parameters == null
                                ? new List<ValueExpression>()
                                : VbExpression.ArrayItems(parameters).Where(i => i.Length > 0 && i != "{x:Null}").Select(ParseItem).ToList();
                            return new ComparisonCondition(ResolveValue(Arg(producer, "Operand")), Arg(producer, "ConditionOperator") ?? "?", values);
                        case "EvaluateLogicalCondition":
                            return new LogicalCondition(
                                string.Equals(Arg(producer, "LogicalOperator"), "Or", StringComparison.OrdinalIgnoreCase),
                                ResolveCondition(Arg(producer, "LeftOperand")),
                                ResolveCondition(Arg(producer, "RightOperand")));
                        default:
                            return new UnknownCondition(name);
                    }
                }
                finally
                {
                    _resolving.Remove(name);
                }
            }

            // ----- Steps -----

            private List<Step> ReadActivities(IEnumerable<XElement> activities)
            {
                var steps = new List<Step>();
                foreach (var activity in activities) ReadActivity(activity, steps);
                return steps;
            }

            private void ReadActivity(XElement el, List<Step> steps)
            {
                if (IsCustomActivity(el))
                {
                    steps.Add(CustomActivity(el));
                    return;
                }

                var kind = Kind(el);
                if (kind == null || Plumbing.Contains(kind)) return;

                switch (kind)
                {
                    case "Sequence":
                    case "Composite":
                    case "Workflow":
                        steps.AddRange(ReadActivities(Activities(el)));
                        return;
                    case "SetEntityProperty":
                        RecordAssignment(el);
                        return;
                    case "UpdateEntity":
                    {
                        var label = Label(el);
                        steps.Add(new UpdateStep(label.Id, label.Description, Record(Attr(el, "Entity"), Attr(el, "EntityName")), Take(Attr(el, "Entity"))));
                        return;
                    }
                    case "CreateEntity":
                    {
                        var label = Label(el);
                        var entity = (Attr(el, "EntityName") ?? "?").ToLowerInvariant();
                        steps.Add(new CreateStep(label.Id, label.Description, entity, Take(Attr(el, "Entity"))));
                        return;
                    }
                    case "AssignEntity":
                    {
                        var label = Label(el);
                        steps.Add(new AssignStep(label.Id, label.Description, Record(Attr(el, "Entity") ?? Attr(el, "EntityId"), Attr(el, "EntityName")), ResolveValue(Arg(el, "Owner"))));
                        return;
                    }
                    case "SetState":
                    case "SetStateEntity":
                    {
                        var label = Label(el);
                        steps.Add(new SetStateStep(label.Id, label.Description, Record(Attr(el, "Entity") ?? Attr(el, "EntityId"), Attr(el, "EntityName")),
                            OptionValue(el, "State"), OptionValue(el, "Status")));
                        return;
                    }
                    case "StartChildWorkflow":
                    {
                        var label = Label(el);
                        var id = GuidRegex.Match(Arg(el, "WorkflowId") ?? string.Empty);
                        var childEntity = Attr(el, "EntityName")?.ToLowerInvariant();
                        steps.Add(new ChildWorkflowStep(label.Id, label.Description, id.Success ? Guid.Parse(id.Value) : (Guid?)null, childEntity,
                            Record(Attr(el, "EntityId"), childEntity)));
                        return;
                    }
                    case "TerminateWorkflow":
                    case "StopWorkflow":
                    {
                        var label = Label(el);
                        var exception = Arg(el, "Exception") ?? string.Empty;
                        var reason = Arg(el, "Reason");
                        var message = reason != null ? ResolveValue(reason) : null;
                        if (message == null || message is UnknownValue)
                        {
                            var literal = VbExpression.CallArguments(VbExpression.Unwrap(exception)).Select(VbExpression.StringLiteral).FirstOrDefault(s => s != null);
                            if (literal != null) message = new LiteralValue(LiteralType.String, literal);
                        }
                        steps.Add(new StopStep(label.Id, label.Description, exception.IndexOf("Canceled", StringComparison.OrdinalIgnoreCase) >= 0, message));
                        return;
                    }
                    case "Postpone":
                    {
                        if (IsInsideWait(el)) return;
                        var label = Label(el);
                        steps.Add(new WaitStep(label.Id, label.Description, null, ResolveValue(Arg(el, "PostponeUntil")), Enumerable.Empty<Step>()));
                        return;
                    }
                    case "ConditionSequence":
                        steps.Add(ConditionSequence(el));
                        return;
                    case "InvokeSdkMessageActivity":
                        steps.Add(Action(el));
                        return;
                    case "ConditionBranch":
                    {
                        var branches = new List<ConditionBranch>();
                        ReadBranch(el, branches);
                        var label = Label(el);
                        steps.Add(new ConditionStep(label.Id, label.Description, branches));
                        return;
                    }
                }

                if (kind.StartsWith("SendEmail", StringComparison.Ordinal))
                {
                    var label = Label(el);
                    var template = GuidRegex.Match(Arg(el, "TemplateId") ?? string.Empty);
                    var usesTemplate = template.Success || kind.IndexOf("Template", StringComparison.Ordinal) >= 0;
                    steps.Add(new SendEmailStep(label.Id, label.Description, Take(Attr(el, "Entity")), usesTemplate, template.Success ? Guid.Parse(template.Value) : (Guid?)null));
                    return;
                }

                var children = Activities(el).ToList();
                if (children.Count > 0)
                {
                    steps.AddRange(ReadActivities(children));
                    return;
                }

                var unknown = Label(el);
                steps.Add(new UnknownStep(unknown.Id, unknown.Description, kind, "Activity not recognised by the parser."));
            }

            /// <summary>"Check condition" (Wait = False) or "Wait condition" (Wait = True), with its branches.</summary>
            private Step ConditionSequence(XElement el)
            {
                var label = Label(el);
                var branches = new List<ConditionBranch>();
                var others = new List<Step>();
                foreach (var child in Activities(el))
                {
                    if (Kind(child) == "ConditionBranch") ReadBranch(child, branches);
                    else ReadActivity(child, others);
                }
                if (others.Count > 0) branches.Add(new ConditionBranch(null, others));

                if (!string.Equals(Arg(el, "Wait"), "True", StringComparison.OrdinalIgnoreCase))
                    return new ConditionStep(label.Id, label.Description, branches);

                var postpone = el.Descendants().FirstOrDefault(d => Kind(d) == "Postpone");
                var until = postpone == null ? null : ResolveValue(Arg(postpone, "PostponeUntil"));
                var first = branches.FirstOrDefault();
                var condition = first?.Condition;
                if (until != null && condition is UnknownCondition) condition = null;
                return new WaitStep(label.Id, label.Description, condition, until, first?.Steps ?? (IEnumerable<Step>)Array.Empty<Step>());
            }

            /// <summary>A ConditionBranch: Then becomes a branch; Else holds either the next branches (Otherwise if) or the Otherwise steps.</summary>
            private void ReadBranch(XElement branch, List<ConditionBranch> branches)
            {
                var conditionText = Arg(branch, "Condition");
                var condition = conditionText == null || string.Equals(VbExpression.Unwrap(conditionText), "True", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : ResolveCondition(conditionText);
                var then = Property(branch, "Then");
                branches.Add(new ConditionBranch(condition, then == null ? new List<Step>() : ReadBody(then)));

                var @else = Property(branch, "Else");
                if (@else == null) return;
                var body = Kind(@else) == "Composite" ? Activities(@else).ToList() : new List<XElement> { @else };
                var otherwise = new List<Step>();
                foreach (var activity in body)
                {
                    if (Kind(activity) == "ConditionBranch") ReadBranch(activity, branches);
                    else ReadActivity(activity, otherwise);
                }
                if (otherwise.Count > 0) branches.Add(new ConditionBranch(null, otherwise));
            }

            private List<Step> ReadBody(XElement body)
            {
                if (Kind(body) == "Composite") return ReadActivities(Activities(body));
                var steps = new List<Step>();
                ReadActivity(body, steps);
                return steps;
            }

            private Step CustomActivity(XElement el)
            {
                var label = LabelOf(el) ?? new StepLabel(TypeName(el).Split('.').Last(), null);
                var inputs = new List<KeyValuePair<string, ValueExpression>>();
                var outputs = new List<string>();
                if (el.Name.LocalName == "ActivityReference")
                {
                    foreach (var argument in ArgumentElements(el))
                    {
                        var key = Key(argument);
                        if (key == null) continue;
                        if (argument.Name.LocalName == "OutArgument") outputs.Add(key);
                        else inputs.Add(new KeyValuePair<string, ValueExpression>(key, ResolveValue(argument.Value)));
                    }
                }
                else
                {
                    foreach (var attribute in el.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName != "DisplayName"))
                        inputs.Add(new KeyValuePair<string, ValueExpression>(attribute.Name.LocalName, ResolveValue(attribute.Value)));
                }
                var assembly = AssemblyName(el);
                return new CustomActivityStep(label.Id, label.Description, TypeName(el), assembly, inputs, outputs);
            }

            /// <summary>"Perform action" step: a Dataverse message (action or Custom API) called with its inputs.</summary>
            private Step Action(XElement el)
            {
                var label = Label(el);
                var inputs = new List<KeyValuePair<string, ValueExpression>>();
                var outputs = new List<string>();
                foreach (var argument in ArgumentElements(el))
                {
                    var key = Key(argument);
                    if (key == null) continue;
                    if (argument.Name.LocalName == "OutArgument") outputs.Add(key);
                    else inputs.Add(new KeyValuePair<string, ValueExpression>(key, ResolveValue(argument.Value)));
                }
                return new ActionStep(label.Id, label.Description, Attr(el, "SdkMessageName") ?? "?", Attr(el, "SdkMessageEntityName")?.ToLowerInvariant(), inputs, outputs);
            }

            private void RecordAssignment(XElement el)
            {
                var attribute = Attr(el, "Attribute");
                var key = EntityKey(Attr(el, "Entity"));
                if (attribute == null || key == null) return;
                if (!_pending.TryGetValue(key, out var list)) _pending[key] = list = new List<FieldAssignment>();
                list.RemoveAll(a => string.Equals(a.Attribute, attribute, StringComparison.OrdinalIgnoreCase));
                list.Add(new FieldAssignment(attribute.ToLowerInvariant(), ResolveValue(Attr(el, "Value"))));
            }

            /// <summary>Columns set on an entity variable since its last Create, Update or Send.</summary>
            private List<FieldAssignment> Take(string? entityExpression)
            {
                var key = EntityKey(entityExpression);
                if (key == null || !_pending.TryGetValue(key, out var list)) return new List<FieldAssignment>();
                _pending.Remove(key);
                return list;
            }

            private static string? EntityKey(string? entityExpression) => entityExpression == null ? null : VbExpression.Unwrap(entityExpression);

            private RecordReference Record(string? entityExpression, string? entityName)
            {
                var entity = entityName?.ToLowerInvariant();
                if (entityExpression == null) return RecordReference.Primary(entity ?? _primaryEntity);
                var match = EntityKeyRegex.Match(entityExpression);
                return match.Success
                    ? RecordReference.FromKey(match.Groups["key"].Value, entity, _primaryEntity)
                    : RecordReference.Unknown(VbExpression.Unwrap(entityExpression), entity);
            }

            private int? OptionValue(XElement el, string name)
            {
                var text = Arg(el, name);
                var property = el.Elements().FirstOrDefault(e => e.Name.LocalName.EndsWith("." + name, StringComparison.Ordinal));
                if (property != null)
                {
                    var option = property.Descendants().FirstOrDefault(d => d.Name.LocalName == "OptionSetValue");
                    var value = option == null ? null : Attr(option, "Value");
                    if (value != null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var fromElement)) return fromElement;
                    text = property.Value;
                }
                if (text == null) return null;
                var match = OptionValueRegex.Match(text);
                if (match.Success) return int.Parse(match.Groups["v"].Value, CultureInfo.InvariantCulture);
                var resolved = ResolveValue(text) as LiteralValue;
                return resolved?.Text != null && int.TryParse(resolved.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : (int?)null;
            }

            private bool IsInsideWait(XElement el) =>
                el.Ancestors().Any(a => Kind(a) == "ConditionSequence" && string.Equals(Arg(a, "Wait"), "True", StringComparison.OrdinalIgnoreCase));

            // ----- Labels -----

            private StepLabel Label(XElement el) => LabelOf(el) ?? new StepLabel("Step" + (++_anonymous).ToString(CultureInfo.InvariantCulture), Attr(el, "DisplayName"));

            /// <summary>
            /// The designer name of the step: the DisplayName of the activity ("UpdateStep3"), completed by the DisplayName of its
            /// enclosing Sequence, which carries the description ("UpdateStep3: Key account").
            /// </summary>
            private static StepLabel? LabelOf(XElement el)
            {
                var own = ParseLabel(Attr(el, "DisplayName"));
                StepLabel? outer = null;
                for (var ancestor = el.Parent; ancestor != null; ancestor = ancestor.Parent)
                {
                    var kind = Kind(ancestor);
                    if (kind == "ConditionSequence" || kind == "ConditionBranch" || kind == "Composite" || kind == "Workflow") break;
                    if (kind != "Sequence") continue;
                    outer = ParseLabel(Attr(ancestor, "DisplayName"));
                    break;
                }
                if (own == null) return outer;
                if (outer != null && string.Equals(outer.Id, own.Id, StringComparison.Ordinal) && own.Description == null) return outer;
                return own;
            }

            private static StepLabel? ParseLabel(string? displayName)
            {
                if (displayName == null) return null;
                var match = LabelRegex.Match(displayName);
                if (!match.Success) return null;
                var description = match.Groups["d"].Success ? match.Groups["d"].Value.Trim() : null;
                return new StepLabel(match.Groups["id"].Value, string.IsNullOrEmpty(description) ? null : description);
            }

            // ----- XAML structure -----

            /// <summary>
            /// Kind of an activity: the class name of an ActivityReference (version, culture and token ignored), otherwise the
            /// element name. Property elements ("Sequence.Variables") have no kind.
            /// </summary>
            private static string? Kind(XElement el)
            {
                var local = el.Name.LocalName;
                if (local.IndexOf('.') >= 0) return null;
                if (local != "ActivityReference") return local;
                var type = TypeName(el);
                return type.Length == 0 ? null : type.Split('.').Last();
            }

            private static string TypeName(XElement el)
            {
                if (el.Name.LocalName != "ActivityReference")
                {
                    var ns = el.Name.NamespaceName;
                    var clr = ns.StartsWith("clr-namespace:", StringComparison.Ordinal) ? ns.Substring("clr-namespace:".Length).Split(';')[0] : ns;
                    return clr + "." + el.Name.LocalName;
                }
                return (Attr(el, "AssemblyQualifiedName") ?? string.Empty).Split(',')[0].Trim();
            }

            private static string? AssemblyName(XElement el)
            {
                if (el.Name.LocalName == "ActivityReference")
                {
                    var parts = (Attr(el, "AssemblyQualifiedName") ?? string.Empty).Split(',');
                    return parts.Length > 1 ? parts[1].Trim() : null;
                }
                var assembly = el.Name.NamespaceName.Split(';').FirstOrDefault(p => p.StartsWith("assembly=", StringComparison.Ordinal));
                return assembly?.Substring("assembly=".Length);
            }

            /// <summary>
            /// Custom workflow activities: any activity class outside the workflow engine and System namespaces. Activities shipped by
            /// Microsoft solutions (Microsoft.Crm.AssistantStudioPlugins, Microsoft.Dynamics.*) are custom activities too.
            /// </summary>
            private static bool IsCustomActivity(XElement el)
            {
                string type;
                if (el.Name.LocalName == "ActivityReference") type = TypeName(el);
                else if (el.Name.NamespaceName.StartsWith("clr-namespace:", StringComparison.Ordinal) && el.Name.LocalName.IndexOf('.') < 0) type = TypeName(el);
                else return false;
                return type.Length > 0
                    && !type.StartsWith("Microsoft.Crm.Workflow.", StringComparison.Ordinal)
                    && !type.StartsWith("Microsoft.Xrm.Sdk.", StringComparison.Ordinal)
                    && !type.StartsWith("System.", StringComparison.Ordinal);
            }

            /// <summary>Child activities: the "Activities" collection of an ActivityReference, or the non-property children.</summary>
            private static IEnumerable<XElement> Activities(XElement el)
            {
                if (el.Name.LocalName == "ActivityReference")
                {
                    return el.Elements()
                        .Where(e => e.Name.LocalName == "ActivityReference.Properties")
                        .Elements()
                        .Where(e => Key(e) == "Activities")
                        .Elements();
                }
                return el.Elements().Where(e => e.Name.LocalName.IndexOf('.') < 0);
            }

            private static XElement? Property(XElement el, string key) =>
                el.Elements().Where(e => e.Name.LocalName == "ActivityReference.Properties").Elements().FirstOrDefault(e => Key(e) == key);

            /// <summary>Arguments of an ActivityReference, or of a typed activity ("InvokeSdkMessageActivity.Arguments").</summary>
            private static IEnumerable<XElement> ArgumentElements(XElement el) =>
                el.Elements().Where(e => e.Name.LocalName == el.Name.LocalName + ".Arguments").Elements();

            /// <summary>An argument: XML attribute, ActivityReference argument (x:Key) or property element ("SetState.State").</summary>
            private static string? Arg(XElement el, string name)
            {
                var attribute = Attr(el, name);
                if (attribute != null) return attribute;
                var argument = ArgumentElements(el).FirstOrDefault(a => Key(a) == name);
                if (argument != null) return NullIfEmpty(argument.Value);
                var property = el.Elements().FirstOrDefault(e => e.Name.LocalName == el.Name.LocalName + "." + name);
                return property == null ? null : NullIfEmpty(property.Value);
            }

            private static string? Attr(XElement el, string name)
            {
                var attribute = el.Attributes().FirstOrDefault(a => a.Name.LocalName == name && !a.IsNamespaceDeclaration);
                if (attribute == null) return null;
                var value = attribute.Value.Trim();
                return value.Length == 0 || value == "{x:Null}" ? null : value;
            }

            private static string? Key(XElement el) => el.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value;

            private static string? NullIfEmpty(string value)
            {
                var trimmed = value.Trim();
                return trimmed.Length == 0 ? null : trimmed;
            }
        }
    }
}
