namespace Svitlo_Api.Services
{
    /// <summary>Runs <see cref="RetentionPruner"/> at startup and then every 24 hours (FR-19). Failures are logged only.</summary>
    public sealed class RetentionPruningService : BackgroundService
    {
        public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

        private readonly IServiceScopeFactory _scopes;
        private readonly TimeProvider _time;
        private readonly ILogger<RetentionPruningService> _logger;

        public RetentionPruningService(IServiceScopeFactory scopes, TimeProvider time, ILogger<RetentionPruningService> logger)
        {
            _scopes = scopes;
            _time = time;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using (PeriodicTimer timer = new PeriodicTimer(Interval, _time))
            {
                do
                {
                    await RunOnceAsync(stoppingToken);
                }
                while (await timer.WaitForNextTickAsync(stoppingToken));
            }
        }

        private async Task RunOnceAsync(CancellationToken stoppingToken)
        {
            try
            {
                using (IServiceScope scope = _scopes.CreateScope())
                {
                    RetentionPruner pruner = scope.ServiceProvider.GetRequiredService<RetentionPruner>();
                    await pruner.PruneAsync(stoppingToken);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "Retention pruning failed.");
            }
        }
    }
}
