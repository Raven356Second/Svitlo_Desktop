using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Services
{
    /// <summary>
    /// Keeps the refresh token in <c>session.dat</c>, encrypted with DPAPI for the current Windows user (FR-23, NFR-8).
    /// A file that cannot be decrypted, for example one copied from another account, is deleted.
    /// </summary>
    public sealed class DpapiTokenStore : ITokenStore
    {
        /// <summary>Extra entropy, so other applications of the same user cannot decrypt the file by accident.</summary>
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Svitlo_Desktop refresh token v1");

        private readonly AppPaths _paths;
        private readonly ILogger<DpapiTokenStore> _logger;

        public DpapiTokenStore(AppPaths paths, ILogger<DpapiTokenStore> logger)
        {
            _paths = paths;
            _logger = logger;
        }

        public string? Read()
        {
            if (!File.Exists(_paths.SessionFile))
            {
                return null;
            }

            try
            {
                byte[] encrypted = File.ReadAllBytes(_paths.SessionFile);
                byte[] plain = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }
            catch (CryptographicException)
            {
                _logger.LogWarning("The saved session could not be decrypted for this Windows user; it was deleted.");
                Delete();
                return null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "The saved session could not be read.");
                return null;
            }
        }

        public void Write(string refreshToken)
        {
            byte[] encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(refreshToken), Entropy, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(_paths.BaseFolder);
            File.WriteAllBytes(_paths.SessionFile, encrypted);
        }

        public void Delete()
        {
            try
            {
                File.Delete(_paths.SessionFile);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "The saved session could not be deleted.");
            }
        }
    }
}
