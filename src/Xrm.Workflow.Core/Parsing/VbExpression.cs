using System;
using System.Collections.Generic;
using System.Text;

namespace Xrm.Workflow.Core.Parsing
{
    /// <summary>
    /// Minimal reader for the Visual Basic expressions the workflow designer writes in XAML attributes, such as
    /// <c>[New Object() { Microsoft.Xrm.Sdk.Workflow.WorkflowPropertyType.String, "Hello ", UpdateStep1_2, "String" }]</c>.
    /// It never evaluates anything: it only splits and unquotes.
    /// </summary>
    internal static class VbExpression
    {
        /// <summary>Removes the surrounding brackets of a XAML expression: <c>[x]</c> → <c>x</c>.</summary>
        public static string Unwrap(string expression)
        {
            var text = expression.Trim();
            if (text.Length >= 2 && text[0] == '[' && text[text.Length - 1] == ']')
                text = text.Substring(1, text.Length - 2).Trim();
            return text;
        }

        /// <summary>
        /// Items of an array literal <c>New Object() { a, b }</c>; for any other expression, the expression itself.
        /// Commas inside quotes, parentheses and braces are kept.
        /// </summary>
        public static List<string> ArrayItems(string expression)
        {
            var text = Unwrap(expression);
            var open = IndexOutsideQuotes(text, '{');
            if (open < 0 || !text.StartsWith("New ", StringComparison.OrdinalIgnoreCase))
                return new List<string> { text };
            var close = text.LastIndexOf('}');
            if (close < open) return new List<string> { text };
            return SplitTopLevel(text.Substring(open + 1, close - open - 1));
        }

        /// <summary>Arguments of a call or constructor: <c>New Money(10D)</c> → <c>10D</c>.</summary>
        public static List<string> CallArguments(string expression)
        {
            var open = IndexOutsideQuotes(expression, '(');
            var close = expression.LastIndexOf(')');
            if (open < 0 || close < open) return new List<string>();
            // "New Object()" has an empty argument list followed by an initializer: not a call with arguments.
            return SplitTopLevel(expression.Substring(open + 1, close - open - 1));
        }

        /// <summary>Content of a VB string literal (<c>"a ""b"""</c> → <c>a "b"</c>), or null when the token is not one.</summary>
        public static string? StringLiteral(string token)
        {
            var text = token.Trim();
            if (text.Length < 2 || text[0] != '"' || text[text.Length - 1] != '"') return null;
            var inner = text.Substring(1, text.Length - 2);
            // Reject "a" & "b": a closing quote not doubled inside the literal.
            for (var i = 0; i < inner.Length; i++)
            {
                if (inner[i] != '"') continue;
                if (i + 1 < inner.Length && inner[i + 1] == '"') i++;
                else return null;
            }
            return inner.Replace("\"\"", "\"");
        }

        public static bool IsIdentifier(string token)
        {
            var text = token.Trim();
            if (text.Length == 0 || !(char.IsLetter(text[0]) || text[0] == '_')) return false;
            foreach (var c in text)
                if (!(char.IsLetterOrDigit(c) || c == '_')) return false;
            return true;
        }

        private static List<string> SplitTopLevel(string text)
        {
            var items = new List<string>();
            var current = new StringBuilder();
            var depth = 0;
            var inQuotes = false;
            foreach (var c in text)
            {
                if (c == '"') inQuotes = !inQuotes;
                if (!inQuotes)
                {
                    if (c == '(' || c == '{') depth++;
                    else if (c == ')' || c == '}') depth--;
                    else if (c == ',' && depth == 0)
                    {
                        items.Add(current.ToString().Trim());
                        current.Clear();
                        continue;
                    }
                }
                current.Append(c);
            }
            if (current.ToString().Trim().Length > 0 || items.Count > 0) items.Add(current.ToString().Trim());
            return items;
        }

        private static int IndexOutsideQuotes(string text, char target)
        {
            var inQuotes = false;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '"') inQuotes = !inQuotes;
                else if (!inQuotes && text[i] == target) return i;
            }
            return -1;
        }
    }
}
