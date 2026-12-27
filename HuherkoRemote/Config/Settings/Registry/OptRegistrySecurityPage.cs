using System.Runtime.Versioning;
using Microsoft.Win32;
using HuherkoRemote.App.Info;
using HuherkoRemote.Security;
using HuherkoRemote.Tools.WindowsRegistry;

namespace HuherkoRemote.Config.Settings.Registry
{
    [SupportedOSPlatform("windows")]
    public sealed partial class OptRegistrySecurityPage
    {
        /// <summary>
        /// Specifies whether the complete connections file is encrypted.
        /// </summary>
        public WinRegistryEntry<bool> EncryptCompleteConnectionsFile { get; private set; }

        /// <summary>
        /// Specifies whether the connections file is protected with Windows DPAPI
        /// (<see cref="HuherkoRemote.Security.SymmetricEncryption.DpapiCryptographyProvider"/>) instead of a
        /// password-derived key. When set, the Encryption Engine / Block Cipher Mode / KDF Iterations
        /// settings below have no effect, since DPAPI uses none of them.
        /// </summary>
        public WinRegistryEntry<bool> UseDpapiProtection { get; private set; }

        /// <summary>
        /// Specifies whether Windows Hello may unlock the master password on this computer.
        /// </summary>
        public WinRegistryEntry<bool> UseWindowsHello { get; private set; }

        /// <summary>
        /// Specifies whether the program asks for the master password again after the computer was locked.
        /// </summary>
        public WinRegistryEntry<bool> LockWithComputer { get; private set; }

        /// <summary>
        /// Whether an administrator turned on DPAPI for the connections file. Only then a file may be without a master password.
        /// </summary>
        internal static bool IsDpapiEnforced { get; private set; }

        /// <summary>
        /// Specifies the encryption engine used for encryption.
        /// </summary>
        public WinRegistryEntry<string> EncryptionEngine { get; private set; }

        /// <summary>
        /// Specifies the block cipher mode used for encryption.
        /// </summary>
        public WinRegistryEntry<string> EncryptionBlockCipherMode { get; private set; }

        /// <summary>
        /// Specifies the number of iterations used in the encryption key derivation process.
        /// </summary>
        public WinRegistryEntry<int> EncryptionKeyDerivationIterations { get; private set; }

        public OptRegistrySecurityPage() : this(WindowsRegistryInfo.Hive, WindowsRegistryInfo.SecurityOptions)
        {
        }

        /// <summary>
        /// Initializes a new instance reading from an explicit hive/subkey instead of the production
        /// <see cref="WindowsRegistryInfo.Hive"/>/<see cref="WindowsRegistryInfo.SecurityOptions"/>
        /// location. Internal so tests (<c>InternalsVisibleTo("HuherkoRemote.Tests")</c>) can exercise this
        /// class against a throwaway <see cref="RegistryHive.CurrentUser"/> path instead of
        /// <see cref="RegistryHive.LocalMachine"/>, which would require administrator rights to write.
        /// </summary>
        /// <param name="hive">The registry hive to read settings from.</param>
        /// <param name="subKey">The registry subkey to read settings from.</param>
        internal OptRegistrySecurityPage(RegistryHive hive, string subKey)
        {
            EncryptCompleteConnectionsFile = new WinRegistryEntry<bool>(hive, subKey, nameof(EncryptCompleteConnectionsFile)).ReadPolicy();
            UseDpapiProtection = new WinRegistryEntry<bool>(hive, subKey, nameof(UseDpapiProtection)).ReadPolicy();
            UseWindowsHello = new WinRegistryEntry<bool>(hive, subKey, nameof(UseWindowsHello)).ReadPolicy();
            LockWithComputer = new WinRegistryEntry<bool>(hive, subKey, nameof(LockWithComputer)).ReadPolicy();
            EncryptionEngine = new WinRegistryEntry<string>(hive, subKey, nameof(EncryptionEngine)).ReadPolicy();
            EncryptionBlockCipherMode = new WinRegistryEntry<string>(hive, subKey, nameof(EncryptionBlockCipherMode)).ReadPolicy();
            EncryptionKeyDerivationIterations = new WinRegistryEntry<int>(hive, subKey, nameof(EncryptionKeyDerivationIterations)).ReadPolicy();

            SetupValidation();
            Apply();
        }

        /// <summary>
        /// Configures validation settings for various parameters
        /// </summary>
        private void SetupValidation()
        {
            var SecurityPage = new UI.Forms.OptionsPages.SecurityPage();

            EncryptionEngine.SetValidation<BlockCipherEngines>();
            EncryptionBlockCipherMode.SetValidation<BlockCipherModes>();

            int EncryptionKeyDerivIteraMin = (int)SecurityPage.numberBoxKdfIterations.Minimum;
            int EncryptionKeyDerivIteraMax = (int)SecurityPage.numberBoxKdfIterations.Maximum;
            EncryptionKeyDerivationIterations.SetValidation(EncryptionKeyDerivIteraMin, EncryptionKeyDerivIteraMax);
        }

        /// <summary>
        /// Applies registry settings and overrides various properties.
        /// </summary>
        private void Apply()
        {
            ApplyEncryptCompleteConnectionsFile();
            ApplyUseDpapiProtection();
            ApplyMasterPassword();
            ApplyEncryptionEngine();
            ApplyEncryptionBlockCipherMode();
            ApplyEncryptionKeyDerivationIterations();
        }

        private void ApplyEncryptCompleteConnectionsFile()
        {
            if (EncryptCompleteConnectionsFile.IsSet)
                Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile = EncryptCompleteConnectionsFile.Value;
        }

        private void ApplyMasterPassword()
        {
            if (UseWindowsHello.IsSet)
                Properties.OptionsSecurityPage.Default.UseWindowsHello = UseWindowsHello.Value;
            if (LockWithComputer.IsSet)
                Properties.OptionsSecurityPage.Default.LockWithComputer = LockWithComputer.Value;
        }

        private void ApplyUseDpapiProtection()
        {
            IsDpapiEnforced = UseDpapiProtection.IsSet && UseDpapiProtection.Value;
            if (UseDpapiProtection.IsSet)
                Properties.OptionsSecurityPage.Default.UseDpapiProtection = UseDpapiProtection.Value;
        }

        private void ApplyEncryptionEngine()
        {
            if (EncryptionEngine.IsValid)
            {
                BlockCipherEngines blockCipherEngines = (BlockCipherEngines)System.Enum.Parse(typeof(BlockCipherEngines), EncryptionEngine.Value, ignoreCase: true);
                Properties.OptionsSecurityPage.Default.EncryptionEngine = blockCipherEngines;
            }
        }

        private void ApplyEncryptionBlockCipherMode()
        {
            if (EncryptionBlockCipherMode.IsValid)
            {
                BlockCipherModes blockCipherModes = (BlockCipherModes)System.Enum.Parse(typeof(BlockCipherModes), EncryptionBlockCipherMode.Value, ignoreCase: true);
                Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode = blockCipherModes;
            }
        }

        private void ApplyEncryptionKeyDerivationIterations()
        {
            if (EncryptionKeyDerivationIterations.IsValid)
                Properties.OptionsSecurityPage.Default.EncryptionKeyDerivationIterations = EncryptionKeyDerivationIterations.Value;
        }
    }
}