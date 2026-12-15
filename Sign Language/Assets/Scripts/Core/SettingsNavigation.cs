namespace SawtakBeidak.Core
{
    public static class SettingsNavigation
    {
        private static string returnScene;

        public static void Open()
        {
            string current = SceneTransition.CurrentScene;
            returnScene = current == SceneNames.Settings ? returnScene : current;
            SceneTransition.Push(SceneNames.Settings);
        }

        public static void GoBack()
        {
            if (SceneTransition.IsLoading) return;
            string target = string.IsNullOrEmpty(returnScene) ? SceneNames.Profile : returnScene;
            returnScene = null;
            if (target == SceneNames.Profile) ProfileNavigation.OpenOwnProfile();
            else SceneTransition.LoadScene(target);
        }
    }
}
