using Microsoft.Extensions.Options;
using Svitlo_Api.Dto;
using Svitlo_Core.Helpers;

namespace Svitlo_Api.Services
{
    /// <summary>
    /// Caps Claude usage across the server (FR-32): questions per account per Kyiv calendar day, and questions per minute and per
    /// Kyiv day for all accounts together. A refused question takes nothing from either cap. The counts are in memory and start again when
    /// the API restarts. The per-account limit per minute is the <c>ask</c> rate-limit policy.
    /// </summary>
    public sealed class AskQuota
    {
        private static readonly TimeSpan ServerWindow = TimeSpan.FromMinutes(1);

        private readonly TimeProvider _time;
        private readonly int _perAccountPerDay;
        private readonly int _serverPerMinute;
        private readonly int _serverPerDay;
        private readonly object _gate = new object();
        private readonly Dictionary<Guid, int> _usedToday = new Dictionary<Guid, int>();
        private DateOnly _day;
        private DateTimeOffset _windowStart = DateTimeOffset.MinValue;
        private int _usedInWindow;
        private int _usedByServerToday;

        public AskQuota(IOptions<RequestLimitsOptions> limits, TimeProvider time)
        {
            _time = time;
            _perAccountPerDay = Math.Max(1, limits.Value.AskPerAccountPerDay);
            _serverPerMinute = Math.Max(1, limits.Value.AskServerPerMinute);
            _serverPerDay = Math.Max(1, limits.Value.AskServerPerDay);
        }

        /// <summary>Takes one question from both caps when both have room; otherwise says which cap is used up.</summary>
        public AskQuotaResult TryAcquire(Guid accountId)
        {
            DateTimeOffset now = _time.GetUtcNow();
            DateOnly today = KyivTimeHelper.Today(now);
            lock (_gate)
            {
                if (today != _day)
                {
                    _day = today;
                    _usedToday.Clear();
                    _usedByServerToday = 0;
                }

                if (now - _windowStart >= ServerWindow)
                {
                    _windowStart = now;
                    _usedInWindow = 0;
                }

                _usedToday.TryGetValue(accountId, out int used);
                if (used >= _perAccountPerDay)
                {
                    return AskQuotaResult.DailyLimitReached;
                }

                if (_usedByServerToday >= _serverPerDay)
                {
                    return AskQuotaResult.ServerDailyLimitReached;
                }

                if (_usedInWindow >= _serverPerMinute)
                {
                    return AskQuotaResult.ServerBusy;
                }

                _usedInWindow++;
                _usedByServerToday++;
                _usedToday[accountId] = used + 1;
                return AskQuotaResult.Allowed;
            }
        }
    }
}
