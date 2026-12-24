namespace HuherkoRemote.Config
{
    public interface ILoader<out T>
    {
        T Load();
    }
}