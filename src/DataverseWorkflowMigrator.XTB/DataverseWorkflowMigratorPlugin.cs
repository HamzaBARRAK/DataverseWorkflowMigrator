using System;
using System.ComponentModel.Composition;
using System.IO;
using System.Reflection;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;

namespace DataverseWorkflowMigrator.XTB
{
    /// <summary>MEF entry point of the XrmToolBox tool.</summary>
    [Export(typeof(IXrmToolBoxPlugin)),
     ExportMetadata("Name", "Dataverse Workflow Migrator"),
     ExportMetadata("Description", "Audits classic Dataverse workflows (complexity, execution history, unused workflows) and converts them to Power Automate cloud flows in a solution, with a detailed gap report."),
     ExportMetadata("SmallImageBase64", SmallImage),
     ExportMetadata("BigImageBase64", BigImage),
     ExportMetadata("BackgroundColor", "#1F3A5F"),
     ExportMetadata("PrimaryFontColor", "#FFFFFF"),
     ExportMetadata("SecondaryFontColor", "#C9D7E8")]
    public class DataverseWorkflowMigratorPlugin : PluginBase
    {
        /// <summary>Sub-folder of the XrmToolBox Plugins folder that holds the libraries of this tool.</summary>
        public const string DependencyFolderName = "DataverseWorkflowMigrator";

