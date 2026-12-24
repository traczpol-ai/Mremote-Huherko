using System;
using System.Collections.Generic;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

// Applies to every test of the assembly, around its SetUp and TearDown.
[assembly: FailOnUiThreadException]

namespace HuherkoRemote.Tests.TestHelpers
{
    /// <summary>
    /// Fails the running test when WinForms reports an unhandled exception on its thread, instead of
    /// letting the "Unhandled exception" dialog block the test host.
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    public sealed class FailOnUiThreadExceptionAttribute : Attribute, ITestAction
    {
        [ThreadStatic]
        private static Stack<UiThreadExceptionGuard> _guards;

        /// <summary>False for the tests of this attribute, which raise exceptions on purpose.</summary>
        internal bool RecordDiagnostics { get; set; } = true;

        public ActionTargets Targets => ActionTargets.Test;

        public void BeforeTest(ITest test)
        {
            Action<string> record = RecordDiagnostics
                ? report => UiTestDiagnostics.Write("ThreadException", report)
                : null;
            _guards ??= new Stack<UiThreadExceptionGuard>();
            _guards.Push(new UiThreadExceptionGuard(record));
        }

        public void AfterTest(ITest test)
        {
            if (_guards == null || _guards.Count == 0)
                throw new InvalidOperationException("There is no UI thread exception guard for this test.");

            UiThreadExceptionGuard guard = _guards.Pop();
            guard.Dispose();

            string report = guard.GetReport();
            if (report == null)
                return;

            // NUnit replaces the message of an earlier failure with this one, so repeat it.
            TestContext.ResultAdapter result = TestContext.CurrentContext.Result;
            if (!string.IsNullOrEmpty(result.Message))
            {
                report += $"{Environment.NewLine}The test had already reported {result.Outcome}:"
                          + $"{Environment.NewLine}{result.Message}{Environment.NewLine}{result.StackTrace}";
            }

            throw new AssertionException(report);
        }
    }
}
