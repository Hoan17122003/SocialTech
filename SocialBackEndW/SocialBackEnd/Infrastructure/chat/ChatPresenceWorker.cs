using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Chat.Commands;
using SocialBackEnd.Application.Ports.Outbound.Chat;

namespace SocialBackEnd.Infrastructure.chat;

/// <summary>Renews the leases of this server's connections and announces users who went offline on any server.</summary>
public sealed class ChatPresenceWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly IChatPresence _presence;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<ChatPresenceWorker> _logger;

    public ChatPresenceWorker(IChatPresence presence, IServiceScopeFactory serviceScopeFactory, ILogger<ChatPresenceWorker> logger)
    {
        _presence = presence ?? throw new ArgumentNullException(nameof(presence));
        _serviceScopeFactory = serviceScopeFactory ?? throw new ArgumentNullException(nameof(serviceScopeFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        for (var tick = 0; await timer.WaitForNextTickAsync(stoppingToken); tick++)
        {
            try
            {
                // Every 10 seconds, so two renewals in a row can fail before a 30-second lease runs out.
                if (tick % 2 == 0) await AnnounceAsync(await _presence.RenewAsync(), stoppingToken);
                await AnnounceAsync(await _presence.TakeOfflineAsync(), stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Presence could not be updated.");
            }
        }
    }

    private async Task AnnounceAsync(IReadOnlyCollection<int> userIds, CancellationToken cancellationToken)
    {
        foreach (var userId in userIds)
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ICommandHandler<AnnouncePresenceCommand, Unit>>()
                    .HandleAsync(new AnnouncePresenceCommand(userId), cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Presence of user {UserId} could not be announced.", userId);
            }
        }
    }
}
