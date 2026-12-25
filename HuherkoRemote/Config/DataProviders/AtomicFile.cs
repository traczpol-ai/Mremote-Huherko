using System;
using System.IO;
using System.Text;

namespace HuherkoRemote.Config.DataProviders
{
    /// <summary>Replaces a file only after its complete new contents have reached the filesystem.</summary>
    public static class AtomicFile
    {
        public static void WriteAllText(string path, string content)
        {
            string destination = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(destination);
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                // Without WriteThrough: it makes Windows wait for the disk after every 4 KB, which took most of the time of
                // saving. The flush below brings the whole file to the disk, and only then it replaces the old one.
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true))
                    {
                        writer.Write(content);
                        writer.Flush();
                    }
                    stream.Flush(flushToDisk: true);
                }
                if (File.Exists(destination)) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
