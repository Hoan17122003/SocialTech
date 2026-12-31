using System.Net.Sockets;
using Confluent.Kafka;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Minio;
using Nest;
using SocialBackEnd.Infrastructure.chat;
using SocialBackEnd.Infrastructure.ClamAv;
using SocialBackEnd.Infrastructure.Kafka;
using SocialBackEnd.Infrastructure.Persistence;
using SocialBackEnd.Presentation.Extensions;
using StackExchange.Redis;

namespace SocialBackEnd.Infrastructure.Monitoring;

/// <summary>
/// /health/live: the process answers; restart it when it does not. /health/ready: it can serve users; send no traffic when it cannot.
/// </summary>
public static class HealthCheckExtensions
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Nobody can log in without MySQL and Redis, so they make the server unready. The others only switch off a feature or
    /// delay background work: taking every server out of service for them would turn a small problem into an outage.
    /// </summary>
    public static IServiceCollection AddDependencyHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        var checks = services.AddHealthChecks();
        Add("mysql", HealthStatus.Unhealthy, async (sp, token) =>
        {
            if (!await sp.GetRequiredService<AppDbContext>().Database.CanConnectAsync(token)) throw new InvalidOperationException("MySQL refused the connection.");
        });
        Add("redis", HealthStatus.Unhealthy, (sp, _) => sp.GetRequiredService<IConnectionMultiplexer>().GetDatabase().PingAsync());
        Add("kafka", HealthStatus.Degraded, (sp, token) => Task.Run(() =>
        {
            using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = sp.GetRequiredService<IOptions<KafkaOptions>>().Value.BootstrapServers }).Build();
            admin.GetMetadata(Timeout);
        }, token));
        Add("cassandra", HealthStatus.Degraded, async (sp, token) =>
            await (await sp.GetRequiredService<ICassandraSessionProvider>().GetSessionAsync(token)).ExecuteAsync(new Cassandra.SimpleStatement("SELECT release_version FROM system.local")));
        Add("elasticsearch", HealthStatus.Degraded, async (sp, token) =>
        {
            if (!(await sp.GetRequiredService<IElasticClient>().PingAsync(ct: token)).IsValid) throw new InvalidOperationException("Elasticsearch did not answer.");
        });
        Add("minio", HealthStatus.Degraded, (sp, token) => sp.GetRequiredService<IMinioClient>().ListBucketsAsync(token));
        if (configuration.GetValue("VirusScan:Enabled", true))
        {
            Add("clamav", HealthStatus.Degraded, async (sp, token) =>
            {
                var clamAv = sp.GetRequiredService<IOptions<ClamAvOptions>>().Value;
                using var client = new TcpClient();
                await client.ConnectAsync(clamAv.Host, clamAv.Port, token);
            });
        }

        return services;

        void Add(string name, HealthStatus failure, Func<IServiceProvider, CancellationToken, Task> check)
            => checks.Add(new HealthCheckRegistration(name, sp => new DelegateCheck(token => check(sp, token)), failure, tags: null, Timeout));
    }

    /// <summary>Open to load balancers without a login, so the answer names the states only; causes are in the log.</summary>
    public static void MapDependencyHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        // Every call asks seven servers, so it counts against the request limit.
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
            {
                status = report.Status.ToString(),
                checks = report.Entries.ToDictionary(x => x.Key, x => x.Value.Status.ToString())
            })
        }).RequireRateLimiting(RateLimitExtensions.ApiPolicy);
    }

    private sealed class DelegateCheck(Func<CancellationToken, Task> check) : IHealthCheck
    {
        /// <inheritdoc />
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                // Some clients ignore the token, and one of them hanging must not hang the whole answer.
                await check(cancellationToken).WaitAsync(Timeout, cancellationToken);
                return HealthCheckResult.Healthy();
            }
            catch (Exception ex)
            {
                return new HealthCheckResult(context.Registration.FailureStatus, exception: ex);
            }
        }
    }
}
