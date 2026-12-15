namespace SawtakBeidak.Core
{
    public interface IScreenShownHandler
    {
        void OnScreenShown(bool firstTime);
    }

    public interface IBackHandler
    {
        bool HandleBack();
    }
}
