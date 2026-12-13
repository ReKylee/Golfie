using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// Only the explicit Template creation command needs a service account.
    /// Credentials stay outside the project, the player and the normal Editor sign-in flow.
    /// </summary>
    internal static class TemplateCredentials
    {
#if UNITY_EDITOR_WIN
        private const string Target = "Golfie/UGS/RemoteConfig";

        [StructLayout(LayoutKind.Sequential)]
        private struct Credential
        {
            internal uint Flags, Type;
            internal IntPtr TargetName, Comment;
            internal System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            internal uint Size;
            internal IntPtr Blob;
            internal uint Persist, AttributeCount;
            internal IntPtr Attributes, TargetAlias, UserName;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool CredReadW(string target, uint type, uint flags, out IntPtr credential);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        private static extern void CredFree(IntPtr buffer);

        internal static string Read()
        {
            const uint generic = 1;
            if (!CredReadW(Target, generic, 0, out var buffer))
                throw new InvalidOperationException("Add a generic credential named " + Target +
                    " in Windows Credential Manager, or use Copy JSON and Open Unity Templates.");
            try
            {
                var entry = Marshal.PtrToStructure<Credential>(buffer);
                if (entry.UserName == IntPtr.Zero || entry.Size == 0 || entry.Size % 2 != 0)
                    throw new InvalidOperationException("The Remote Config credential needs a key ID and secret.");
                var key = Marshal.PtrToStringUni(entry.UserName);
                var secret = new char[entry.Size / 2];
                Marshal.Copy(entry.Blob, secret, 0, secret.Length);
                var bytes = new byte[Encoding.UTF8.GetByteCount(key) + 1 + Encoding.UTF8.GetByteCount(secret)];
                try
                {
                    int offset = Encoding.UTF8.GetBytes(key, 0, key.Length, bytes, 0);
                    bytes[offset++] = (byte)':';
                    Encoding.UTF8.GetBytes(secret, 0, secret.Length, bytes, offset);
                    return Convert.ToBase64String(bytes);
                }
                finally
                {
                    Array.Clear(secret, 0, secret.Length);
                    Array.Clear(bytes, 0, bytes.Length);
                }
            }
            finally { CredFree(buffer); }
        }
#else
        internal static string Read()
        {
            string key = Environment.GetEnvironmentVariable("UGS_CLI_SERVICE_KEY_ID");
            string secret = Environment.GetEnvironmentVariable("UGS_CLI_SERVICE_SECRET_KEY");
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(secret))
                throw new InvalidOperationException("Set the UGS CLI service account variables or use Open Unity Templates.");
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(key + ":" + secret));
        }
#endif
    }
}
