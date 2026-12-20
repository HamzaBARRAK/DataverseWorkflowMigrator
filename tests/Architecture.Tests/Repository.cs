using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Xml.Linq;

namespace Architecture.Tests
{
    /// <summary>Reads the projects of the repository: project files, restore results (project.assets.json) and build outputs.</summary>
    internal static class Repository
    {
        public static readonly string Root = FindRoot();

        /// <summary>Configuration of the current build (Debug or Release): the build outputs read are those of the same configuration.</summary>
        public static readonly string Configuration =
            typeof(Repository).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration ?? "Debug";

        public static string SourceDirectory => Path.Combine(Root, "src");

        public static IReadOnlyList<string> SourceProjectNames() =>
            Directory.GetFiles(SourceDirectory, "*.csproj", SearchOption.AllDirectories)
                .Select(path => Path.GetFileNameWithoutExtension(path))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

        public static XDocument ProjectFile(string project) =>
            XDocument.Load(Path.Combine(SourceDirectory, project, project + ".csproj"));

        public static IReadOnlyList<string> TargetFrameworks(string project)
        {
            var properties = ProjectFile(project).Descendants().Where(e => e.Name.LocalName is "TargetFramework" or "TargetFrameworks");
            return properties.SelectMany(e => e.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
        }

        /// <summary>Items of the project file (PackageReference, ProjectReference, Reference...) by their Include value.</summary>
        public static IReadOnlyList<string> Items(string project, string itemType) =>
            ProjectFile(project).Descendants()
                .Where(e => e.Name.LocalName == itemType)
                .Select(e => (string?)e.Attribute("Include"))
                .Where(include => include != null)
                .Select(include => itemType == "ProjectReference" ? Path.GetFileNameWithoutExtension(include!) : include!)
                .ToList();

        public static bool Property(string project, string name) =>
            ProjectFile(project).Descendants().Any(e => e.Name.LocalName == name && string.Equals(e.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));

        /// <summary>Every package restored for the project, direct and transitive, all target frameworks together.</summary>
        public static IReadOnlyList<string> RestoredPackages(string project)
        {
            var assets = Path.Combine(SourceDirectory, project, "obj", "project.assets.json");
            if (!File.Exists(assets))
                throw new InvalidOperationException($"{assets} not found: restore the solution before running the architecture tests.");

            using var json = JsonDocument.Parse(File.ReadAllText(assets));
            return json.RootElement.GetProperty("libraries").EnumerateObject()
                .Where(library => library.Value.GetProperty("type").GetString() == "package")
                .Select(library => library.Name.Split('/')[0])
                .ToList();
        }

        public static string OutputDirectory(string project, string targetFramework) =>
            Path.Combine(SourceDirectory, project, "bin", Configuration, targetFramework);

        /// <summary>Names of the assemblies referenced by the compiled assembly (read from metadata, the assembly is not loaded).</summary>
        public static IReadOnlyList<string> CompiledReferences(string project, string targetFramework, string? assemblyName = null)
        {
            var path = Path.Combine(OutputDirectory(project, targetFramework), (assemblyName ?? project) + ".dll");
            if (!File.Exists(path))
                throw new InvalidOperationException($"{path} not found: build the solution ({Configuration}) before running the architecture tests.");

            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            var metadata = pe.GetMetadataReader();
            return metadata.AssemblyReferences.Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name)).ToList();
        }

        private static string FindRoot()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "DataverseWorkflowMigrator.sln")))
                    return directory.FullName;
            }
            throw new InvalidOperationException("Repository root (DataverseWorkflowMigrator.sln) not found.");
        }
    }
}
