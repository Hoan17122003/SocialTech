using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Calls.Commands;

namespace SocialBackEnd.Infrastructure.Call;

/// <summary>Periodically ends unanswered rings and calls whose participants disappeared.</summary>
public sealed class CallTimeoutWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<CallTimeoutWorker> _logger;

    public CallTimeoutWorker(IServiceScopeFactory serviceScopeFactory, ILogger<CallTimeoutWorker> logger)
    {
        _serviceScopeFactory = serviceScopeFactory ?? throw new ArgumentNullException(nameof(serviceScopeFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                // Runs on every server; the registry makes sure that only one of them sees a call end.
                await scope.ServiceProvider.GetRequiredService<ICommandHandler<ExpireCallsCommand, Unit>>()
                    .HandleAsync(new ExpireCallsCommand(DateTimeOffset.UtcNow), stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Call timeout sweep failed.");
            }
        }
    }
}
