using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SocialBackEnd.Application.Ports.Outbound.Events;
using SocialBackEnd.Application.Ports.Outbound.Repositories;
using SocialBackEnd.Application.Ports.Outbound.Search;
using SocialBackEnd.Application.Ports.Outbound.UoW;
using SocialBackEnd.Common.Events;
using SocialBackEnd.Common.Exceptions;
using SocialBackEnd.DependencyInjection;
using SocialBackEnd.Domain.Entities;
using SocialBackEnd.Infrastructure.Call;
using SocialBackEnd.Infrastructure.chat;
using SocialBackEnd.Infrastructure.Kafka;
using SocialBackEnd.Presentation.Controllers;
using SocialBackEnd.Presentation.Middlewares;

namespace SocialBackEnd.Tests;

public sealed class ChatInfrastructureTests
{
    /// <summary>The token opens only the requested room and is refused without a real secret.</summary>
    [Fact]
    public void LiveKit_token_is_scoped_to_one_room()
    {
        var callId = Guid.NewGuid();
        LiveKitTokenIssuer Issuer(string secret) => new(Options.Create(new LiveKitOptions { Url = "ws://x", ApiKey = "key", ApiSecret = secret }));
        var payload = Issuer(new string('s', 32)).Issue(callId, 7, "An").Token.Split('.')[1].Replace('-', '+').Replace('_', '/');
        var json = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload.PadRight((payload.Length + 3) / 4 * 4, '=')))).RootElement;

        Assert.Equal("key", json.GetProperty("iss").GetString());
        Assert.Equal("7", json.GetProperty("sub").GetString());
        Assert.Equal(callId.ToString(), json.GetProperty("video").GetProperty("room").GetString());
        Assert.True(json.GetProperty("video").GetProperty("roomJoin").GetBoolean());
        Assert.False(json.GetProperty("video").TryGetProperty("roomAdmin", out _));
        Assert.Throws<ValidationException>(() => Issuer("").Issue(callId, 7, "An"));
    }

    /// <summary>With Kafka hanging, inbox previews still update after the publish timeout.</summary>
    [Fact]
    public async Task Side_effects_run_in_process_when_kafka_hangs()
    {
        var publisher = Substitute.For<IApplicationEventPublisher>();
        publisher.PublishAsync(Arg.Any<ChatMessageSentIntegrationEvent>(), default!, default).ReturnsForAnyArgs(new TaskCompletionSource().Task);
        var processed = new TaskCompletionSource();
        var conversations = Substitute.For<IChatConversationRepository>();
        conversations.UpdateLastMessageIfNewerAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(_ => { processed.TrySetResult(); return true; });
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(conversations)
            .AddSingleton(Substitute.For<IEventOutbox>()).AddSingleton(Substitute.For<IUnitOfWork>())
            .AddSingleton(Substitute.For<IChatSearchIndex>())
            .AddUseCases(typeof(Program).Assembly)
            .BuildServiceProvider();
        var queue = new ChatMessageSideEffectQueue();
        using var worker = new ChatMessageSideEffectWorker(queue, services.GetRequiredService<IServiceScopeFactory>(), publisher,
            Substitute.For<ICassandraSessionProvider>(), NullLogger<ChatMessageSideEffectWorker>.Instance);

        await worker.StartAsync(default);
        queue.Enqueue(ChatMessageSentIntegrationEvent.From(ChatMessage.Create(Guid.NewGuid(), 1, "hi")));
        await processed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(default);
    }

    /// <summary>With Kafka and search both down, previews go on; the messages are indexed once search is back.</summary>
    [Fact]
    public async Task Search_outage_does_not_delay_previews_in_process()
    {
        var publisher = Substitute.For<IApplicationEventPublisher>();
        publisher.PublishAsync(Arg.Any<ChatMessageSentIntegrationEvent>(), default!, default).ReturnsForAnyArgs(Task.FromException(new TimeoutException()));
        var (previews, indexed, searchIsDown) = (0, 0, true);
        var (allPreviews, allIndexed) = (new TaskCompletionSource(), new TaskCompletionSource());
        var conversations = Substitute.For<IChatConversationRepository>();
        conversations.UpdateLastMessageIfNewerAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(_ => { if (++previews == 3) allPreviews.TrySetResult(); return true; });
        var search = Substitute.For<IChatSearchIndex>();
        search.IndexAsync(default!, default, default).ReturnsForAnyArgs(_ =>
        {
            if (Volatile.Read(ref searchIsDown)) return Task.FromException(new ServiceUnavailableException("down"));
            if (++indexed == 3) allIndexed.TrySetResult();
            return Task.CompletedTask;
        });
        await using var services = new ServiceCollection()
            .AddLogging().AddSingleton(conversations).AddSingleton(Substitute.For<IEventOutbox>()).AddSingleton(Substitute.For<IUnitOfWork>()).AddSingleton(search).AddUseCases(typeof(Program).Assembly).BuildServiceProvider();
        var queue = new ChatMessageSideEffectQueue();
        using var worker = new ChatMessageSideEffectWorker(queue, services.GetRequiredService<IServiceScopeFactory>(), publisher,
            Substitute.For<ICassandraSessionProvider>(), NullLogger<ChatMessageSideEffectWorker>.Instance) { IndexRetryDelay = TimeSpan.FromMilliseconds(20) };

        await worker.StartAsync(default);
        for (var i = 0; i < 3; i++) queue.Enqueue(ChatMessageSentIntegrationEvent.From(ChatMessage.Create(Guid.NewGuid(), 1, "hi")));
        await allPreviews.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(0, indexed);
        Volatile.Write(ref searchIsDown, false);
        await allIndexed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(default);
    }

    /// <summary>A server that is down is no fault of the record: it is neither parked nor counted as handled.</summary>
    [Fact]
    public async Task Consumer_keeps_records_while_a_server_is_down()
    {
        var search = Substitute.For<IChatSearchIndex>();
        search.IndexAsync(default!, default, default).ReturnsForAnyArgs(Task.FromException(new ServiceUnavailableException("down")));
        var (consumer, publisher, _) = CreateConsumer(failures: 0, KafkaLane.ChatSearch, search);

        await Assert.ThrowsAsync<ServiceUnavailableException>(() => consumer.ProcessAsync(ChatRecord(), default));
        Assert.Empty(publisher.ReceivedCalls());
    }

    /// <summary>The client learns that it may try later, but not which server is down.</summary>
    [Fact]
    public async Task Outage_is_reported_without_details()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        await new GlobalExceptionMiddleware(_ => throw new ServiceUnavailableException("http://internal:9200"), NullLogger<GlobalExceptionMiddleware>.Instance).InvokeAsync(context);
        context.Response.Body.Position = 0;

        Assert.Equal(503, context.Response.StatusCode);
        Assert.DoesNotContain("internal", await new StreamReader(context.Response.Body).ReadToEndAsync());
    }

    /// <summary>The nickname request passes MVC validation; it used to throw because of a string rule on a Guid.</summary>
    [Fact]
    public void Nickname_request_is_validated()
    {
        bool IsValid(string name)
        {
            var services = new ServiceCollection().AddLogging().AddMvcCore().AddDataAnnotations().Services.BuildServiceProvider();
            var context = new ActionContext { HttpContext = new DefaultHttpContext { RequestServices = services } };
            services.GetRequiredService<IObjectModelValidator>().Validate(context, null, "", new RequestSetNickName(Guid.NewGuid(), name, null));
            return context.ModelState.IsValid;
        }

        Assert.True(IsValid("An"));
        Assert.False(IsValid(new string('a', 21)));
    }

    /// <summary>The anonymous media endpoint refuses chat images, including encoded and slash-prefixed paths.</summary>
    [Theory]
    [InlineData("chat/1/a.png")]
    [InlineData("/chat/1/a.png")]
    [InlineData("chat%2F1%2Fa.png")]
    [InlineData("%2563hat/1/a.png")]
    public async Task Chat_images_are_not_public(string path)
    {
        var controller = new MediaController(
            Substitute.For<Application.Ports.Outbound.Minio.IMinioFileStoragePort>(), Substitute.For<Minio.IMinioClient>());
        Assert.IsType<NotFoundResult>(await controller.View(path, default));
        Assert.IsType<NotFoundResult>(await controller.Download(path, default));
    }

    /// <summary>A database hiccup is retried, so the inbox preview is not lost and nothing is parked.</summary>
    [Fact]
    public async Task Consumer_retries_temporary_failures()
    {
        var (consumer, publisher, conversations) = CreateConsumer(failures: 2);
        await consumer.ProcessAsync(ChatRecord(), default);

        Assert.Equal(3, conversations.ReceivedCalls().Count());
        await publisher.DidNotReceiveWithAnyArgs().PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>A record that keeps failing is parked unchanged, even when the first attempt to park it fails.</summary>
    [Fact]
    public async Task Consumer_parks_records_that_keep_failing()
    {
        var (consumer, publisher, _) = CreateConsumer(failures: int.MaxValue);
        var parked = 0;
        publisher.PublishDeadLetterAsync(default!, default, default!, default!)
            .ReturnsForAnyArgs(_ => ++parked == 1 ? Task.FromException(new TimeoutException()) : Task.CompletedTask);
        var record = ChatRecord();
        await consumer.ProcessAsync(record, default);

        await publisher.Received(2).PublishDeadLetterAsync("chat", "key", record.Message.Value, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Text that is not an event cannot succeed later, so it is parked after one attempt.</summary>
    [Fact]
    public async Task Consumer_parks_unreadable_records()
    {
        var (consumer, publisher, _) = CreateConsumer(failures: 0);
        Assert.Equal(1, await consumer.ProcessAsync(Record("not json"), default));
        await publisher.ReceivedWithAnyArgs(1).PublishDeadLetterAsync(default!, default, default!, default!);
    }

    /// <summary>A search server that fails holds back only its own lane; the fast lane does not even call it.</summary>
    [Fact]
    public async Task Search_has_its_own_lane()
    {
        var search = Substitute.For<IChatSearchIndex>();
        search.IndexAsync(default!, default, default).ReturnsForAnyArgs(Task.FromException(new TimeoutException()));

        var (fast, fastPublisher, previews) = CreateConsumer(failures: 0, search: search);
        Assert.Equal(1, await fast.ProcessAsync(ChatRecord(), default));
        Assert.Single(previews.ReceivedCalls());
        Assert.Empty(search.ReceivedCalls());
        Assert.Empty(fastPublisher.ReceivedCalls());

        var (slow, slowPublisher, untouched) = CreateConsumer(failures: 0, KafkaLane.ChatSearch, search);
        Assert.Equal(3, await slow.ProcessAsync(ChatRecord(), default));
        Assert.Empty(untouched.ReceivedCalls());
        await slowPublisher.ReceivedWithAnyArgs(1).PublishDeadLetterAsync(default!, default, default!, default!);
    }

    private static (KafkaEventConsumer Consumer, IApplicationEventPublisher Publisher, IChatConversationRepository Conversations) CreateConsumer(
        int failures, KafkaLane lane = KafkaLane.Fast, IChatSearchIndex? search = null)
    {
        var conversations = Substitute.For<IChatConversationRepository>();
        conversations.UpdateLastMessageIfNewerAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(_ => failures-- > 0 ? throw new TimeoutException() : true);
        var publisher = Substitute.For<IApplicationEventPublisher>();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(conversations)
            .AddSingleton(Substitute.For<IEventOutbox>()).AddSingleton(Substitute.For<IUnitOfWork>())
            .AddSingleton(search ?? Substitute.For<IChatSearchIndex>())
            .AddUseCases(typeof(Program).Assembly)
            .BuildServiceProvider();
        var consumer = new KafkaEventConsumer(services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new KafkaOptions()),
            publisher, NullLogger<KafkaEventConsumer>.Instance, lane) { RetryDelay = TimeSpan.Zero };
        return (consumer, publisher, conversations);
    }

    private static ConsumeResult<string, string> ChatRecord()
        => Record(JsonSerializer.Serialize(
            new IntegrationEventEnvelope(
                nameof(ChatMessageSentIntegrationEvent),
                DateTime.UtcNow,
                "key",
                JsonSerializer.Serialize(ChatMessageSentIntegrationEvent.From(ChatMessage.Create(Guid.NewGuid(), 1, "hi")), JsonSerializerOptions.Web)),
            JsonSerializerOptions.Web));

    private static ConsumeResult<string, string> Record(string value)
        => new() { Topic = "chat", Message = new Message<string, string> { Key = "key", Value = value } };
}
