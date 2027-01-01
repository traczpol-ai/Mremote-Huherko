using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Xml;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Security;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Fuzzing;

/// <summary>
/// Gives damaged input to a parser, many times. Input number n depends only on the seed, the target and n, so a
/// failure on one computer is the same failure on another.
/// </summary>
/// <remarks>
/// HUHERKO_FUZZ_ITERATIONS: how many inputs each target gets, for example 100000 for a run at night.
/// HUHERKO_FUZZ_SEED: another number gives other inputs. HUHERKO_FUZZ_ONLY: runs only the input with this number.
/// </remarks>
internal static class Fuzz
{
    private const int DefaultSeed = 20261224;
    private const int DefaultIterations = 3000;
    private const int MostFailuresShown = 10;
    private const int LongestInputShown = 1500;
    private static readonly TimeSpan LimitPerInput = TimeSpan.FromSeconds(20);

    /// <param name="target">Names the parser in the log. A part of the seed.</param>
    /// <param name="create">Makes one input.</param>
    /// <param name="check">Parses the input and checks the result with <see cref="Expect"/>.</param>
    /// <param name="isRefusal">Whether an exception of the parser says that the input is not valid. Null: <see cref="IsRefusal"/>.</param>
    /// <param name="share">Below 1 for a slow parser, which gets fewer inputs.</param>
    public static void Run<T>(string target, Func<Random, T> create, Action<T> check,
                              Func<Exception, bool> isRefusal = null, double share = 1)
    {
        isRefusal ??= IsRefusal;
        int seed = Number("HUHERKO_FUZZ_SEED") ?? DefaultSeed;
        int? only = Number("HUHERKO_FUZZ_ONLY");
        int first = only ?? 0;
        int count = only != null ? 1 : Math.Max(1, (int)((Number("HUHERKO_FUZZ_ITERATIONS") ?? DefaultIterations) * share));
        TestContext.Progress.WriteLine($"Fuzzing {target}: seed {seed}, inputs {first} to {first + count - 1}");
        // The checks look for messages of their own input.
        Runtime.MessageCollector.ClearMessages();

        Dictionary<string, string> failures = [];
        int refused = 0;
        int current = first;
        bool allChecked = false;
        long started = Stopwatch.GetTimestamp();
        long begin = started;

        Thread worker = new(() =>
        {
            for (int number = first; number < first + count && failures.Count < MostFailuresShown; number++)
            {
                Volatile.Write(ref started, Stopwatch.GetTimestamp());
                Volatile.Write(ref current, number);
                bool isCreated = false;
                T input = default;
                try
                {
                    input = create(RandomFor(seed, target, number));
                    isCreated = true;
                    check(input);
                }
                // Nothing but the parser may refuse. Without the other catch, an exception here would end the process.
                catch (Exception ex) when (isCreated && ex is not FuzzFailure && isRefusal(ex))
                {
                    refused++;
                }
                catch (Exception ex)
                {
                    // One entry for each place that fails, with the first input that led there.
                    string place = $"{ex.GetType().Name} {(ex.StackTrace ?? "").Split('\n')[0].Trim()} {(ex is FuzzFailure ? ex.Message : "")}";
                    failures.TryAdd(place, $"Input {number}: {ex.GetType().Name}: {ex.Message}\n{FirstLines(ex.StackTrace, 6)}\nInput: {Show(input)}");
                }
                finally
                {
                    // The collector compares each new message with all others, which would make a long run slow.
                    Runtime.MessageCollector.ClearMessages();
                }
            }

            Volatile.Write(ref allChecked, true);
        }) { IsBackground = true, Name = $"Fuzzing {target}" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();

        while (!worker.Join(200))
        {
            if (Stopwatch.GetElapsedTime(Volatile.Read(ref started)) > LimitPerInput)
            {
                // Windows cleans up the windows of the thread after its last input. That is not the time of an input.
                if (Volatile.Read(ref allChecked))
                {
                    TestContext.Out.WriteLine($"Fuzzing {target}: the thread has checked every input, but not ended after {LimitPerInput.TotalSeconds} s");
                    break;
                }

                int number = Volatile.Read(ref current);
                Assert.Fail($"{target}: input {number} of seed {seed} took more than {LimitPerInput.TotalSeconds} s.\n" +
                            $"Input: {Show(create(RandomFor(seed, target, number)))}");
            }
        }

        TestContext.Out.WriteLine($"Fuzzing {target}: seed {seed}, {count} inputs, {refused} refused, {failures.Count} failures, {Stopwatch.GetElapsedTime(begin).TotalSeconds:F1} s");
        Assert.That(failures.Values, Is.Empty, $"{target}, seed {seed}:\n{string.Join("\n\n", failures.Values)}\n");
    }

    /// <summary>The text of a file in the folder Resources of the tests.</summary>
    public static string Resource(string name, [CallerFilePath] string sourceFilePath = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "Resources", name));

    /// <summary>Fails the input that is being checked.</summary>
    public static void Expect(bool condition, string what)
    {
        if (!condition) throw new FuzzFailure(what);
    }

    /// <summary>
    /// An exception that says what is wrong with the input. A null reference or an index out of range says only that
    /// the parser did not expect it.
    /// </summary>
    public static bool IsRefusal(Exception ex)
    {
        if (ex is ArgumentNullException or ArgumentOutOfRangeException) return false;

        Type[] refusals =
        [
            typeof(XmlException), typeof(FormatException), typeof(OverflowException), typeof(IOException), typeof(InvalidDataException),
            typeof(ArgumentException), typeof(ConnectionFileFormatException), typeof(EncryptionException), typeof(Newtonsoft.Json.JsonException)
        ];
        return refusals.Any(type => type.IsInstanceOfType(ex));
    }

    private static Random RandomFor(int seed, string target, int number)
    {
        // HashCode and string.GetHashCode differ from one process to the next.
        uint hash = 2166136261;
        foreach (char c in $"{seed}|{target}|{number}") hash = unchecked((hash ^ c) * 16777619);
        return new Random((int)(hash & int.MaxValue));
    }

    private static int? Number(string variable)
    {
        string text = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(text)) return null;
        return int.TryParse(text, out int number) ? number : throw new FormatException($"{variable} is not a number: {text}");
    }

    private static string FirstLines(string text, int count) => string.Join('\n', (text ?? "").Split('\n').Take(count));

    private static string Show<T>(T input)
    {
        if (input is byte[] bytes)
        {
            string base64 = Convert.ToBase64String(bytes);
            return $"{bytes.Length} bytes, base64 {(base64.Length > LongestInputShown ? base64[..LongestInputShown] + "..." : base64)}";
        }

        string text = input is IEnumerable<string> list ? string.Join(" | ", list) : input?.ToString() ?? "";
        StringBuilder shown = new();
        foreach (char c in text.Take(LongestInputShown))
            shown.Append(c is >= ' ' and < '\u007F' ? c : $"\\u{(int)c:X4}");
        return $"{text.Length} characters: {shown}{(text.Length > LongestInputShown ? "..." : "")}";
    }

    internal sealed class FuzzFailure(string message) : Exception(message);
}
