namespace HuherkoRemote.Config.UserProfiles
{
    public interface IConnectionProfileDataProvider
    {
        string Load();
        void Save(string serializedConnections);
    }
}
