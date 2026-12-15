using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace SawtakBeidak.Supabase.Storage
{
    /// <summary>Key/value storage for secrets such as the auth session (refresh token).</summary>
    public interface ISecureStorage
    {
        bool IsHardwareBacked { get; }
        void Set(string key, string value);
        string Get(string key);
        void Remove(string key);
    }

    public static class SecureStorage
    {
        public static ISecureStorage CreateDefault()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidKeystoreStorage();
#elif UNITY_IOS && !UNITY_EDITOR
            return new IOSKeychainStorage();
#elif UNITY_EDITOR || UNITY_STANDALONE
            return new DevelopmentFileStorage();
#else
            return new MemoryOnlyStorage();
#endif
        }
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    /// <summary>
    /// AES-GCM encryption with a non-exportable key in the Android Keystore; ciphertext in private SharedPreferences.
    /// Native side: Assets/Plugins/Android/SawtakSecureStorage.java.
    /// </summary>
    internal sealed class AndroidKeystoreStorage : ISecureStorage
    {
        private const string JavaClass = "com.sawtakbeidak.security.SawtakSecureStorage";

        public bool IsHardwareBacked => true;

        public void Set(string key, string value)
        {
            using (var context = GetContext())
            using (var storage = new AndroidJavaClass(JavaClass))
            {
                if (!storage.CallStatic<bool>("set", context, key, value))
                    throw new InvalidOperationException("Android Keystore write failed (see logcat tag SawtakSecureStorage).");
            }
        }

        public string Get(string key)
        {
            using (var context = GetContext())
            using (var storage = new AndroidJavaClass(JavaClass))
                return storage.CallStatic<string>("get", context, key);
        }

        public void Remove(string key)
        {
            using (var context = GetContext())
            using (var storage = new AndroidJavaClass(JavaClass))
                storage.CallStatic("remove", context, key);
        }

        private static AndroidJavaObject GetContext()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                return activity.Call<AndroidJavaObject>("getApplicationContext");
        }
    }
#endif

#if UNITY_IOS && !UNITY_EDITOR
    /// <summary>
    /// iOS Keychain (kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly: not synced, not in backups to other devices).
    /// Native side: Assets/Plugins/iOS/SawtakSecureStorage.mm.
    /// </summary>
    internal sealed class IOSKeychainStorage : ISecureStorage
    {
        [DllImport("__Internal")]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool SawtakSecureStorage_Set(string key, string value);

        [DllImport("__Internal")]
        private static extern string SawtakSecureStorage_Get(string key);

        [DllImport("__Internal")]
        private static extern void SawtakSecureStorage_Remove(string key);

        public bool IsHardwareBacked => true;

        public void Set(string key, string value)
        {
            if (!SawtakSecureStorage_Set(key, value))
                throw new InvalidOperationException("iOS Keychain write failed.");
        }

        public string Get(string key) => SawtakSecureStorage_Get(key);
        public void Remove(string key) => SawtakSecureStorage_Remove(key);
    }
#endif

    internal sealed class DevelopmentFileStorage : ISecureStorage
    {
        public bool IsHardwareBacked => false;

        private static string Folder => Path.Combine(Application.persistentDataPath, "secure-dev");

        public static void DeleteAll()
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }

        public void Set(string key, string value)
        {
            Directory.CreateDirectory(Folder);
            using (var aes = CreateAes())
            {
                aes.GenerateIV();
                byte[] plain = Encoding.UTF8.GetBytes(value);
                byte[] cipher;
                using (var encryptor = aes.CreateEncryptor())
                    cipher = encryptor.TransformFinalBlock(plain, 0, plain.Length);

                var output = new byte[aes.IV.Length + cipher.Length];
                Buffer.BlockCopy(aes.IV, 0, output, 0, aes.IV.Length);
                Buffer.BlockCopy(cipher, 0, output, aes.IV.Length, cipher.Length);
                File.WriteAllBytes(PathFor(key), output);
            }
        }

        public string Get(string key)
        {
            string path = PathFor(key);
            if (!File.Exists(path)) return null;
            try
            {
                byte[] data = File.ReadAllBytes(path);
                using (var aes = CreateAes())
                {
                    var iv = new byte[16];
                    Buffer.BlockCopy(data, 0, iv, 0, iv.Length);
                    aes.IV = iv;
                    using (var decryptor = aes.CreateDecryptor())
                        return Encoding.UTF8.GetString(decryptor.TransformFinalBlock(data, iv.Length, data.Length - iv.Length));
                }
            }
            catch (CryptographicException)
            {
                File.Delete(path);
                return null;
            }
        }

        public void Remove(string key)
        {
            string path = PathFor(key);
            if (File.Exists(path)) File.Delete(path);
        }

        private static string PathFor(string key)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                return Path.Combine(Folder, BitConverter.ToString(hash, 0, 12).Replace("-", "") + ".bin");
            }
        }

        private static Aes CreateAes()
        {
            var aes = Aes.Create();
            using (var sha = SHA256.Create())
                aes.Key = sha.ComputeHash(Encoding.UTF8.GetBytes(
                    "SawtakBeidak.dev|" + SystemInfo.deviceUniqueIdentifier + "|" + Application.identifier));
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            return aes;
        }
    }

    public static class EditorStorageTools
    {
        public static void DeleteDevelopmentStorage() => DevelopmentFileStorage.DeleteAll();
    }

    internal sealed class MemoryOnlyStorage : ISecureStorage
    {
        private readonly System.Collections.Generic.Dictionary<string, string> values =
            new System.Collections.Generic.Dictionary<string, string>();

        public bool IsHardwareBacked => false;
        public void Set(string key, string value) => values[key] = value;
        public string Get(string key) => values.TryGetValue(key, out var v) ? v : null;
        public void Remove(string key) => values.Remove(key);
    }
}
