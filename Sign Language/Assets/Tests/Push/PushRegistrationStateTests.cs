using System;
using NUnit.Framework;

namespace SawtakBeidak.Push.Tests
{
    public class PushRegistrationStateTests
    {
        private const long Now = 1_800_000_000;

        [Test]
        public void SameDeviceStateIsNotRegisteredTwice()
        {
            string fingerprint = PushRegistrationState.Fingerprint("user-1", "token-1", "ar", "1.0");
            Assert.IsFalse(PushRegistrationState.NeedsRegistration(fingerprint, Now - 60, fingerprint, Now));
        }

        [Test]
        public void TokenRotationUserSwitchAndLanguageChangeRegisterAgain()
        {
            string original = PushRegistrationState.Fingerprint("user-1", "token-1", "ar", "1.0");
            foreach (string changed in new[]
                     {
                         PushRegistrationState.Fingerprint("user-1", "token-2", "ar", "1.0"),
                         PushRegistrationState.Fingerprint("user-2", "token-1", "ar", "1.0"),
                         PushRegistrationState.Fingerprint("user-1", "token-1", "en", "1.0"),
                         PushRegistrationState.Fingerprint("user-1", "token-1", "ar", "1.1"),
                     })
            {
                Assert.AreNotEqual(original, changed);
                Assert.IsTrue(PushRegistrationState.NeedsRegistration(original, Now - 60, changed, Now));
            }
        }

        [Test]
        public void RegistrationIsRefreshedDaily()
        {
            string fingerprint = PushRegistrationState.Fingerprint("user-1", "token-1", "en", "1.0");
            long day = (long)PushRegistrationState.RefreshInterval.TotalSeconds;
            Assert.IsFalse(PushRegistrationState.NeedsRegistration(fingerprint, Now - day + 1, fingerprint, Now));
            Assert.IsTrue(PushRegistrationState.NeedsRegistration(fingerprint, Now - day, fingerprint, Now));
            Assert.IsTrue(PushRegistrationState.NeedsRegistration(fingerprint, Now + 3600, fingerprint, Now));
        }

        [Test]
        public void FingerprintNeverContainsTheToken()
        {
            string token = "fcm-token-abcdefghijklmnopqrstuvwxyz";
            string fingerprint = PushRegistrationState.Fingerprint("user-1", token, "en", "1.0");
            Assert.AreEqual(64, fingerprint.Length);
            StringAssert.DoesNotContain(token, fingerprint);
        }

        [Test]
        public void NothingToRegisterWithoutAFingerprint()
        {
            Assert.IsFalse(PushRegistrationState.NeedsRegistration("", 0, "", Now));
        }

        [Test]
        public void InstallationIdsAreRandomUuidsAcceptedByTheServer()
        {
            string a = PushRegistrationState.NewInstallationId();
            string b = PushRegistrationState.NewInstallationId();
            Assert.AreNotEqual(a, b);
            Assert.IsTrue(PushRegistrationState.IsValidInstallationId(a));
            StringAssert.IsMatch("^[A-Za-z0-9-]{16,64}$", a);
            Assert.IsFalse(PushRegistrationState.IsValidInstallationId("android-id-12345"));
            Assert.IsFalse(PushRegistrationState.IsValidInstallationId(null));
        }

        [Test]
        public void RetryDelayGrowsAndIsCapped()
        {
            Assert.AreEqual(TimeSpan.FromSeconds(30), PushRegistrationState.RetryDelay(1));
            Assert.AreEqual(TimeSpan.FromSeconds(60), PushRegistrationState.RetryDelay(2));
            Assert.AreEqual(TimeSpan.FromSeconds(600), PushRegistrationState.RetryDelay(20));
        }
    }
}
