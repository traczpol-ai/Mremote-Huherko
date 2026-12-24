using System;
using System.IO;
using NUnit.Framework;

namespace HuherkoRemote.Tests.TestHelpers
{
    /// <summary>
    /// Optional log of the exceptions seen during a test run, used by repeated validation runs.
    /// Nothing is written unless the environment variable HUHERKO_UI_DIAG_DIR names a directory.
    /// </summary>
    internal static class UiTestDiagnostics
    {
        public const string DirectoryVariable = "HUHERKO_UI_DIAG_DIR";

        private static readonly object Sync = new();

        private static string TargetDirectory => Environment.GetEnvironmentVariable(DirectoryVariable);

        public static bool Enabled => !string.IsNullOrEmpty(TargetDirectory);

        /// <summary>Appends an entry that starts with a line of the form "=== kind | time | pid | test".</summary>
        public static void Write(string kind, string details)
        {
            if (!Enabled)
                return;

            string entry = $"=== {kind} | {DateTime.Now:O} | pid {Environment.ProcessId} | test {TestContext.CurrentContext.Test.FullName}"
                           + Environment.NewLine + details + Environment.NewLine;
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(TargetDirectory);
                    File.AppendAllText(Path.Combine(TargetDirectory, $"ui-diagnostics-{Environment.ProcessId}.log"), entry);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Could not write UI test diagnostics: {ex.Message}{Environment.NewLine}{entry}");
            }
        }
    }
}
