using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace Architecture.Tests
{
    /// <summary>
    /// Dependency rules of the specification (section 0.3): the libraries depend neither on WinForms, XrmToolBox nor the
    /// Dataverse SDK; only the Dataverse project uses the SDK; the plugin ships one file, with its libraries merged into it.
    /// </summary>
    public class DependencyRulesTests
    {
        private const string SharedParser = "Xrm.Workflow.Core";
        private const string SharedParserPackage = "HamzaBarrak.Xrm.Workflow.Core";
        private const string Core = "DataverseWorkflowMigrator.Core";
        private const string Dataverse = "DataverseWorkflowMigrator.Dataverse";
        private const string Plugin = "DataverseWorkflowMigrator.XTB";

        /// <summary>Package and assembly name prefixes of each forbidden family.</summary>
        private static readonly Family WinForms = new Family("WinForms / WPF",
            packages: Array.Empty<string>(),
            assemblies: new[] { "System.Windows.Forms", "PresentationFramework", "PresentationCore", "WindowsBase" });

        private static readonly Family XrmToolBox = new Family("XrmToolBox",
            packages: new[] { "XrmToolBox", "MscrmTools." },
            assemblies: new[] { "XrmToolBox", "McTools." });

        private static readonly Family DataverseSdk = new Family("Dataverse SDK",
            packages: new[] { "Microsoft.CrmSdk.", "Microsoft.PowerPlatform.Dataverse.", "Microsoft.Xrm." },
            assemblies: new[] { "Microsoft.Xrm.", "Microsoft.Crm.", "Microsoft.PowerPlatform.Dataverse." });

        /// <summary>
        /// Direct packages allowed in the shipped projects, with their licence. Adding a dependency means adding it here,
        /// after checking its licence (MIT, Apache 2.0, BSD; anything else is reported first).
        /// </summary>
        private static readonly Dictionary<string, string> AllowedPackages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Newtonsoft.Json"] = "MIT, provided by XrmToolBox",
            ["XrmToolBoxPackage"] = "MIT, provided by XrmToolBox",
            ["MscrmTools.Xrm.Connection"] = "MIT, provided by XrmToolBox",
            ["Microsoft.Web.WebView2"] = "Microsoft licence, provided by XrmToolBox (only to exclude its build assets)",
            ["Microsoft.CrmSdk.CoreAssemblies"] = "Microsoft SDK licence, provided by XrmToolBox",
            ["Microsoft.PowerPlatform.Dataverse.Client"] = "Microsoft SDK licence, net10.0 only",
            ["System.Security.Cryptography.Xml"] = "MIT, security pin for Dataverse.Client",
            [SharedParserPackage] = "MIT, workflow XAML parser shared with other tools, merged into the plugin",
            ["ILRepack"] = "Apache 2.0, build tool only, never shipped",
        };

        /// <summary>Libraries merged into the plugin DLL (MergeLibraries target).</summary>
        private static readonly string[] MergedAssemblies = { SharedParser, Core, Dataverse };

        [Fact]
        public void Every_source_project_is_covered_by_the_rules()
        {
            Assert.Equal(new[] { Core, Dataverse, Plugin }.OrderBy(n => n, StringComparer.Ordinal), Repository.SourceProjectNames());
        }

        [Fact]
        public void Core_library_targets_netstandard20_only()
        {
            Assert.Equal(new[] { "netstandard2.0" }, Repository.TargetFrameworks(Core));
        }

        [Fact]
        public void Dataverse_project_targets_xrmtoolbox_and_modern_dotnet()
        {
            Assert.Equal(new[] { "net48", "net10.0" }, Repository.TargetFrameworks(Dataverse));
        }

        [Theory]
        [InlineData(Core, "")]
        [InlineData(Dataverse, Core)]
        public void Project_references_follow_the_layers(string project, string allowed)
        {
            var allowedReferences = allowed.Split(',', StringSplitOptions.RemoveEmptyEntries);
            Assert.All(Repository.Items(project, "ProjectReference"), reference => Assert.Contains(reference, allowedReferences));
        }

        [Fact]
        public void Shared_parser_package_has_a_fixed_version()
        {
            // A new version of the shared parser is taken on purpose, after running the tests: never a floating range.
            Assert.Matches(@"^\[[^,\]]+\]$", Repository.CentralPackageVersion(SharedParserPackage) ?? string.Empty);
        }

        [Theory]
        [InlineData(Core)]
        [InlineData(Dataverse)]
        [InlineData(Plugin)]
        public void Direct_packages_are_on_the_allowed_list(string project)
        {
            Assert.All(Repository.Items(project, "PackageReference"), package => Assert.True(
                AllowedPackages.ContainsKey(package),
                $"{project} references {package}, which is not on the allowed list: check its licence and add it to {nameof(AllowedPackages)}."));
        }

        [Theory]
        [MemberData(nameof(ForbiddenDependencies))]
        public void Library_does_not_depend_on_a_forbidden_family(string project, string familyName)
        {
            var family = Families.Single(f => f.Name == familyName);

            Assert.False(Repository.Property(project, "UseWindowsForms") && family == WinForms, $"{project} uses WinForms.");
            Assert.False(Repository.Property(project, "UseWPF") && family == WinForms, $"{project} uses WPF.");

            var references = Repository.Items(project, "Reference");
            Assert.DoesNotContain(references, family.MatchesAssembly);

            // Direct and transitive packages, every target framework.
            var packages = Repository.RestoredPackages(project);
            Assert.DoesNotContain(packages, family.MatchesPackage);

            foreach (var targetFramework in Repository.TargetFrameworks(project))
            {
                var compiled = Repository.CompiledReferences(project, targetFramework);
                Assert.DoesNotContain(compiled, family.MatchesAssembly);
            }
        }

        public static TheoryData<string, string> ForbiddenDependencies() => new TheoryData<string, string>
        {
            { Core, WinForms.Name },
            { Core, XrmToolBox.Name },
            { Core, DataverseSdk.Name },
            { Dataverse, WinForms.Name },
            { Dataverse, XrmToolBox.Name },
        };

        [Fact]
        public void Plugin_is_shipped_as_one_file()
        {
            var merged = Repository.MergedDirectory(Plugin);
            Assert.True(Directory.Exists(merged), $"{merged} not found: build the solution ({Repository.Configuration}) first.");

            var assemblies = Directory.GetFiles(merged, "*.*", SearchOption.AllDirectories)
                .Where(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                .Select(path => Path.GetRelativePath(merged, path));

            Assert.Equal(new[] { "DataverseWorkflowMigrator.dll" }, assemblies);
        }

        [Fact]
        public void Merged_plugin_references_no_library_of_its_own()
        {
            var references = Repository.MergedReferences(Plugin);

            Assert.DoesNotContain(references, reference => MergedAssemblies.Contains(reference));
        }

        [Fact]
        public void Shared_parser_is_merged_and_internal_in_the_plugin()
        {
            // Another tool may load another version of Xrm.Workflow.Core in the same XrmToolBox process. Merged, its types belong
            // to the plugin assembly and cannot clash with it. The model types used by the public API of
            // DataverseWorkflowMigrator.Core (Step, WorkflowModel...) stay public; the parser itself is internal.
            var types = Repository.MergedTypes(Plugin);

            Assert.Contains(types, t => t.Namespace == "Xrm.Workflow.Core.Parsing" && t.Name == "WorkflowXamlParser" && !t.IsPublic);
        }

        [Fact]
        public void Audit_uses_the_shared_analysis_and_has_none_of_its_own()
        {
            // The score, level and target come from Xrm.Workflow.Core.Analysis, so that every tool gives the same verdict.
            var types = Repository.MergedTypes(Plugin);

            Assert.Contains(types, t => t.Namespace == "Xrm.Workflow.Core.Analysis" && t.Name == "ComplexityAnalyzer");
            Assert.DoesNotContain(types, t => t.Namespace == "DataverseWorkflowMigrator.Core.Audit"
                && (t.Name == "ComplexityAnalyzer" || t.Name == "ComplexityLevel" || t.Name == "RecommendedTarget"));
        }

        [Fact]
        public void Saved_settings_types_stay_public_in_the_merged_plugin()
        {
            // The tool settings are saved by XrmToolBox with XmlSerializer, which needs public types.
            var types = Repository.MergedTypes(Plugin);

            Assert.Contains(types, t => t.Namespace == "DataverseWorkflowMigrator.Core.Audit" && t.Name == "ScoreSettings" && t.IsPublic);
        }

        [Fact]
        public void Repository_contains_no_out_of_scope_feature_folder()
        {
            // C# plug-in generation and guided cutover are out of the scope of this tool (specification, "Out of scope").
            var outOfScope = new[] { "CSharp", "Cutover" };
            var found = Directory.GetDirectories(Repository.SourceDirectory, "*", SearchOption.AllDirectories)
                .Where(path => !path.Contains(Path.DirectorySeparatorChar + "obj") && !path.Contains(Path.DirectorySeparatorChar + "bin"))
                .Where(path => outOfScope.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase));

            Assert.Empty(found);
        }

        private static IEnumerable<Family> Families => new[] { WinForms, XrmToolBox, DataverseSdk };

        private sealed class Family
        {
            private readonly string[] packages;
            private readonly string[] assemblies;

            public Family(string name, string[] packages, string[] assemblies)
            {
                Name = name;
                this.packages = packages;
                this.assemblies = assemblies;
            }

            public string Name { get; }

            public bool MatchesPackage(string package) => packages.Any(prefix => package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

            public bool MatchesAssembly(string assembly) => assemblies.Any(prefix => assembly.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
    }
}
