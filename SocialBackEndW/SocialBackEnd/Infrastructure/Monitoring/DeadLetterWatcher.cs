using SocialBackEnd.Application.Features.Notifications;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;

namespace SocialBackEnd.Infrastructure.Monitoring;

/// <summary>Tells all admins when events are parked, and again every hour until someone replays them.</summary>
public sealed class DeadLetterWatcher(
    IEventMonitor monitor, IOnceGuard guard, IServiceScopeFactory scopes, ILogger<DeadLetterWatcher> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RemindAfter = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await CheckAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Parked events could not be counted.");
            }
        }
    }

    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        var count = await monitor.CountDeadLettersAsync(cancellationToken);
        if (count == 0) return;
        // Shared by all servers, so admins get one message and not one per server.
        if (await guard.ClaimAsync("dead-letter:alert", "1", RemindAfter) is not null) return;

        logger.LogError("{Count} events are parked in the dead-letter topic.", count);
        using var scope = scopes.CreateScope();
        var admins = await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetIdsByRoleAsync(UserRole.Role_Admin, cancellationToken);
        var notifications = scope.ServiceProvider.GetRequiredService<NotificationSender>();
        foreach (var admin in admins)
            await notifications.TellAsync(admin, $"Có {count} sự kiện xử lý lỗi đang chờ. Hãy sửa nguyên nhân rồi phát lại.", cancellationToken);
    }
}
