using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Svitlo_Api.Dto;
using Svitlo_Api.Services;

namespace Svitlo_Api.Tests.Services
{
    public class AskQuotaTests
    {
        private static readonly Guid Alice = Guid.NewGuid();
        private static readonly Guid Bob = Guid.NewGuid();

        // 21:00 UTC on 11 December is 23:00 on 11 December in Kyiv.
        private readonly FakeTimeProvider _time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 11, 21, 0, 0, TimeSpan.Zero));

        private AskQuota CreateQuota(int perAccountPerDay, int serverPerMinute, int serverPerDay = 1000)
        {
            RequestLimitsOptions limits = new RequestLimitsOptions
            {
                AskPerAccountPerDay = perAccountPerDay,
                AskServerPerMinute = serverPerMinute,
                AskServerPerDay = serverPerDay,
            };
            return new AskQuota(Options.Create(limits), _time);
        }

        [Fact(DisplayName = "Refuses an account's question over the daily cap and lets other accounts ask")]
        public void TryAcquire_OverDailyCap_RefusesOnlyThatAccount()
        {
            AskQuota quota = CreateQuota(perAccountPerDay: 2, serverPerMinute: 100);

            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
            Assert.Equal(AskQuotaResult.DailyLimitReached, quota.TryAcquire(Alice));
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Bob));
        }

        [Fact(DisplayName = "Starts the daily count again at midnight in Kyiv, not 24 hours after the first question")]
        public void TryAcquire_AfterKyivMidnight_AllowsAgain()
        {
            AskQuota quota = CreateQuota(perAccountPerDay: 1, serverPerMinute: 100);
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));

            _time.Advance(TimeSpan.FromMinutes(59));
            Assert.Equal(AskQuotaResult.DailyLimitReached, quota.TryAcquire(Alice));

            _time.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
        }

        [Fact(DisplayName = "Refuses any account over the server cap for the minute and allows again in the next minute")]
        public void TryAcquire_OverServerCap_RefusesUntilNextMinute()
        {
            AskQuota quota = CreateQuota(perAccountPerDay: 100, serverPerMinute: 2);
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Bob));

            Assert.Equal(AskQuotaResult.ServerBusy, quota.TryAcquire(Alice));

            _time.Advance(TimeSpan.FromMinutes(1));
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
        }

        [Fact(DisplayName = "Refuses every account over the server's daily cap until midnight in Kyiv")]
        public void TryAcquire_OverServerDailyCap_RefusesUntilKyivMidnight()
        {
            AskQuota quota = CreateQuota(perAccountPerDay: 100, serverPerMinute: 100, serverPerDay: 2);
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Bob));

            _time.Advance(TimeSpan.FromMinutes(30));
            Assert.Equal(AskQuotaResult.ServerDailyLimitReached, quota.TryAcquire(Guid.NewGuid()));

            _time.Advance(TimeSpan.FromMinutes(31));
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
        }

        [Fact(DisplayName = "Takes nothing from the daily cap when the server cap refuses the question")]
        public void TryAcquire_ServerBusy_DoesNotUseDailyCap()
        {
            AskQuota quota = CreateQuota(perAccountPerDay: 2, serverPerMinute: 1);
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Bob));
            Assert.Equal(AskQuotaResult.ServerBusy, quota.TryAcquire(Alice));
            Assert.Equal(AskQuotaResult.ServerBusy, quota.TryAcquire(Alice));

            _time.Advance(TimeSpan.FromMinutes(1));
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
            _time.Advance(TimeSpan.FromMinutes(1));
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
        }

        [Fact(DisplayName = "Takes nothing from the server cap when the daily cap refuses the question")]
        public void TryAcquire_DailyLimit_DoesNotUseServerCap()
        {
            AskQuota quota = CreateQuota(perAccountPerDay: 1, serverPerMinute: 2);
            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Alice));
            Assert.Equal(AskQuotaResult.DailyLimitReached, quota.TryAcquire(Alice));

            Assert.Equal(AskQuotaResult.Allowed, quota.TryAcquire(Bob));
        }
    }
}
