namespace Golfie.Save
{
    public interface ISaveReader
    {
        T Load<T>(SaveKey<T> key) where T : notnull;
    }
}
