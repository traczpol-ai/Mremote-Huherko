using System;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql
{
    public class SqlConnectionListMetaData
    {
        public string Name { get; set; }
        public string Protected { get; set; }
        public bool Export { get; set; }
        public Version ConfVersion { get; set; }

        /// <summary>Empty for a list with the encryption of versions before 3.3.2 of the tables.</summary>
        public string KdfAlgorithm { get; set; } = "";
        public int KdfIterations { get; set; }
        public string KdfSalt { get; set; } = "";
        public string CipherMode { get; set; } = "";

        internal bool HasEarlierEncryption => string.IsNullOrEmpty(KdfAlgorithm) && string.IsNullOrEmpty(KdfSalt);
    }
}
