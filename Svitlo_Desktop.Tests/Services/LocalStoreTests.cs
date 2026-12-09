using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Svitlo_Desktop.Services;
using Svitlo_Desktop.Tests.TestDoubles;

namespace Svitlo_Desktop.Tests.Services
{
    public class LocalStoreTests
    {
        [Fact(DisplayName = "Writes the selected queue to settings.json and reads it back")]
        public void SettingsStore_WriteThenRead_ReturnsQueue()
        {
            using (TempFolder folder = new TempFolder())
            {
                JsonLocalSettingsStore store = new JsonLocalSettingsStore(new AppPaths(folder.Path), NullLogger<JsonLocalSettingsStore>.Instance);

                store.WriteQueue("4.1");

                Assert.Equal("4.1", store.ReadQueue());
                Assert.True(File.Exists(Path.Combine(folder.Path, "settings.json")));
            }
        }

        [Theory(DisplayName = "Treats a corrupt settings file, or one with an unknown queue, as empty")]
        [InlineData("{ not json")]
        [InlineData("{\"SelectedQueue\":\"7.1\"}")]
        [InlineData("[]")]
        public void SettingsStore_BadFile_ReturnsNull(string content)
        {
            using (TempFolder folder = new TempFolder())
            {
                File.WriteAllText(Path.Combine(folder.Path, "settings.json"), content);
                JsonLocalSettingsStore store = new JsonLocalSettingsStore(new AppPaths(folder.Path), NullLogger<JsonLocalSettingsStore>.Instance);

                Assert.Null(store.ReadQueue());
            }
        }

        [Fact(DisplayName = "Stores the refresh token encrypted, so the file does not contain the token text")]
        public void TokenStore_Write_EncryptsTheToken()
        {
            using (TempFolder folder = new TempFolder())
            {
                AppPaths paths = new AppPaths(folder.Path);
                DpapiTokenStore store = new DpapiTokenStore(paths, NullLogger<DpapiTokenStore>.Instance);
                const string token = "refresh-token-value-0123456789";

                store.Write(token);

                byte[] stored = File.ReadAllBytes(paths.SessionFile);
                Assert.DoesNotContain(token, Encoding.UTF8.GetString(stored));
                Assert.Equal(token, store.Read());
            }
        }

        [Fact(DisplayName = "Deletes a session file that cannot be decrypted, such as one copied from another Windows account")]
        public void TokenStore_UndecryptableFile_IsDeleted()
        {
            using (TempFolder folder = new TempFolder())
            {
                AppPaths paths = new AppPaths(folder.Path);
                File.WriteAllBytes(paths.SessionFile, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                DpapiTokenStore store = new DpapiTokenStore(paths, NullLogger<DpapiTokenStore>.Instance);

                Assert.Null(store.Read());
                Assert.False(File.Exists(paths.SessionFile));
            }
        }

        [Fact(DisplayName = "Removes the session file on delete, and reads nothing afterwards")]
        public void TokenStore_Delete_RemovesFile()
        {
            using (TempFolder folder = new TempFolder())
            {
                AppPaths paths = new AppPaths(folder.Path);
                DpapiTokenStore store = new DpapiTokenStore(paths, NullLogger<DpapiTokenStore>.Instance);
                store.Write("token");

                store.Delete();

                Assert.False(File.Exists(paths.SessionFile));
                Assert.Null(store.Read());
            }
        }
    }
}
