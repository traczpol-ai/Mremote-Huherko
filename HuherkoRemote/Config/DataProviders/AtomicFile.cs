using System;
using System.IO;
using System.Text;

namespace HuherkoRemote.Config.DataProviders
{
    /// <summary>Replaces a file only after its complete new contents have reached the filesystem.</summary>
    public static class AtomicFile
    {
        public static void WriteAllText(string path, string content) => WriteAllText(path, content, null);

        /// <param name="replaced">
        /// Where to leave the file that was replaced, in the same folder, or null. It is the one that was there at that moment, also
        /// if another program has written it just before.
        /// </param>
        internal static void WriteAllText(string path, string content, string replaced)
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
                if (File.Exists(destination)) Replace(temporary, destination, replaced);
                else File.Move(temporary, destination);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static void Replace(string temporary, string destination, string replaced)
        {
            try
            {
                File.Replace(temporary, destination, replaced);
            }
            catch (IOException) when (replaced != null)
            {
                // Windows can have renamed the old file before it failed. Some network drives cannot keep it at all.
                if (!File.Exists(destination) && File.Exists(replaced)) File.Move(replaced, destination);
                File.Replace(temporary, destination, null);
            }
        }
    }
}
