using Microsoft.Win32;

namespace ExternalConnectors.AWS
{
    public class EC2FetchDataService
    {
        private static DateTime lastFetch;
        private static List<InstanceInfo>? lastData;

        // input must be in format "AWSAPI:instanceid" where instanceid is the ec2 instance id, e.g. i-066f750a76c97583d
        public static async Task<string> GetEC2InstanceDataAsync(string input, string region)
        {
            // get secret id
            if (!input.StartsWith("AWSAPI:"))
                throw new Exception("calling this function requires AWSAPI: input");
            string InstanceID = input[7..];

            // init connection credentials, display popup if necessary
            AWSConnectionData.Init();
            var alldata = await GetEC2IPDataAsync(region);
            var found = alldata.Where(x => x.InstanceId == InstanceID).SingleOrDefault();
            return (found == null) ? "" : found.PublicIP;
        }

        private static async Task<List<InstanceInfo>> GetEC2IPDataAsync(string region)
        {
            // caching
            TimeSpan timeSpan = DateTime.Now - lastFetch;
            if (timeSpan.TotalMinutes < 1 && lastData != null)
                return lastData;

            // The region of the connection has never had an effect here: the client was always made for this one.
            using Ec2Client client = new(AWSConnectionData.awsKeyID, AWSConnectionData.awsKey, "eu-central-1");
            List<InstanceInfo> instanceList = await client.DescribeInstancesAsync();

            lastData = instanceList.OrderBy(x => x.Name).ToList();
            lastFetch = DateTime.Now;
            return lastData;
        }


        public static class AWSConnectionData
        {
            private static readonly RegistryKey key = ConnectorRegistryKey.Open("AWS", @"SOFTWARE\mRemoteAWSInterface");

            public static string awsKeyID = "";
            public static string awsKey = "";
            //public static string _region = "eu-central-1";

            public static void Init()
            {
                if (awsKey != "")
                    return;
                // display gui and ask for data
                AWSConnectionForm f = new();
                f.tbAccesKeyID.Text = "" + key.GetValue("KeyID");
                f.tbAccesKey.Text = "" + key.GetValue("Key");
                //f.tbRegion.Text = "" + key.GetValue("Region");
                //if (f.tbRegion.Text == null || f.tbRegion.Text.Length < 2)
                //    f.tbRegion.Text = region;
                _ = f.ShowDialog();

                if (f.DialogResult != DialogResult.OK)
                    return;

                // store values to memory
                awsKeyID = f.tbAccesKeyID.Text;
                awsKey = f.tbAccesKey.Text;
                //region = f.tbRegion.Text;


                // write values to registry
                key.SetValue("KeyID", awsKeyID);
                key.SetValue("Key", awsKey);
                //key.SetValue("Region", region);
                key.Close();
            }
        }

    }
}
