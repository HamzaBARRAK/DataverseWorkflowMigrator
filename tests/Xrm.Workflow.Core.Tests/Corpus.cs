using System;
using System.IO;
using Xrm.Workflow.Core.Parsing;

namespace Xrm.Workflow.Core.Tests
{
    /// <summary>XAML files of the corpus, copied next to the test assembly.</summary>
    internal static class Corpus
    {
        public static string Read(string relativePath) =>
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "corpus", relativePath));

        public static XamlParseResult ParseSynthetic(string fileName, string primaryEntity = "account") =>
            WorkflowXamlParser.Parse(Read(Path.Combine("synthetic", fileName)), primaryEntity);
    }
}
