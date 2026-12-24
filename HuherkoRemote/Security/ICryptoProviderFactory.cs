namespace HuherkoRemote.Security
{
    public interface ICryptoProviderFactory
    {
        ICryptographyProvider Build();
    }
}