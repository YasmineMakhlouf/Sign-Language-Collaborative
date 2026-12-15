using SawtakBeidak.Supabase;

namespace SawtakBeidak.Auth
{
    public static class AuthErrorMessages
    {
        public static string For(SupabaseError error)
        {
            switch (error?.Kind)
            {
                case SupabaseErrorKind.Network:
                    return "Can't reach the server. Check your internet connection and try again.";
                case SupabaseErrorKind.InvalidCredentials:
                    return "Incorrect email or password.";
                case SupabaseErrorKind.EmailNotConfirmed:
                    return "Please confirm your email first. Check your inbox (and spam folder) for the code.";
                case SupabaseErrorKind.UserAlreadyExists:
                    return "An account with this email already exists. Try logging in instead.";
                case SupabaseErrorKind.WeakPassword:
                    return "That password is too weak. Try a longer one with letters and numbers.";
                case SupabaseErrorKind.InvalidEmail:
                    return "That email address isn't valid.";
                case SupabaseErrorKind.RateLimited:
                    return "Too many attempts. Please wait a minute and try again.";
                case SupabaseErrorKind.SignupDisabled:
                    return "New sign-ups are closed right now. Please try again later.";
                case SupabaseErrorKind.SessionExpired:
                    return "Your session has expired. Please log in again.";
                case SupabaseErrorKind.Server:
                    return "Something went wrong on our side. Please try again in a moment.";
                default:
                    return "Something went wrong. Please try again.";
            }
        }
    }
}
