using System.IO;
using Newtonsoft.Json;

namespace DwmLab
{
    /// <summary>Environment url and user name of the last run, in dwmlab.connection.json at the repository root (ignored by git).</summary>
    internal sealed class ConnectionSettings
    {
        private const string FileName = "dwmlab.connection.json";

        public string? Url { get; set; }
        public string? UserName { get; set; }

        public static ConnectionSettings Load(string folder)
        {
            var path = Path.Combine(folder, FileName);
            return File.Exists(path) ? JsonConvert.DeserializeObject<ConnectionSettings>(File.ReadAllText(path)) ?? new ConnectionSettings() : new ConnectionSettings();
        }

        public void Save(string folder) => File.WriteAllText(Path.Combine(folder, FileName), JsonConvert.SerializeObject(this, Formatting.Indented));
    }
}