        private const string SmallImage = "iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAILSURBVFhHY2DAAuQt4zXkreIT5C3jG6iCQWZZxRug24MBQArlLOPey1vF/6cFlrOM+y5vGV+Bbi8YyFnFbUfXQCssZxl3XN4+ngNuubxVfAa6IlpjOau4doTvQUGDRRHNsWm8BMj3BhgS9MKW8QEM8hbxBRgS9MKW8Q2gLAfKJpiS9MCjDhh0DtB1y/wfnt1OEJv45mEaRg5GdwDIcGJAcctsTMOwYI2Q6v/aMa1gGl0OrwN2Hjz7v3/uegy8euthohyg5JTx32nO2f/+h7/DsevSa//V/MuJcwAuC7DJY4sO54UXUSyHYY919/8r2KVQ7oDWySvg6eHVmw//567YCU4/IDWaEQ0YFiNjvdQ+yh2w89BZMI0MPn7++t8zvva/UeEcDEuRsXn9asodMG3xFni6AFl89dZDsBxIjU5iJ4alyNgwdwblDkCWT62YiKIGFMeem55gWAzCfvs//Vd2zyXsgGmLtsDjGBk3TlyK4QBsGJQOvLe9xLBcP3MyqlpcDiAECDkAhEFZ0aRsITjOQTSKz3E5wDq4GCPvY8OgxIZhGDkY3QF0x6MOgDqgAkOCXhjsAOt4BwwJ+uEEBlAHAYsEfbBlvAasXzAdQ5LGGNQTQ/SM7OM55KzinqMrohUG9z9BnRJkIG8fLyBnGTcfXTG1MbgPim45MoD2lDLA2ZOaGNQBso63QLcPAFQmNBrmr5YzAAAAAElFTkSuQmCC";
        private const string BigImage = "iVBORw0KGgoAAAANSUhEUgAAAFAAAABQCAYAAACOEfKtAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAQrSURBVHhe7ZxLaNRQFIZn6dKlq0QUi+JbWpxkUIeKVfFRd1aQXIUKiig+QIeCWFApuvCBm4It2oVWEay4UERQxEXdKLhQQRciiiKCoiJdRv7bmXZybmZyk9uRZnIOfF3MzZw7+bivpHByuZhhu2KZXRBF2xW7bEf0NgW4l/F7Wkbv1zjsNWIGOrBcb9hyvDHbFX6zY7neiO2KvfYaMZP6iBVIYrneV9pBVrAc76edF4cwiKibugHzluON0oRZxXK9t/ZKMZt6Cg1caLneB5ok68jRWBBF6isQcuSxvJpIiY6YT73JwDznaRuNHGBhm4tcLEO+wKhYrnchKA+jL8O7bVzkca5NzJoUiDNPyIVMbSzX65sQaLneA3oBUx8cbSrTF2e+TDxhTDnYke2CyCsNjB6O2JbDH6WB0SMvDvHxxQRH9GIE4nWO2shEwwINYYGGsEBDWKAhLNAQFmgICzSEBRrCAg1hgYawQENYoCE6Arfv7/MvDI40FPRB+00FOgJxg40O9EH7TQVZEjinfa+/cOeZAHPXH1Cui0UWBC7o6vWL/c/9zmdjoawdeuUv2n1W+Z4WSQSOvnyrrGFxQY7qwGe036nAOXVXEVaLVRcfy1FKc9QlicCpuNlG5Kxm3qYj/rrrbxRJUWy6/01ObZqvJs0ocPbqbr/j1ntFji6QqL02NqPAONO2Flgzad5Q0iKwdctBv6XYrXxOwfSjMpKy/EC/kl8hLQKPnr7if/ry3d9TuqS0VYMdlYpIysZ7n5X8CtNFYNTO/vDpi8C17TtKSk6sW1SCKTgC0X4CTBeBSWLw5kN/cce+iZw4y1EBpqw4PKD89gBpFoj49eevv1GckDmxZlEBpqw8eVv57QHSLPD1u4+BlxAYLVSAKakRGGcNxKjrOXdNyblkz3lFgCmtx4aUfgJMF4FRObELI+i6V01L53FFgCmRz8hpEYh1LmznpWy480GRkJTNj37IpxraR4C0CNRlKtdBPNHQ/ArNJhC0D7xQZMQFIzly9IFmFIgDNaYflRKHyAN0hWYUCJbuu+xvffJbEaND5M5bTRKBUUcOHf7HC1XsynHeCWLaao+8CkkENiIaIbBCW8+NulMaIxUbhtaaR8mCwAo4aOPJohpM9UTiKmRJYEPQEcj/WK+DjkCmDizQEBZoCAs0hAUawgINYYGGsEBDWKAhLNAQFmhIWWBJaWD0KAvsUhoYPRxRQtkTlL5UG5loHNGVQw0opYHRoyDy46WfuOxdbFCsbbL4GO/EsbEc7+qkwDYxi+tnxSZYMhlFBUMuYkJAmeSAPIQchVyEMRI5U2vWUS2IPE/lCHB0qRe4gCXWAE8eOoHDtSz5SxNklPK0rT/yaJTXxGGaLGvIuvq11jydwHaNM0+WNhjMPjl4oiqXxw1ZLhQFG3HwbkZwbzGl/QMe41nHFTbzgwAAAABJRU5ErkJggg==";

        /// <summary>
        /// The libraries of this tool are deployed in the <see cref="DependencyFolderName"/> sub-folder of the Plugins folder
        /// (Tool Library rule, avoids version conflicts with other tools): they are resolved from there.
        /// </summary>
        static DataverseWorkflowMigratorPlugin()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveFromDependencyFolder;
        }

        public override IXrmToolBoxPluginControl GetControl() => new DataverseWorkflowMigratorControl();

        private static Assembly? ResolveFromDependencyFolder(object sender, ResolveEventArgs args)
        {
            var pluginPath = typeof(DataverseWorkflowMigratorPlugin).Assembly.Location;
            var folder = Path.Combine(Path.GetDirectoryName(pluginPath) ?? ".", DependencyFolderName);
            var path = Path.Combine(folder, new AssemblyName(args.Name).Name + ".dll");
            if (!File.Exists(path)) return null;

            // Only for requests made by this tool: never take over the resolutions of other tools.
            var requesting = args.RequestingAssembly?.Location;
            if (requesting != null
                && !requesting.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(requesting, pluginPath, StringComparison.OrdinalIgnoreCase))
                return null;

            return Assembly.LoadFrom(path);
        }
    }
}
