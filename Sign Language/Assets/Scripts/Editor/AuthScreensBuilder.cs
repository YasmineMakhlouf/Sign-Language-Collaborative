using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SawtakBeidak.UI;
using SawtakBeidak.UI.Screens;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SawtakBeidak.EditorTools
{
    public static class AuthScreensBuilder
    {
        private const string ScenesFolder = "Assets/Scenes";
        private const string SplashScenePath = ScenesFolder + "/MainMenu.unity";
        private const string WelcomeScenePath = ScenesFolder + "/Welcome.unity";
        private const string LoginScenePath = ScenesFolder + "/Login.unity";
        private const string SignUpScenePath = ScenesFolder + "/SignUp.unity";
        private const string ForgotPasswordScenePath = ScenesFolder + "/ForgotPassword.unity";

        private const string SpritesFolder = "Assets/UI/Sprites";
        private const string LogoPath = "Assets/Scripts/Logo/SignLanguageLogo.png";
        private const string HeadingFontPath = "Assets/Fonts/Fredoka-VariableFont_wdth,wght SDF.asset";
        private const string TitleFontPath = "Assets/Fonts/Comfortaa-VariableFont_wght SDF.asset";
        private const string BodyFontPath = "Assets/Fonts/Almarai-Regular SDF.asset";
        private const string BodyBoldFontPath = "Assets/Fonts/Almarai-Bold SDF.asset";

        private static readonly Vector2 ReferenceResolution = new Vector2(1080, 1920);
        private const float SidePadding = 80f;
        private const float ButtonHeight = 168f;
        private const float ButtonDepth = 14f;
        private const float InputHeight = 136f;
        private const int UILayer = 5;

        private static TMP_FontAsset headingFont, titleFont, bodyFont, bodyBoldFont;
        private static Sprite logoSprite, roundedSprite, circleSprite, glowSprite, chevronSprite;

        private const string DialogTitle = "Idak Sawtak";

        private static readonly string[] OrderedScenePaths =
            { SplashScenePath, WelcomeScenePath, LoginScenePath, SignUpScenePath, ForgotPasswordScenePath };

        [MenuItem("Idak Sawtak/Build Auth Screens", priority = 0)]
        public static void BuildMissing() => Build(overwriteExisting: false);

        [MenuItem("Idak Sawtak/Rebuild All Auth Screens (Overwrite)", priority = 1)]
        public static void RebuildAll()
        {
            if (!EditorUtility.DisplayDialog(DialogTitle,
                    "This regenerates the Welcome, Login and SignUp scenes.\n\n" +
                    "Any manual edits in those three scenes will be lost. Continue?", "Rebuild", "Cancel"))
                return;
            Build(overwriteExisting: true);
        }

        [MenuItem("Idak Sawtak/Auth/Add Forgot Password Screen (keeps your edits)", priority = 2)]
        public static void AddForgotPasswordScreen() => BuildForgotPassword(overwrite: false);

        [MenuItem("Idak Sawtak/Auth/Rebuild Forgot Password Screen (Overwrite)", priority = 3)]
        public static void RebuildForgotPasswordScreen()
        {
            if (!EditorUtility.DisplayDialog(DialogTitle,
                    "This regenerates the ForgotPassword scene.\n\nAny manual edits in it will be lost. Continue?", "Rebuild", "Cancel"))
                return;
            BuildForgotPassword(overwrite: true);
        }

        private static void BuildForgotPassword(bool overwrite)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(DialogTitle, "Exit Play mode first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!LoadAssets()) return;

            bool exists = File.Exists(ForgotPasswordScenePath);
            if (!exists || overwrite)
            {
                try { BuildForgotPasswordScene(); }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    EditorUtility.DisplayDialog(DialogTitle, "Couldn't build the Forgot Password screen.\n\n" + e.Message, "OK");
                    return;
                }
            }
            UpdateBuildSettings();
            EditorSceneManager.OpenScene(ForgotPasswordScenePath, OpenSceneMode.Single);
            EditorUtility.DisplayDialog(DialogTitle,
                (exists && !overwrite ? "ForgotPassword.unity already exists, so it was kept as you edited it." : "Created Assets/Scenes/ForgotPassword.unity.") +
                "\n\nIt is registered in Build Settings. Open Login and tap 'Forgot password?' in Play mode to test it.", "OK");
        }

        [MenuItem("Idak Sawtak/Register Scenes in Build Settings", priority = 20)]
        public static void RegisterScenesMenu()
        {
            var missing = OrderedScenePaths.Where(p => !File.Exists(p)).ToList();
            UpdateBuildSettings();
            string list = string.Join("\n", EditorBuildSettings.scenes.Select((s, i) => $"{i}. {s.path}"));
            EditorUtility.DisplayDialog(DialogTitle,
                missing.Count == 0
                    ? "Scene list updated:\n\n" + list
                    : "These scenes don't exist yet, so they were skipped:\n" + string.Join("\n", missing) +
                      "\n\nRun 'Build Auth Screens' to create them.\n\nCurrent list:\n" + list,
                "OK");
        }

        private static void Build(bool overwriteExisting)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(DialogTitle, "Exit Play mode first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!LoadAssets()) return;

            var steps = new (string label, string path, Action build)[]
            {
                ("Welcome", WelcomeScenePath, new Action(BuildWelcomeScene)),
                ("Login", LoginScenePath, new Action(BuildLoginScene)),
                ("Sign Up", SignUpScenePath, new Action(BuildSignUpScene)),
                ("Forgot Password", ForgotPasswordScenePath, new Action(BuildForgotPasswordScene)),
            };

            var built = new List<string>();
            var skipped = new List<string>();
            string currentStep = null;

            try
            {
                for (int i = 0; i < steps.Length; i++)
                {
                    var step = steps[i];
                    if (!overwriteExisting && File.Exists(step.path))
                    {
                        skipped.Add(step.label);
                        continue;
                    }
                    currentStep = $"Building {step.label} screen";
                    EditorUtility.DisplayProgressBar(DialogTitle, currentStep + "…", (i + 1) / (steps.Length + 2f));
                    step.build();
                    built.Add(step.label);
                }

                currentStep = "Connecting splash screen";
                EditorUtility.DisplayProgressBar(DialogTitle, currentStep + "…", 0.9f);
                AddSplashController();

                currentStep = "Registering scenes in Build Settings";
                UpdateBuildSettings();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.ClearProgressBar();
                EditorUtility.DisplayDialog(DialogTitle,
                    $"Failed while: {currentStep}.\n\n{e.GetType().Name}: {e.Message}\n\n" +
                    "See the Console for details. Scenes already saved were kept.", "OK");
                return;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);

            string summary =
                (built.Count > 0 ? "Created: " + string.Join(", ", built) + "\n" : "") +
                (skipped.Count > 0 ? "Kept existing: " + string.Join(", ", skipped) + "\n" : "") +
                "\nScene list:\n" + string.Join("\n", EditorBuildSettings.scenes.Select((s, i) => $"{i}. {s.path}")) +
                "\n\nPress Play in MainMenu to test the flow.";
            EditorUtility.DisplayDialog(DialogTitle, "Done!\n\n" + summary, "OK");
        }

        private static bool LoadAssets()
        {
            headingFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(HeadingFontPath);
            titleFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TitleFontPath);
            bodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
            bodyBoldFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyBoldFontPath);
            logoSprite = AssetDatabase.LoadAssetAtPath<Sprite>(LogoPath);

            var missing = new List<string>();
            if (headingFont == null) missing.Add(HeadingFontPath);
            if (titleFont == null) missing.Add(TitleFontPath);
            if (bodyFont == null) missing.Add(BodyFontPath);
            if (bodyBoldFont == null) missing.Add(BodyBoldFontPath);
            if (logoSprite == null) missing.Add(LogoPath);
            if (missing.Count > 0)
            {
                EditorUtility.DisplayDialog("Build Auth Screens", "Missing assets:\n" + string.Join("\n", missing), "OK");
                return false;
            }

            EnsureFolder(SpritesFolder);
            roundedSprite = EnsureSprite("RoundedRect", 128, new Vector4(48, 48, 48, 48), RoundedRectAlpha);
            circleSprite = EnsureSprite("Circle", 256, Vector4.zero, CircleAlpha);
            glowSprite = EnsureSprite("SoftGlow", 256, Vector4.zero, GlowAlpha);
            chevronSprite = EnsureSprite("ChevronLeft", 128, Vector4.zero, ChevronAlpha);
            return roundedSprite && circleSprite && glowSprite && chevronSprite;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static Sprite EnsureSprite(string name, int size, Vector4 border, Func<float, float, int, float> alpha)
        {
            string path = $"{SpritesFolder}/{name}.png";
            if (!File.Exists(path))
            {
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float a = Mathf.Clamp01(alpha(x + 0.5f, y + 0.5f, size));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255));
                }

                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.SetPixels32(pixels);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100;
                importer.spriteBorder = border;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static float RoundedRectAlpha(float x, float y, int size)
        {
            const float radius = 48f;
            float half = size * 0.5f;
            float qx = Mathf.Abs(x - half) - (half - radius);
            float qy = Mathf.Abs(y - half) - (half - radius);
            float outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude;
            float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0) - radius;
            return 0.5f - d;
        }

        private static float CircleAlpha(float x, float y, int size)
        {
            float half = size * 0.5f;
            return 0.5f - (new Vector2(x - half, y - half).magnitude - (half - 1f));
        }

        private static float GlowAlpha(float x, float y, int size)
        {
            float half = size * 0.5f;
            float t = Mathf.Clamp01(new Vector2(x - half, y - half).magnitude / half);
            float a = 1f - Mathf.SmoothStep(0f, 1f, t);
            return a * a;
        }

        private static float ChevronAlpha(float x, float y, int size)
        {
            var p = new Vector2(x, y);
            var top = new Vector2(80, 106);
            var tip = new Vector2(40, 64);
            var bottom = new Vector2(80, 22);
            float d = Mathf.Min(DistanceToSegment(p, top, tip), DistanceToSegment(p, tip, bottom));
            return 0.5f - (d - 9f);
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        private static void BuildWelcomeScene()
        {
            var scene = CreateScene(out var canvas, out var column);

            var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset((int)SidePadding, (int)SidePadding, 120, 110);
            layout.childAlignment = TextAnchor.UpperCenter;
            ConfigureLayout(layout, spacing: 0);

            AddSpacer(column, flexible: 1f);

            var hero = CreateUI("Hero", column);
            ConfigureLayout(hero.AddComponent<VerticalLayoutGroup>(), spacing: 28);
            hero.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.UpperCenter;

            CreateLogoBadge(hero.transform, 420f);

            var appName = CreateText("AppName", hero.transform, "Idak Sawtak", titleFont, 96, UITheme.TextPrimary,
                TextAlignmentOptions.Center, FontStyles.Bold);
            appName.characterSpacing = 2;

            AddSpacer(hero.transform, height: 12);

            CreateText("Headline", hero.transform, "Your voice is in your hands!", headingFont, 66,
                UITheme.Accent, TextAlignmentOptions.Center, FontStyles.Bold);

            var description = CreateText("Description", hero.transform,
                "Learn Lebanese Sign Language with bite-sized lessons, playful practice, and progress you can see.",
                bodyFont, 42, UITheme.TextSecondary, TextAlignmentOptions.Center);
            description.lineSpacing = 18;

            AddSpacer(column, flexible: 1.4f);

            var actions = CreateUI("Actions", column);
            ConfigureLayout(actions.AddComponent<VerticalLayoutGroup>(), spacing: 36);

            var getStarted = CreatePressableButton(actions.transform, "GetStartedButton", "Get Started",
                UITheme.Primary, UITheme.PrimaryShadow, UITheme.TextPrimary);
            var haveAccount = CreatePressableButton(actions.transform, "HaveAccountButton", "I Already Have an Account",
                UITheme.SecondaryFace, UITheme.SecondaryShadow, UITheme.AccentSoft, UITheme.SurfaceBorder);

            var controller = canvas.gameObject.AddComponent<WelcomeScreenController>();
            Wire(controller,
                ("getStartedButton", getStarted),
                ("haveAccountButton", haveAccount));

            EditorSceneManager.SaveScene(scene, WelcomeScenePath);
        }

        private static void BuildLoginScene()
        {
            var scene = CreateScene(out var canvas, out var column);
            var content = CreateAuthLayout(column, out var backButton);

            CreateHeading(content, "Welcome back!", "Log in to continue your signing journey.");

            var email = CreateFormField(content, "Email", "Email", "you@example.com",
                TMP_InputField.ContentType.EmailAddress, 254, out _);
            var password = CreateFormField(content, "Password", "Password", "Enter your password",
                TMP_InputField.ContentType.Password, 72, out var showPassword);

            var forgot = CreateLinkButton(content, "ForgotPasswordButton", "Forgot password?",
                TextAlignmentOptions.MidlineRight);

            var status = CreateStatusLabel(content);
            var login = CreatePressableButton(content, "LoginButton", "Log In",
                UITheme.Primary, UITheme.PrimaryShadow, UITheme.TextPrimary);
            var goToSignUp = CreateFooterLink(content, "Don't have an account?", "Sign Up");

            var controller = canvas.gameObject.AddComponent<LoginScreenController>();
            Wire(controller,
                ("backButton", backButton),
                ("statusLabel", status),
                ("emailField", email),
                ("passwordField", password),
                ("loginButton", login),
                ("forgotPasswordButton", forgot),
                ("goToSignUpButton", goToSignUp),
                ("showPasswordButton", showPassword));

            EditorSceneManager.SaveScene(scene, LoginScenePath);
        }

        internal static bool BuildUsernameSetupScene(string scenePath)
        {
            if (!LoadAssets()) return false;
            var scene = CreateScene(out var canvas, out var column);
            var content = CreateAuthLayout(column, out var backButton);
            backButton.gameObject.SetActive(false);

            CreateHeading(content, "Choose your username",
                "Friends find you and chat with you by your username. Pick one that's unique to you.");

            var username = CreateFormField(content, "Username", "Username", "e.g. Sima_Signs",
                TMP_InputField.ContentType.Standard, 20, out _);

            var status = CreateStatusLabel(content);
            status.gameObject.SetActive(true);

            var continueButton = CreatePressableButton(content, "ContinueButton", "Continue",
                UITheme.Primary, UITheme.PrimaryShadow, UITheme.TextPrimary);

            var spinnerRow = CreateUI("BusyIndicator", content);
            SetLayoutSize(spinnerRow, height: 72);
            var spinner = CreateUI("Spinner", spinnerRow.transform);
            Centered(spinner, 64);
            var style = AppUiStyle.Load();
            AddImage(spinner, style != null && style.spinnerArc != null ? style.spinnerArc : circleSprite, UITheme.AccentSoft).raycastTarget = false;
            spinner.AddComponent<SawtakBeidak.Profile.UI.Spinner>();
            spinnerRow.SetActive(false);

            var logout = CreateLinkButton(content, "LogOutButton", "Log out", TextAlignmentOptions.Center);
            logout.gameObject.AddComponent<LogoutButton>();

            var controller = canvas.gameObject.AddComponent<UsernameSetupController>();
            Wire(controller,
                ("usernameField", username),
                ("statusLabel", status),
                ("continueButton", continueButton),
                ("busyIndicator", spinnerRow));

            return EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static void BuildSignUpScene()
        {
            var scene = CreateScene(out var canvas, out var column);
            var content = CreateAuthLayout(column, out var backButton);

            CreateHeading(content, "Create your account", "Join Idak Sawtak and start signing today!");

            var name = CreateFormField(content, "Name", "Name", "Your name",
                TMP_InputField.ContentType.Name, 50, out _);
            var email = CreateFormField(content, "Email", "Email", "you@example.com",
                TMP_InputField.ContentType.EmailAddress, 254, out _);
            var password = CreateFormField(content, "Password", "Password", "At least 8 characters",
                TMP_InputField.ContentType.Password, 72, out var showPassword);
            var confirm = CreateFormField(content, "ConfirmPassword", "Confirm Password", "Re-enter your password",
                TMP_InputField.ContentType.Password, 72, out var showConfirm);

            var status = CreateStatusLabel(content);
            AddSpacer(content, height: 8);
            var create = CreatePressableButton(content, "CreateAccountButton", "Create Account",
                UITheme.Primary, UITheme.PrimaryShadow, UITheme.TextPrimary);
            var goToLogin = CreateFooterLink(content, "Already have an account?", "Log In");

            var controller = canvas.gameObject.AddComponent<SignUpScreenController>();
            Wire(controller,
                ("backButton", backButton),
                ("statusLabel", status),
                ("nameField", name),
                ("emailField", email),
                ("passwordField", password),
                ("confirmPasswordField", confirm),
                ("createAccountButton", create),
                ("goToLoginButton", goToLogin),
                ("showPasswordButton", showPassword),
                ("showConfirmPasswordButton", showConfirm));

            EditorSceneManager.SaveScene(scene, SignUpScenePath);
        }

        private static void BuildForgotPasswordScene()
        {
            var scene = CreateScene(out var canvas, out var column);
            var content = CreateAuthLayout(column, out var backButton);
            var scroll = content.GetComponentInParent<ScrollRect>();

            var emailStep = CreateStep(content, "EmailStep");
            CreateHeading(emailStep, "Forgot your password?",
                "Enter the email you signed up with. We'll send you a 6-digit code to reset your password.");
            var email = CreateFormField(emailStep, "Email", "Email", "you@example.com",
                TMP_InputField.ContentType.EmailAddress, 254, out _);
            AddSpacer(emailStep, height: 8);
            var sendCode = CreatePressableButton(emailStep, "SendCodeButton", "Send Code",
                UITheme.Primary, UITheme.PrimaryShadow, UITheme.TextPrimary);
            var backToLogin = CreateFooterLink(emailStep, "Remembered it?", "Back to Login");

            var codeStep = CreateStep(content, "CodeStep");
            CreateHeading(codeStep, "Enter your code", "Check your email for the reset code.");
            var codeSent = CreateText("CodeSentMessage", codeStep, "Enter the 6-digit code we sent to\n<b><color=#FFFFFF>you@example.com</color></b>",
                bodyFont, 40, UITheme.TextSecondary, TextAlignmentOptions.Left);
            codeSent.lineSpacing = 10;
            var code = CreateFormField(codeStep, "Code", "6-digit code", "000000",
                TMP_InputField.ContentType.Standard, 32, out _);
            StyleCodeField(code);
            var verify = CreatePressableButton(codeStep, "VerifyCodeButton", "Verify Code",
                UITheme.Primary, UITheme.PrimaryShadow, UITheme.TextPrimary);
            var resend = CreatePressableButton(codeStep, "ResendCodeButton", "Resend code",
                UITheme.SecondaryFace, UITheme.SecondaryShadow, UITheme.AccentSoft, UITheme.SurfaceBorder);
            var resendLabel = resend.transform.Find("Face/Label").GetComponent<TMP_Text>();
            var codeHint = CreateText("CodeHint", codeStep,
                "You can paste the whole code. Didn't get it? Check your spam folder, or resend when the timer ends.",
                bodyFont, 34, UITheme.Placeholder, TextAlignmentOptions.Center);
            codeHint.lineSpacing = 8;
            var changeEmail = CreateLinkButton(codeStep, "ChangeEmailButton", "Use a different email", TextAlignmentOptions.Center);

            var passwordStep = CreateStep(content, "PasswordStep");
            CreateHeading(passwordStep, "Create a new password", "Your code was verified. Choose a new password for your account.");
            var newPassword = CreateFormField(passwordStep, "NewPassword", "New Password", "At least 8 characters",
                TMP_InputField.ContentType.Password, 72, out var showNew);
            CreateText("PasswordRules", passwordStep,
                "Use at least 8 characters, with at least one letter and one number.",
                bodyFont, 34, UITheme.TextSecondary, TextAlignmentOptions.Left);
            var confirm = CreateFormField(passwordStep, "ConfirmPassword", "Confirm Password", "Re-enter your new password",
                TMP_InputField.ContentType.Password, 72, out var showConfirm);
            AddSpacer(passwordStep, height: 8);
            var save = CreatePressableButton(passwordStep, "SavePasswordButton", "Save New Password",
                UITheme.Primary, UITheme.PrimaryShadow, UITheme.TextPrimary);

            var doneStep = CreateStep(content, "DoneStep");
            AddSpacer(doneStep, height: 40);
            CreateSuccessBadge(doneStep);
            CreateText("Title", doneStep, "Password changed!", headingFont, 78, UITheme.TextPrimary,
                TextAlignmentOptions.Center, FontStyles.Bold);
            var doneBody = CreateText("Message", doneStep,
                "Your password was reset and you were signed out on all devices. Log in with your new password.",
                bodyFont, 40, UITheme.TextSecondary, TextAlignmentOptions.Center);
            doneBody.lineSpacing = 10;
            AddSpacer(doneStep, height: 20);
            var goToLogin = CreatePressableButton(doneStep, "GoToLoginButton", "Back to Login",
                UITheme.Primary, UITheme.PrimaryShadow, UITheme.TextPrimary);

            var spinnerRow = CreateUI("BusyIndicator", content);
            SetLayoutSize(spinnerRow, height: 72);
            var spinner = CreateUI("Spinner", spinnerRow.transform);
            Centered(spinner, 64);
            var style = AppUiStyle.Load();
            AddImage(spinner, style != null && style.spinnerArc != null ? style.spinnerArc : circleSprite, UITheme.AccentSoft).raycastTarget = false;
            spinner.SetActive(false);

            var status = CreateStatusLabel(content);

            codeStep.gameObject.SetActive(false);
            passwordStep.gameObject.SetActive(false);
            doneStep.gameObject.SetActive(false);

            var controller = canvas.gameObject.AddComponent<ForgotPasswordScreenController>();
            Wire(controller,
                ("backButton", backButton),
                ("statusLabel", status),
                ("emailStep", emailStep.gameObject),
                ("codeStep", codeStep.gameObject),
                ("passwordStep", passwordStep.gameObject),
                ("doneStep", doneStep.gameObject),
                ("busySpinner", spinner.transform),
                ("scroll", scroll),
                ("emailField", email),
                ("sendCodeButton", sendCode),
                ("backToLoginButton", backToLogin),
                ("codeSentLabel", codeSent),
                ("codeField", code),
                ("verifyButton", verify),
                ("resendButton", resend),
                ("resendLabel", resendLabel),
                ("changeEmailButton", changeEmail),
                ("newPasswordField", newPassword),
                ("confirmPasswordField", confirm),
                ("showNewPasswordButton", showNew),
                ("showConfirmPasswordButton", showConfirm),
                ("savePasswordButton", save),
                ("goToLoginButton", goToLogin));

            EditorSceneManager.SaveScene(scene, ForgotPasswordScenePath);
        }

        private static Transform CreateStep(Transform parent, string name)
        {
            var step = CreateUI(name, parent);
            ConfigureLayout(step.AddComponent<VerticalLayoutGroup>(), spacing: 30);
            return step.transform;
        }

        private static void StyleCodeField(FormField field)
        {
            var input = field.GetComponentInChildren<TMP_InputField>(true);
            var so = new SerializedObject(input);
            so.FindProperty("m_KeyboardType").intValue = (int)TouchScreenKeyboardType.NumberPad;
            so.FindProperty("m_CharacterValidation").intValue = (int)TMP_InputField.CharacterValidation.None;
            so.FindProperty("m_GlobalFontAsset").objectReferenceValue = headingFont;
            so.FindProperty("m_GlobalPointSize").floatValue = 60;
            so.ApplyModifiedPropertiesWithoutUndo();

            var text = input.textComponent;
            text.font = headingFont;
            text.fontSize = 60;
            text.fontStyle = FontStyles.Bold;
            text.characterSpacing = 30;
            text.alignment = TextAlignmentOptions.Center;
            var placeholder = (TMP_Text)input.placeholder;
            placeholder.font = headingFont;
            placeholder.fontSize = 60;
            placeholder.characterSpacing = 30;
            placeholder.alignment = TextAlignmentOptions.Center;
        }

        private static void CreateSuccessBadge(Transform parent)
        {
            var holder = CreateUI("SuccessBadge", parent);
            SetLayoutSize(holder, height: 220);
            var glow = CreateUI("Glow", holder.transform);
            Centered(glow, 360);
            AddImage(glow, glowSprite, UITheme.WithAlpha(UITheme.Success, 0.35f)).raycastTarget = false;
            var disk = CreateUI("Disk", holder.transform);
            Centered(disk, 180);
            AddImage(disk, circleSprite, UITheme.Success).raycastTarget = false;

            var check = CreateUI("Check", disk.transform);
            Centered(check, 180);
            CheckBar(check.transform, "Short", new Vector2(-28f, -5f), new Vector2(54f, 20f), -45f);
            CheckBar(check.transform, "Long", new Vector2(12f, 7f), new Vector2(100f, 20f), 45f);
        }

        private static void CheckBar(Transform parent, string name, Vector2 position, Vector2 size, float angle)
        {
            var bar = CreateUI(name, parent);
            var rt = (RectTransform)bar.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            AddSliced(bar, Color.white, 6f).raycastTarget = false;
        }

        private static void AddSplashController()
        {
            var scene = EditorSceneManager.OpenScene(SplashScenePath, OpenSceneMode.Single);
            if (Object.FindFirstObjectByType<SplashScreenController>() != null) return;

            var go = new GameObject("SplashController", typeof(SplashScreenController));
            SceneManager.MoveGameObjectToScene(go, scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void UpdateBuildSettings()
        {
            var scenes = OrderedScenePaths
                .Where(File.Exists)
                .Select(p => new EditorBuildSettingsScene(p, true))
                .ToList();

            scenes.AddRange(EditorBuildSettings.scenes
                .Where(s => !OrderedScenePaths.Contains(s.path) && File.Exists(s.path)));

            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();

            foreach (var path in OrderedScenePaths.Where(p => !File.Exists(p)))
                Debug.LogWarning($"[AuthScreensBuilder] {path} doesn't exist, so it isn't in the scene list.");
        }

        private static Scene CreateScene(out Canvas canvas, out RectTransform column)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera", typeof(Camera));
            cameraGo.tag = "MainCamera";
            cameraGo.transform.position = new Vector3(0, 0, -10);
            var cam = cameraGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = UITheme.Background;

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            AssignDefaultUIActions(eventSystem.GetComponent<InputSystemUIInputModule>());

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.layer = UILayer;
            canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100;

            var background = CreateUI("Background", canvasGo.transform);
            Stretch(background);
            AddImage(background, null, UITheme.Background).raycastTarget = false;

            CreateDecoration(canvasGo.transform);

            var safeArea = CreateUI("SafeArea", canvasGo.transform);
            Stretch(safeArea);
            safeArea.AddComponent<SafeAreaFitter>();

            var columnGo = CreateUI("Column", safeArea.transform);
            column = (RectTransform)columnGo.transform;
            column.anchorMin = new Vector2(0.5f, 0f);
            column.anchorMax = new Vector2(0.5f, 1f);
            column.pivot = new Vector2(0.5f, 0.5f);
            column.sizeDelta = new Vector2(ReferenceResolution.x, 0);
            column.anchoredPosition = Vector2.zero;

            return scene;
        }

        /// <summary>
        /// Points the UI input module at the Input System package's DefaultInputActions asset on disk
        /// (the same asset MainMenu's EventSystem uses, and what Unity assigns when you add the module in the Inspector).
        /// Don't use InputSystemUIInputModule.AssignDefaultActions() here: it caches an in-memory asset in a static
        /// field, which Unity destroys when the builder switches scenes, so the next scene fails with
        /// "Action ... must be part of an InputActionAsset".
        /// </summary>
        internal static void AssignDefaultUIActions(InputSystemUIInputModule module)
        {
            const string path =
                "Packages/com.unity.inputsystem/InputSystem/Plugins/PlayerInput/DefaultInputActions.inputactions";

            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(path);
            if (asset == null)
                throw new InvalidOperationException($"Input System default actions not found at {path}.");
            if (asset.FindActionMap("UI") == null)
                throw new InvalidOperationException($"Action map 'UI' not found in {path}.");

            var storedReferences = AssetDatabase.LoadAllAssetsAtPath(path).OfType<InputActionReference>().ToList();

            InputActionReference Get(string actionPath)
            {
                var action = asset.FindAction(actionPath, throwIfNotFound: false);
                if (action == null)
                    throw new InvalidOperationException($"Action '{actionPath}' not found in {path}.");

                var stored = storedReferences.FirstOrDefault(r => r.asset == asset && ReferencedActionId(r) == action.id);
                if (stored != null) return stored;

                return InputActionReference.Create(action);
            }

            var point = Get("UI/Point");
            var move = Get("UI/Navigate");
            var submit = Get("UI/Submit");
            var cancel = Get("UI/Cancel");
            var leftClick = Get("UI/Click");
            var middleClick = Get("UI/MiddleClick");
            var rightClick = Get("UI/RightClick");
            var scrollWheel = Get("UI/ScrollWheel");
            var trackedPosition = Get("UI/TrackedDevicePosition");
            var trackedOrientation = Get("UI/TrackedDeviceOrientation");

            // Clear any references the module got on creation (e.g. from its Editor Reset()) before changing the
            // asset: the actionsAsset setter tries to re-resolve existing references, which we don't want.
            // (Not UnassignActions(): it disposes the same stale static cache that AssignDefaultActions() uses.)
            module.point = module.move = module.submit = module.cancel = null;
            module.leftClick = module.middleClick = module.rightClick = module.scrollWheel = null;
            module.trackedDevicePosition = module.trackedDeviceOrientation = null;

            module.actionsAsset = asset;
            module.point = point;
            module.move = move;
            module.submit = submit;
            module.cancel = cancel;
            module.leftClick = leftClick;
            module.middleClick = middleClick;
            module.rightClick = rightClick;
            module.scrollWheel = scrollWheel;
            module.trackedDevicePosition = trackedPosition;
            module.trackedDeviceOrientation = trackedOrientation;
        }

        private static Guid? ReferencedActionId(InputActionReference reference)
        {
            try
            {
                return reference.action?.id;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void CreateDecoration(Transform parent)
        {
            var decor = CreateUI("Decoration", parent);
            Stretch(decor);

            void Blob(string name, Sprite sprite, Color color, Vector2 anchor, Vector2 position, float size)
            {
                var go = CreateUI(name, decor.transform);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = anchor;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = position;
                rt.sizeDelta = new Vector2(size, size);
                AddImage(go, sprite, color).raycastTarget = false;
            }

            Blob("GlowTopRight", glowSprite, UITheme.WithAlpha(UITheme.Primary, 0.35f), new Vector2(1, 1), new Vector2(-80, -160), 1000);
            Blob("GlowBottomLeft", glowSprite, UITheme.WithAlpha(UITheme.Accent, 0.16f), new Vector2(0, 0), new Vector2(60, 260), 900);
            Blob("DotA", circleSprite, UITheme.WithAlpha(UITheme.Accent, 0.55f), new Vector2(0, 1), new Vector2(110, -230), 26);
            Blob("DotB", circleSprite, UITheme.WithAlpha(UITheme.AccentSoft, 0.35f), new Vector2(1, 1), new Vector2(-150, -420), 40);
            Blob("DotC", circleSprite, UITheme.WithAlpha(UITheme.AccentSoft, 0.25f), new Vector2(0, 0.5f), new Vector2(70, 120), 18);
            Blob("DotD", circleSprite, UITheme.WithAlpha(UITheme.Accent, 0.30f), new Vector2(1, 0), new Vector2(-120, 380), 30);
        }

        private static Transform CreateAuthLayout(RectTransform column, out Button backButton)
        {
            var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(0, 0, 24, 0);
            ConfigureLayout(layout, spacing: 0);

            var header = CreateUI("Header", column);
            SetLayoutSize(header, height: 150);

            backButton = CreateBackButton(header.transform);
            var backRt = (RectTransform)backButton.transform;
            backRt.anchorMin = backRt.anchorMax = new Vector2(0, 0.5f);
            backRt.pivot = new Vector2(0, 0.5f);
            backRt.anchoredPosition = new Vector2(SidePadding - 16, 0);

            var logo = CreateUI("SmallLogo", header.transform);
            var logoRt = (RectTransform)logo.transform;
            logoRt.anchorMin = logoRt.anchorMax = new Vector2(0.5f, 0.5f);
            logoRt.sizeDelta = new Vector2(110, 110);
            var logoBg = AddImage(logo, circleSprite, Color.white);
            logoBg.raycastTarget = false;
            var logoImg = CreateUI("Logo", logo.transform);
            Stretch(logoImg, 10, 10, 10, 10);
            var img = AddImage(logoImg, logoSprite, Color.white);
            img.preserveAspect = true;
            img.raycastTarget = false;

            var scroll = CreateUI("Scroll", column);
            SetLayoutSize(scroll, flexibleHeight: 1);
            var scrollRect = scroll.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Elastic;
            scrollRect.scrollSensitivity = 30;

            var viewport = CreateUI("Viewport", scroll.transform);
            Stretch(viewport);
            viewport.AddComponent<RectMask2D>();
            AddImage(viewport, null, new Color(0, 0, 0, 0));

            var content = CreateUI("Content", viewport.transform);
            var contentRt = (RectTransform)content.transform;
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1);
            contentRt.sizeDelta = Vector2.zero;
            var contentLayout = content.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset((int)SidePadding, (int)SidePadding, 40, 120);
            ConfigureLayout(contentLayout, spacing: 30);
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scrollRect.viewport = (RectTransform)viewport.transform;
            scrollRect.content = contentRt;

            return content.transform;
        }

        private static void CreateLogoBadge(Transform parent, float size)
        {
            var holder = CreateUI("LogoBadge", parent);
            SetLayoutSize(holder, height: size + 40);

            var glow = CreateUI("Glow", holder.transform);
            Centered(glow, size * 1.6f);
            AddImage(glow, glowSprite, UITheme.WithAlpha(UITheme.Primary, 0.55f)).raycastTarget = false;

            var disk = CreateUI("Disk", holder.transform);
            Centered(disk, size);
            AddImage(disk, circleSprite, new Color(0.97f, 0.95f, 1f)).raycastTarget = false;

            var logo = CreateUI("Logo", disk.transform);
            Stretch(logo, size * 0.1f, size * 0.1f, size * 0.1f, size * 0.1f);
            var img = AddImage(logo, logoSprite, Color.white);
            img.preserveAspect = true;
            img.raycastTarget = false;
        }

        private static void CreateHeading(Transform parent, string title, string subtitle)
        {
            var group = CreateUI("Heading", parent);
            ConfigureLayout(group.AddComponent<VerticalLayoutGroup>(), spacing: 14);
            CreateText("Title", group.transform, title, headingFont, 78, UITheme.TextPrimary,
                TextAlignmentOptions.Left, FontStyles.Bold);
            CreateText("Subtitle", group.transform, subtitle, bodyFont, 40, UITheme.TextSecondary,
                TextAlignmentOptions.Left);
            AddSpacer(parent, height: 10);
        }

        private static Button CreatePressableButton(Transform parent, string name, string label,
            Color faceColor, Color shadowColor, Color textColor, Color? borderColor = null)
        {
            var root = CreateUI(name, parent);
            SetLayoutSize(root, height: ButtonHeight);
            root.AddComponent<CanvasGroup>();

            var shadow = CreateUI("Shadow", root.transform);
            Stretch(shadow);
            AddSliced(shadow, shadowColor);

            var face = CreateUI("Face", root.transform);
            Stretch(face, 0, ButtonDepth, 0, 0);
            Image faceImage;
            if (borderColor.HasValue)
            {
                faceImage = AddSliced(face, borderColor.Value);
                var fill = CreateUI("Fill", face.transform);
                Stretch(fill, 4, 4, 4, 4);
                AddSliced(fill, faceColor, 1.05f);
            }
            else
            {
                faceImage = AddSliced(face, faceColor);
            }

            var text = CreateText("Label", face.transform, label, headingFont, 54, textColor,
                TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(text.gameObject, 24, 0, 24, 0);
            text.raycastTarget = false;

            var button = root.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = faceImage;

            var pressable = root.AddComponent<PressableButton>();
            Wire(pressable, ("face", face.transform));
            SetFloat(pressable, "pressDepth", ButtonDepth);
            return button;
        }

        private static Button CreateBackButton(Transform parent)
        {
            var root = CreateUI("BackButton", parent);
            ((RectTransform)root.transform).sizeDelta = new Vector2(112, 112);
            var bg = AddImage(root, circleSprite, UITheme.Surface);

            var icon = CreateUI("Icon", root.transform);
            Centered(icon, 56);
            ((RectTransform)icon.transform).anchoredPosition = new Vector2(-3, 0);
            AddImage(icon, chevronSprite, UITheme.TextPrimary).raycastTarget = false;

            var button = root.AddComponent<Button>();
            button.targetGraphic = bg;
            button.colors = TintColors();
            return button;
        }

        private static FormField CreateFormField(Transform parent, string name, string label, string placeholder,
            TMP_InputField.ContentType contentType, int characterLimit, out Button visibilityToggle)
        {
            bool isPassword = contentType == TMP_InputField.ContentType.Password;
            visibilityToggle = null;

            var root = CreateUI(name + "Field", parent);
            ConfigureLayout(root.AddComponent<VerticalLayoutGroup>(), spacing: 12);

            CreateText("Label", root.transform, label, bodyBoldFont, 38, UITheme.TextSecondary, TextAlignmentOptions.Left);

            var box = CreateUI("InputBox", root.transform);
            // Built inactive: TMP_InputField's property setters and OnValidate call UpdateLabel(), which in Edit mode
            // reads the legacy UnityEngine.Input class and throws in this Input-System-only project.
            box.SetActive(false);
            SetLayoutSize(box, height: InputHeight);
            var border = AddSliced(box, UITheme.SurfaceBorder, 1.3f);

            var fill = CreateUI("Fill", box.transform);
            Stretch(fill, 4, 4, 4, 4);
            var fillImage = AddSliced(fill, UITheme.Surface, 1.38f);

            var textArea = CreateUI("Text Area", box.transform);
            Stretch(textArea, 40, 8, isPassword ? 170 : 40, 8);
            textArea.AddComponent<RectMask2D>();

            var placeholderText = CreateText("Placeholder", textArea.transform, placeholder, bodyFont, 44,
                UITheme.Placeholder, TextAlignmentOptions.MidlineLeft);
            Stretch(placeholderText.gameObject);
            placeholderText.textWrappingMode = TextWrappingModes.NoWrap;
            placeholderText.extraPadding = true;
            placeholderText.raycastTarget = false;

            var inputText = CreateText("Text", textArea.transform, string.Empty, bodyFont, 44,
                UITheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            Stretch(inputText.gameObject);
            inputText.textWrappingMode = TextWrappingModes.NoWrap;
            inputText.extraPadding = true;
            inputText.richText = false;
            inputText.raycastTarget = false;

            var input = box.AddComponent<TMP_InputField>();
            ConfigureInputField(input, fillImage, (RectTransform)textArea.transform, inputText, placeholderText,
                contentType, characterLimit);

            if (isPassword)
            {
                var toggle = CreateUI("ShowPasswordToggle", box.transform);
                var toggleRt = (RectTransform)toggle.transform;
                toggleRt.anchorMin = new Vector2(1, 0);
                toggleRt.anchorMax = new Vector2(1, 1);
                toggleRt.pivot = new Vector2(1, 0.5f);
                toggleRt.sizeDelta = new Vector2(160, 0);
                toggleRt.anchoredPosition = new Vector2(-12, 0);

                var toggleLabel = CreateText("Label", toggle.transform, "Show", bodyBoldFont, 36,
                    UITheme.AccentSoft, TextAlignmentOptions.Center);
                Stretch(toggleLabel.gameObject);
                toggleLabel.raycastTarget = true; // Must receive taps, otherwise the input field gets them.

                visibilityToggle = toggle.AddComponent<Button>();
                visibilityToggle.targetGraphic = toggleLabel;
                visibilityToggle.colors = TintColors();

                var visibility = toggle.AddComponent<PasswordVisibilityToggle>();
                Wire(visibility, ("passwordInput", input), ("label", toggleLabel));
            }

            var error = CreateText("Error", root.transform, string.Empty, bodyFont, 34, UITheme.Error,
                TextAlignmentOptions.Left);
            error.raycastTarget = false;
            error.gameObject.SetActive(false);

            var field = root.AddComponent<FormField>();
            Wire(field, ("input", input), ("border", border), ("errorLabel", error));

            box.SetActive(true);
            return field;
        }

        private static void ConfigureInputField(TMP_InputField input, Graphic targetGraphic, RectTransform viewport,
            TMP_Text textComponent, TMP_Text placeholder, TMP_InputField.ContentType contentType, int characterLimit)
        {
            var inputType = TMP_InputField.InputType.Standard;
            var keyboard = TouchScreenKeyboardType.Default;
            var validation = TMP_InputField.CharacterValidation.None;
            switch (contentType)
            {
                case TMP_InputField.ContentType.EmailAddress:
                    keyboard = TouchScreenKeyboardType.EmailAddress;
                    validation = TMP_InputField.CharacterValidation.EmailAddress;
                    break;
                case TMP_InputField.ContentType.Name:
                    validation = TMP_InputField.CharacterValidation.Name;
                    break;
                case TMP_InputField.ContentType.Password:
                    inputType = TMP_InputField.InputType.Password;
                    break;
            }

            var so = new SerializedObject(input);
            void Ref(string name, Object value) => so.FindProperty(name).objectReferenceValue = value;
            void Int(string name, int value) => so.FindProperty(name).intValue = value;

            Int("m_Transition", (int)Selectable.Transition.None);
            Ref("m_TargetGraphic", targetGraphic);
            Ref("m_TextViewport", viewport);
            Ref("m_TextComponent", textComponent);
            Ref("m_Placeholder", placeholder);
            Ref("m_GlobalFontAsset", bodyFont);
            so.FindProperty("m_GlobalPointSize").floatValue = 44;
            so.FindProperty("m_RichText").boolValue = false;
            Int("m_ContentType", (int)contentType);
            Int("m_InputType", (int)inputType);
            Int("m_KeyboardType", (int)keyboard);
            Int("m_CharacterValidation", (int)validation);
            Int("m_LineType", (int)TMP_InputField.LineType.SingleLine);
            Int("m_CharacterLimit", characterLimit);
            Int("m_AsteriskChar", '•');
            so.FindProperty("m_CustomCaretColor").boolValue = true;
            so.FindProperty("m_CaretColor").colorValue = UITheme.FocusBorder;
            Int("m_CaretWidth", 4);
            so.FindProperty("m_SelectionColor").colorValue = UITheme.WithAlpha(UITheme.Primary, 0.45f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Button CreateLinkButton(Transform parent, string name, string label, TextAlignmentOptions alignment)
        {
            var text = CreateText(name, parent, label, bodyBoldFont, 40, UITheme.AccentSoft, alignment);
            text.raycastTarget = true;
            SetLayoutSize(text.gameObject, minHeight: 88);
            var button = text.gameObject.AddComponent<Button>();
            button.targetGraphic = text;
            button.colors = TintColors();
            return button;
        }

        private static Button CreateFooterLink(Transform parent, string question, string linkLabel)
        {
            var row = CreateUI("Footer", parent);
            SetLayoutSize(row, minHeight: 100);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 14;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var q = CreateText("Question", row.transform, question, bodyFont, 40, UITheme.TextSecondary,
                TextAlignmentOptions.Center);
            q.raycastTarget = false;
            return CreateLinkButton(row.transform, "LinkButton", linkLabel, TextAlignmentOptions.Center);
        }

        private static TMP_Text CreateStatusLabel(Transform parent)
        {
            var status = CreateText("StatusMessage", parent, string.Empty, bodyFont, 38, UITheme.Info,
                TextAlignmentOptions.Center);
            status.raycastTarget = false;
            status.gameObject.SetActive(false);
            return status;
        }

        private static GameObject CreateUI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = UILayer };
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Stretch(GameObject go, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static void Centered(GameObject go, float size)
        {
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = Vector2.zero;
        }

        private static Image AddImage(GameObject go, Sprite sprite, Color color)
        {
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            return image;
        }

        private static Image AddSliced(GameObject go, Color color, float pixelsPerUnitMultiplier = 1f)
        {
            var image = AddImage(go, roundedSprite, color);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = pixelsPerUnitMultiplier;
            return image;
        }

        private static TextMeshProUGUI CreateText(string name, Transform parent, string text, TMP_FontAsset font,
            float size, Color color, TextAlignmentOptions alignment, FontStyles style = FontStyles.Normal)
        {
            var go = CreateUI(name, parent);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.fontStyle = style;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void ConfigureLayout(HorizontalOrVerticalLayoutGroup layout, float spacing)
        {
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
        }

        private static void AddSpacer(Transform parent, float height = 0, float flexible = 0)
        {
            var spacer = CreateUI("Spacer", parent);
            SetLayoutSize(spacer, height: height, flexibleHeight: flexible);
        }

        private static void SetLayoutSize(GameObject go, float height = -1, float minHeight = -1, float flexibleHeight = -1)
        {
            // Explicit null check: Unity's fake-null objects don't work with ??.
            var le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            if (height >= 0)
            {
                le.preferredHeight = height;
                le.minHeight = height;
            }
            if (minHeight >= 0) le.minHeight = minHeight;
            if (flexibleHeight >= 0) le.flexibleHeight = flexibleHeight;
        }

        private static ColorBlock TintColors()
        {
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.92f, 0.92f, 0.92f);
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            colors.fadeDuration = 0.08f;
            return colors;
        }

        private static void Wire(Object target, params (string field, Object value)[] references)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in references)
            {
                var prop = so.FindProperty(field);
                if (prop == null)
                {
                    Debug.LogError($"[AuthScreensBuilder] Field '{field}' not found on {target.GetType().Name}.");
                    continue;
                }
                prop.objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop != null) prop.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
