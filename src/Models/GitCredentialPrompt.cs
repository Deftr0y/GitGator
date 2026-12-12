using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SourceGit.Models
{
    /// <summary>
    ///     A credential question Git asks through GitGator's askpass, such as
    ///     <c>Username for 'https://github.com': </c>.
    /// </summary>
    public partial class GitCredentialPrompt
    {
        public const string BitbucketTokenUser = "x-bitbucket-api-token-auth";

        public bool IsUsername { get; private init; }
        public bool IsPassword => !IsUsername;
        public string Scheme { get; private init; }
        public string Host { get; private init; }
        public string Username { get; private init; } = string.Empty;
        public string RawPrompt { get; private init; }

        public string Authority { get; private init; }
        private string CredentialPath { get; init; }

        public bool IsGitHub => Scheme == "https" && Authority == "github.com";
        public bool IsBitbucket => Scheme == "https" && Authority == "bitbucket.org";

        /// <summary>Returns null for anything that is not an HTTP(S) username/password prompt (SSH passphrases, for example).</summary>
        public static GitCredentialPrompt Parse(string prompt)
        {
            if (string.IsNullOrEmpty(prompt))
                return null;

            var match = REG_PROMPT().Match(prompt);
            if (!match.Success || !Uri.TryCreate(match.Groups[2].Value, UriKind.Absolute, out var uri))
                return null;

            return new GitCredentialPrompt()
            {
                IsUsername = match.Groups[1].Value == "Username",
                Scheme = uri.Scheme,
                Username = Uri.UnescapeDataString(uri.UserInfo),
                Host = uri.Host,
                Authority = uri.Authority,
                CredentialPath = uri.AbsolutePath,
                RawPrompt = prompt,
            };
        }

        /// <summary>
        ///     Answers a password prompt without a window when the answer is already known:
        ///     a secret entered a moment ago for the username prompt, or the GitHub CLI's token.
        /// </summary>
        public static bool TryAnswerSilently(string prompt, out string answer)
        {
            answer = null;

            var parsed = Parse(prompt);
            if (parsed is not { IsPassword: true })
                return false;

            answer = parsed.TakeStashedSecret();
            if (answer != null)
                return true;

            if (parsed.IsGitHub && GitHubCli.TryGetToken(out var token))
            {
                answer = token;
                return true;
            }

            return false;
        }

        // The two askpass invocations share a fresh key inherited from their Git
        // process. A leftover runtime file alone cannot supply a password.
        internal const string SessionKey = "GITGATOR_ASKPASS_KEY";

        public void StashSecret(string username, string secret)
        {
            var bytes = Encoding.UTF8.GetBytes(secret);
            try
            {
                if (!TryGetSession(username, out var file, out var key, out var scope))
                    return;

                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
                if (!OperatingSystem.IsWindows())
                    options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

                using var aes = new AesGcm(key, 16);
                var nonce = RandomNumberGenerator.GetBytes(12);
                var tag = new byte[16];
                var ciphertext = new byte[bytes.Length];
                aes.Encrypt(nonce, bytes, ciphertext, tag, scope);

                using var stream = new FileStream(file, options);
                stream.Write(nonce);
                stream.Write(tag);
                stream.Write(ciphertext);
            }
            catch
            {
                // Git can ask again if temporary storage is unavailable.
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }

        private string TakeStashedSecret()
        {
            try
            {
                if (!TryGetSession(Username, out var file, out var key, out var scope) || !File.Exists(file))
                    return null;

                var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(file);
                var data = File.ReadAllBytes(file);
                File.Delete(file);
                if (age < TimeSpan.Zero || age >= StashLifetime || data.Length < 28)
                    return null;

                using var aes = new AesGcm(key, 16);
                var bytes = new byte[data.Length - 28];
                try
                {
                    aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), bytes, scope);
                    return Encoding.UTF8.GetString(bytes);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(bytes);
                }
            }
            catch
            {
                return null;
            }
        }

        private bool TryGetSession(string username, out string file, out byte[] key, out byte[] scope)
        {
            file = null;
            key = null;
            scope = null;
            var dir = GetStashDirectory();
            var session = Environment.GetEnvironmentVariable(SessionKey);
            if (dir == null || session is not { Length: 64 } || !AesGcm.IsSupported)
                return false;

            key = Convert.FromHexString(session);
            scope = Encoding.UTF8.GetBytes($"{Scheme}://{Authority}{CredentialPath}\n{username}");
            var name = Convert.ToHexString(HMACSHA256.HashData(key, scope))[..24];
            file = Path.Combine(dir, $"gitgator-askpass-{name}");
            return true;
        }

        /// <summary>
        ///     A directory only the current user can read. Linux uses XDG_RUNTIME_DIR (never the shared /tmp).
        ///     On Windows the temp folder lives under %LOCALAPPDATA% and is private to the user, and on
        ///     macOS TMPDIR is a per-user folder as well.
        /// </summary>
        private static string GetStashDirectory()
        {
            string dir;
            if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
                dir = Path.GetTempPath();
            else
                dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");

            return !string.IsNullOrEmpty(dir) && Directory.Exists(dir) ? dir : null;
        }

        private static readonly TimeSpan StashLifetime = TimeSpan.FromMinutes(2);

        [GeneratedRegex(@"^(Username|Password) for '(https?://[^'\\\s]+)':?\s*\z")]
        private static partial Regex REG_PROMPT();
    }
}
