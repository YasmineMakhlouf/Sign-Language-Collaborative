namespace SawtakBeidak.Core
{
    public static class ProfileNavigation
    {
        public static string ViewedUserId { get; private set; }

        public static bool OpenEditorOnLoad { get; private set; }

        public static void OpenOwnProfile(bool openEditor = false)
        {
            ViewedUserId = null;
            OpenEditorOnLoad = openEditor;
            SceneTransition.LoadScene(SceneNames.Profile);
        }

        public static void OpenPublicProfile(string userId)
        {
            ViewedUserId = string.IsNullOrWhiteSpace(userId) ? null : userId;
            OpenEditorOnLoad = false;
            SceneTransition.LoadScene(SceneNames.Profile);
        }

        public static bool ConsumeOpenEditorRequest()
        {
            bool open = OpenEditorOnLoad;
            OpenEditorOnLoad = false;
            return open;
        }

        internal static void Reset()
        {
            ViewedUserId = null;
            OpenEditorOnLoad = false;
        }
    }
}
