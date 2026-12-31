using System.Net;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using Minio;
using NSubstitute;
using SocialBackEnd.Application.Abstractions;
using SocialBackEnd.Application.Features.Articles.EventHandlers;
using SocialBackEnd.Application.Features.Chat.EventHandlers;
using SocialBackEnd.Application.Features.Comments.EventHandlers;
using SocialBackEnd.Application.Features.Users.EventHandlers;
using SocialBackEnd.Application.Ports.Outbound;
using SocialBackEnd.Common.DTOs.Mail;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Infrastructure.Kafka;
using SocialBackEnd.Infrastructure.Minio;
using SocialBackEnd.Infrastructure.Notifications;

namespace SocialBackEnd.Tests;

/// <summary>Reuse of mail connections, tokens and image links, and which lane handles which event.</summary>
public sealed class MailAndLinkTests : IDisposable
{
    private readonly List<ISmtpClient> _clients = [];
    private readonly MailAdapter _mail;

    public MailAndLinkTests()
    {
        _mail = new MailAdapter(Options.Create(Smtp), Substitute.For<IEmailAccessTokenProvider>(), NullLogger<MailAdapter>.Instance, () =>
        {
            _clients.Add(Substitute.For<ISmtpClient>());
            return _clients[^1];
        });
    }

    private static SmtpOptions Smtp => new()
    {
        Host = "h", Port = 465, FromEmail = "a@test.local",
        OAuth2 = new OAuth2Options { TokenEndpoint = "http://token", ClientId = "i", ClientSecret = "s", RefreshToken = "r" }
    };

    public void Dispose() => _mail.Dispose();

    private Task SendAsync() => _mail.SendAsync(new EmailMessage("b@test.local", "s", "h", "t"));

    [Fact]
    public async Task Mails_share_one_connection()
    {
        for (var i = 0; i < 3; i++) await SendAsync();
        await Assert.Single(_clients).ReceivedWithAnyArgs(3).SendAsync(default(MimeMessage)!, default, default);
    }

    /// <summary>The server may close an idle connection; the mail then goes over a new one, exactly once.</summary>
    [Fact]
    public async Task Closed_connection_is_replaced()
    {
        await SendAsync();
        _clients[0].NoOpAsync(default).ReturnsForAnyArgs(Task.FromException(new IOException()));
        await SendAsync();
        Assert.Equal(2, _clients.Count);
        _clients[0].Received(1).Dispose();
        await _clients[0].ReceivedWithAnyArgs(1).SendAsync(default(MimeMessage)!, default, default);
        await _clients[1].ReceivedWithAnyArgs(1).SendAsync(default(MimeMessage)!, default, default);
    }

    /// <summary>A failed mail is reported and not silently sent again, because it may have arrived.</summary>
    [Fact]
    public async Task Failed_connection_is_not_reused()
    {
        await SendAsync();
        _clients[0].SendAsync(default(MimeMessage)!, default, default).ReturnsForAnyArgs(Task.FromException<string>(new IOException()));
        await Assert.ThrowsAsync<IOException>(SendAsync);
        _clients[0].Received(1).Dispose();
        await SendAsync();
        Assert.Equal(2, _clients.Count);
    }

    /// <summary>Many connections at once need one token; a token about to expire is replaced.</summary>
    [Theory]
    [InlineData(3600, 1)]
    [InlineData(30, 5)]
    public async Task Token_is_reused_until_it_expires(int lifetimeSeconds, int expectedRequests)
    {
        var handler = new TokenHandler(lifetimeSeconds);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(handler, disposeHandler: false));
        var provider = new OAuth2AccessTokenProvider(factory, Options.Create(Smtp), NullLogger<OAuth2AccessTokenProvider>.Instance);

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => provider.GetAccessTokenAsync()));
        Assert.Equal(expectedRequests, handler.Requests);
    }

    /// <summary>Two servers give the same link, which browsers may keep, and it lasts at least as long as asked.</summary>
    [Fact]
    public async Task Image_links_stay_the_same()
    {
        static MinioFileStorageAdapter Server() => new(
            Options.Create(new MinioOptions { BucketName = "uploads" }),
            new MinioClient().WithEndpoint("localhost:9000").WithCredentials("key", "secretsecret").WithRegion("us-east-1").Build());

        // Again if the half hour ended between the two calls.
        string first, second;
        do
        {
            first = await Server().GetPresignedUrlAsync("a.jpg");
            await Task.Delay(1100);
            second = await Server().GetPresignedUrlAsync("a.jpg");
        } while (first != second && DateTime.UtcNow.Minute % 30 == 0);

        Assert.Equal(first, second);
        Assert.Contains("X-Amz-Expires=5400", first);
        Assert.Contains("response-cache-control=private", first);
        Assert.NotEqual(first, await Server().GetPresignedUrlAsync("b.jpg"));
    }

    /// <summary>A handler without a lane would never run; one in two lanes would run twice.</summary>
    [Fact]
    public void Every_handler_has_one_lane()
    {
        var topics = new KafkaTopicOptions();
        KafkaLane LaneOf(Type handler) => Enum.GetValues<KafkaLane>().Single(lane => KafkaEventConsumer.Handles(lane, handler)
            && KafkaEventConsumer.TopicsOf(lane, topics).Contains(KafkaEventPublisher.TopicOf(handler.BaseType!.GetGenericArguments()[0].Name, topics)));

        var handlers = typeof(EmailFollowers).Assembly.GetTypes()
            .Where(x => x.BaseType is { IsGenericType: true } parent && parent.GetGenericTypeDefinition() == typeof(IntegrationEventHandler<>)).ToList();
        Assert.NotEmpty(handlers);
        handlers.ForEach(handler => LaneOf(handler));
        Assert.Equal(KafkaLane.MassEmail, LaneOf(typeof(EmailFollowers)));
        Assert.Equal(KafkaLane.AccountEmail, LaneOf(typeof(SendPasswordResetEmail)));
        Assert.Equal(KafkaLane.Background, LaneOf(typeof(ReviewArticle)));
        Assert.Equal(KafkaLane.Fast, LaneOf(typeof(AnnounceComment)));
        Assert.Equal(KafkaLane.Fast, LaneOf(typeof(UpdateInboxPreview)));
        Assert.Equal(KafkaLane.ChatSearch, LaneOf(typeof(IndexChatMessage)));
        Assert.Equal(KafkaLane.ChatSearch, LaneOf(typeof(RemoveChatFromSearch)));
        Assert.Equal(KafkaLane.Background, LaneOf(typeof(PurgeChat)));
    }

    private sealed class TokenHandler(int lifetimeSeconds) : HttpMessageHandler
    {
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"access_token":"t","expires_in":{{lifetimeSeconds}}}""")
            });
        }
    }
}
