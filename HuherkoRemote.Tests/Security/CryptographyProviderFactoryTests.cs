using System;
using System.Collections;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using NUnit.Framework;


namespace HuherkoRemote.Tests.Security
{
    [TestFixture]
    public class CryptographyProviderFactoryTests
    {
        [TestCaseSource(typeof(TestCaseSources), nameof(TestCaseSources.AllEngineAndModeCombos))]
        public void CanCreateAeadProvidersWithCorrectEngine(BlockCipherEngines engine, BlockCipherModes mode)
        {
            var cryptoProvider = new CryptoProviderFactory(engine, mode).Build();
            Assert.That(cryptoProvider.CipherEngine, Is.EqualTo(engine));
        }

        [TestCaseSource(typeof(TestCaseSources), nameof(TestCaseSources.AllEngineAndModeCombos))]
        public void CanCreateAeadProvidersWithCorrectMode(BlockCipherEngines engine, BlockCipherModes mode)
        {
            var cryptoProvider = new CryptoProviderFactory(engine, mode).Build();
            Assert.That(cryptoProvider.CipherMode, Is.EqualTo(mode));
        }

        private class TestCaseSources
        {
            public static IEnumerable AllEngineAndModeCombos()
            {
                foreach (var engine in Enum.GetValues(typeof(BlockCipherEngines)))
                {
                    foreach (var mode in Enum.GetValues(typeof(BlockCipherModes)))
                    {
                        yield return new TestCaseData(engine, mode);
                    }
                }
            }
        }
    }
}