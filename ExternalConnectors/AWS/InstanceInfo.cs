namespace ExternalConnectors.AWS
{
    public class InstanceInfo
    {
        public string InstanceId { get; }
        public string Name { get; }
        public string Status { get; }
        public string PublicIP { get; }
        public string PrivateIP { get; }
        public InstanceInfo(string instanceId, string name, int? stateCode, string? publicIp, string? privateIp)
        {
            InstanceId = instanceId;
            Name = name;

            switch(stateCode)
            {
                case 0: Status = "Pending"; break;
                case 16: Status = "Running"; break;
                case 32: Status = "Shutdown"; break;
                case 48: Status = "Terminated"; break;
                case 64: Status = "Stopping"; break;
                case 80: Status = "Stopped"; break;
                default: Status = "Unknown"; break;
            };

            PublicIP = publicIp ?? "";
            PrivateIP = privateIp ?? "";

        }
    }
}
