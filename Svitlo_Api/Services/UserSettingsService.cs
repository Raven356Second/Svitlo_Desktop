using Microsoft.EntityFrameworkCore;
using Svitlo_Api.Data;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Services
{
    /// <summary>Reads and writes the account's selected queue (FR-10). Only the caller's own row is ever touched.</summary>
    public sealed class UserSettingsService
    {
        private readonly SvitloDbContext _db;

        public UserSettingsService(SvitloDbContext db)
        {
            _db = db;
        }

        /// <summary>Returns the saved queue, or null when none is saved or the saved value is not a known queue.</summary>
        public async Task<string?> GetQueueAsync(Guid accountId, CancellationToken cancellationToken)
        {
            string? value = await _db.UserSettings.AsNoTracking()
                .Where(setting => setting.UserId == accountId && setting.Key == UserSetting.SelectedQueueKey)
                .Select(setting => setting.Value)
                .FirstOrDefaultAsync(cancellationToken);
            return QueuesHelper.IsValid(value) ? value : null;
        }

        /// <summary>
        /// Saves the queue, creating or updating the single row. A concurrent insert from another PC of the same account
        /// turns into an update.
        /// </summary>
        /// <exception cref="ArgumentException">The value is not one of the 12 queues.</exception>
        public async Task SetQueueAsync(Guid accountId, string queue, CancellationToken cancellationToken)
        {
            if (!QueuesHelper.IsValid(queue))
            {
                throw new ArgumentException("\"" + queue + "\" is not a known queue.", nameof(queue));
            }

            if (await TryUpdateAsync(accountId, queue, cancellationToken))
            {
                return;
            }

            _db.UserSettings.Add(new UserSetting { UserId = accountId, Key = UserSetting.SelectedQueueKey, Value = queue });
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                _db.ChangeTracker.Clear();
                if (!await TryUpdateAsync(accountId, queue, cancellationToken))
                {
                    throw;
                }
            }
        }

        private async Task<bool> TryUpdateAsync(Guid accountId, string queue, CancellationToken cancellationToken)
        {
            int updated = await _db.UserSettings
                .Where(setting => setting.UserId == accountId && setting.Key == UserSetting.SelectedQueueKey)
                .ExecuteUpdateAsync(setters => setters.SetProperty(setting => setting.Value, queue), cancellationToken);
            return updated > 0;
        }
    }
}
