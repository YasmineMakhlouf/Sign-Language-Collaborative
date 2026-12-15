using System;
using SawtakBeidak.Localization;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace SawtakBeidak.Push
{
    public static class AndroidNotificationSupport
    {
        private const string JavaClass = "com.sawtakbeidak.push.SawtPushSupport";
        private const string PostNotifications = "android.permission.POST_NOTIFICATIONS";

        private static readonly (string id, string name, string description, bool high)[] Channels =
        {
            ("messages", "Messages", "New messages and replies.", true),
            ("social", "Friends", "New followers and new friends.", true),
            ("achievements", "Achievements", "Badges you unlock and bonus XP.", false),
            ("reminders", "Learning reminders", "A nudge in the evening if you haven't practiced.", false),
            ("general", "General", "Other news from the app.", false),
        };

        public static bool IsSupported =>
#if UNITY_ANDROID && !UNITY_EDITOR
            true;
#else
            false;
#endif

        public static bool NeedsRuntimePermission => IsSupported && SdkLevel >= 33;

        public static bool PermissionGranted
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if (SdkLevel >= 33 && !Permission.HasUserAuthorizedPermission(PostNotifications)) return false;
                return CallJava(() =>
                {
                    using (var support = new AndroidJavaClass(JavaClass))
                    using (var context = AppContext())
                        return support.CallStatic<bool>("areNotificationsEnabled", context);
                }, true);
#else
                return true;
#endif
            }
        }

        public static void RequestPermission(Action<bool> done)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!NeedsRuntimePermission || Permission.HasUserAuthorizedPermission(PostNotifications))
            {
                done?.Invoke(PermissionGranted);
                return;
            }
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ => done?.Invoke(true);
            callbacks.PermissionDenied += _ => done?.Invoke(false);
            Permission.RequestUserPermission(PostNotifications, callbacks);
#else
            done?.Invoke(true);
#endif
        }

        public static void OpenSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            CallJava(() =>
            {
                using (var support = new AndroidJavaClass(JavaClass))
                using (var activity = CurrentActivity())
                    support.CallStatic("openNotificationSettings", activity);
                return true;
            }, false);
#endif
        }

        public static void EnsureChannels()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            CallJava(() =>
            {
                using (var support = new AndroidJavaClass(JavaClass))
                using (var context = AppContext())
                    foreach (var (id, name, description, high) in Channels)
                        support.CallStatic("ensureChannel", context, id, Loc.T(name), Loc.T(description), high);
                return true;
            }, false);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static int SdkLevel
        {
            get
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                    return version.GetStatic<int>("SDK_INT");
            }
        }

        private static AndroidJavaObject CurrentActivity()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                return player.GetStatic<AndroidJavaObject>("currentActivity");
        }

        private static AndroidJavaObject AppContext()
        {
            using (var activity = CurrentActivity())
                return activity.Call<AndroidJavaObject>("getApplicationContext");
        }

        private static T CallJava<T>(Func<T> call, T fallback)
        {
            try { return call(); }
            catch (Exception e)
            {
                Debug.LogWarning("[Push] Android notification call failed: " + e.GetType().Name);
                return fallback;
            }
        }
#else
        private static int SdkLevel => 0;
#endif
    }
}
