using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.Tools.CustomCollections;

namespace HuherkoRemote.Tools
{
    [SupportedOSPlatform("windows")]
    public class ExternalToolsService
    {
        public FullyObservableCollection<ExternalTool> ExternalTools { get; set; } = [];

        /// <summary>
        /// The file with the tools, when it is there but could not be read. Null otherwise.
        /// </summary>
        internal string UnreadableFile { get; set; }

        public ExternalTool GetExtAppByName(string name)
        {
            return ExternalTools.FirstOrDefault(extA => extA.DisplayName == name);
        }
    }
}