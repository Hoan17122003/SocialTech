# Refactor backend: bài học về pattern, đọc từ code thật

Tài liệu này đi qua 24 bài từ những chỗ đã sửa trong backend SocialTech. Bài 1 đến 23 có cùng một khung, bài 24 là thực hành:

1. **Vấn đề**: người dùng hoặc hệ thống gặp chuyện gì.
2. **Trước**: code cũ (trích từ commit `a1bb4e6`; bài 16 từ `5fc1b4e`, các bài sau từ những commit tiếp theo).
3. **Suy nghĩ**: vì sao đi tới cách sửa này, đã cân nhắc hướng nào khác.
4. **Sau**: code đang chạy, kèm link file.
5. **Đánh đổi**: cái giá phải trả, và khi nào không nên làm vậy.

Muốn xem bức tranh tổng thể trước, đọc [backend-architecture.vi.md](backend-architecture.vi.md).

## Mục lục

| Bài | Pattern | Giải quyết |
|---|---|---|
| [1](#bài-1) | Port vào/ra, Dependency Inversion | Nghiệp vụ dính vào HTTP và thư viện |
| [2](#bài-2) | CQRS, mỗi use case một handler | Class vài trăm dòng ôm mọi việc |
| [3](#bài-3) | Decorator | Đo thời gian mà không sửa nghiệp vụ |
| [4](#bài-4) | Exception mang ý nghĩa nghiệp vụ | Lỗi quyền trả 500 |
| [5](#bài-5) | Phiên theo thiết bị, token đúng mục đích | Đăng nhập máy thứ hai bị lỗi |
| [6](#bài-6) | Unit of Work và Transactional Outbox | Lưu xong nhưng mất sự kiện |
| [7](#bài-7) | Strategy và Template Method | `switch` dài trong Kafka consumer |
| [8](#bài-8) | Fan-out, Idempotent Consumer | Gửi email trùng, message quá lớn |
| [9](#bài-9) | Bulkhead | Việc chậm chặn việc nhanh |
| [10](#bài-10) | Kiểm duyệt nền, State, Null Object | Người dùng phải chờ AI |
| [11](#bài-11) | Read model và keyset pagination | Bảng tin nạp dư dữ liệu |
| [12](#bài-12) | Cache-aside bằng Decorator | Mọi lượt xem đều vào database |
| [13](#bài-13) | Optimistic locking và Memento | Cuộc gọi chỉ chạy được trên một server |
| [14](#bài-14) | Token bucket | Giới hạn tốc độ sai đối tượng |
| [15](#bài-15) | Fitness function | Kiến trúc hỏng dần theo thời gian |
| [16](#bài-16) | Quarantine, fail closed | Tệp tải lên có thể chứa virus |
| [17](#bài-17) | Single-flight, ràng buộc ở database | Hai việc cùng lúc phá hỏng nhau |
| [18](#bài-18) | Object Pool, chỉ nạp thứ cần dùng | Hệ thống làm lại việc đã làm |
| [19](#bài-19) | Rich domain model, một nơi quyết định quyền xem | Luật rải rác, AI từ chối là hết cách |
| [20](#bài-20) | Health check, cảnh báo, thu hồi token | Việc nền hỏng mà không ai biết |
| [21](#bài-21) | Open/closed, invariant trong entity | Thêm chức năng mà ít sửa code cũ |
| [22](#bài-22) | State machine, optimistic concurrency | Dữ liệu kín rò ra bằng nhiều đường |
| [23](#bài-23) | Thin event, một nguồn sự thật, dọn dẹp qua outbox | Quyền mất đi khi trang vẫn đang mở |
| [24](#bài-24) | Thực hành, từng bước | Từ một câu yêu cầu đến chức năng hoàn chỉnh |

**Không có thời gian đọc hết?** Chọn theo việc đang làm:

| Đang làm | Đọc |
|---|---|
| Thêm một chức năng | 24, 2, 19 |
| Việc nền, Kafka, email | 6, 7, 8, 9 |
| Hai người cùng sửa, bấm hai lần | 13, 17, 22 |
| Trang chậm | 11, 12, 18 |
| Quyền xem, dữ liệu kín | 19, 22, 23 |
| Tệp tải lên | 16 |

## Hai câu hỏi dùng cho mọi bài

Pattern là câu trả lời có tên cho một vấn đề lặp lại. Nếu chưa nói được vấn đề thì chưa cần pattern. Trước mỗi lần sửa, hãy hỏi:

1. **Khi yêu cầu X thay đổi, phải sửa bao nhiêu file?** Càng nhiều file, trách nhiệm càng bị chia sai.
2. **Nếu hỏng đúng ở dòng này thì sao?** Mất mạng, server chết, chạy hai lần. Câu này tìm ra phần lớn lỗi trong tài liệu này.

---

<a id="bài-1"></a>
## Bài 1. Port vào/ra: nghiệp vụ không biết HTTP là gì

**Vấn đề.** Use case đăng nhập tự đọc IP và tự ghi cookie. Muốn test đăng nhập phải dựng `HttpContext` giả. Muốn đăng nhập từ một kênh khác (ví dụ app gọi qua gRPC) phải viết lại.

**Trước**, trong `AuthenticationAdapter.LoginAsync`:

```csharp
var isHttpsRequest = _httpContextAccessor.HttpContext?.Request.IsHttps == true;

_httpContextAccessor.HttpContext?.Response.Cookies.Append("refreshToken", refreshToken, new CookieOptions
{
    HttpOnly = true,
    Secure = isHttpsRequest,
    SameSite = isHttpsRequest ? SameSiteMode.None : SameSiteMode.Lax,
    Expires = DateTimeOffset.UtcNow.AddDays(1)
});
```

**Suy nghĩ.** Tự hỏi: "cookie thuộc nghiệp vụ hay thuộc cách giao tiếp?". Nghiệp vụ chỉ cần *tạo ra* refresh token. Trình duyệt giữ nó ở đâu là chuyện của HTTP. Vậy:

- **Port vào** (ai gọi mình): interface của use case. Controller, SignalR hub, Kafka consumer là **adapter vào**.
- **Port ra** (mình cần gì): interface như `ITokenService`, `IUserRepository`. JWT, MySQL, Redis là **adapter ra**.

Mũi tên phụ thuộc luôn chỉ vào trong. Đó là chữ D trong SOLID: phần quan trọng không phụ thuộc phần dễ thay đổi.

**Sau.** Handler trả dữ liệu thuần ([Login.cs](../../SocialBackEnd/Application/Features/Auth/Commands/Login.cs)):

```csharp
/// <summary>The refresh token is separate because it belongs in a cookie; how that is written is the controller's business.</summary>
public sealed record LoginResult(LoginResponse Response, string RefreshToken);
```

Controller lo phần HTTP ([AuthController.cs](../../SocialBackEnd/Presentation/Controllers/AuthController.cs)):

```csharp
var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown";
var result = await handler.HandleAsync(new LoginCommand(request.Email, request.Password, ipAddress), cancellationToken);
Response.Cookies.Append(RefreshCookie, result.RefreshToken, new CookieOptions
{
    HttpOnly = true,
    Secure = Request.IsHttps,
    SameSite = Request.IsHttps ? SameSiteMode.None : SameSiteMode.Lax,
    Expires = DateTimeOffset.UtcNow.AddDays(1)
});
return Ok(result.Response);
```

**Đánh đổi.** Thêm một record và một lần chuyển dữ liệu. Đổi lại, test đăng nhập không cần HTTP. Mình **cố ý giữ** `IFormFile` ở tầng Application dù nó là kiểu của ASP.NET Core: bọc lại sẽ thêm một lớp mà chưa ai cần. Kiến trúc là công cụ, không phải luật tuyệt đối.

---

<a id="bài-2"></a>
## Bài 2. CQRS: mỗi use case một handler

**Vấn đề.** `ChatAdapter` dài hơn 700 dòng và nhận 14 dependency. `ArticleAdapterPort` ôm cả bài viết lẫn bình luận, và chính việc dùng chung đó gây lỗi: hàm `BuildAttachmentEntities(articleId, files)` được gọi với **id của bình luận**, nên ảnh của bình luận số 77 bị gắn vào bài viết số 77.

**Trước**, trong `CreateCommentOfArticle`:

```csharp
fileUploadUrls = BuildAttachmentEntities(commentSaved.Id, fileUrl);
var attachmentCount = await _attachmentRepository.AddAttachmentsAsync(fileUploadUrls);
```

**Suy nghĩ.** Dấu hiệu của class ôm quá nhiều việc: mỗi method chỉ dùng 3 trong 14 dependency. CQRS tách theo câu hỏi "có thay đổi dữ liệu không?":

- **Command** thay đổi dữ liệu: cần quy tắc, transaction, sự kiện.
- **Query** chỉ đọc: cần nhanh, có thể gọi lại hoặc cache.

Hai loại có nhu cầu trái ngược, nên không nên ép dùng chung một model.

**Sau.** Hai interface là toàn bộ "framework" ([UseCases.cs](../../SocialBackEnd/Application/Abstractions/UseCases.cs)):

```csharp
public interface ICommandHandler<in TCommand, TResult>
{
    /// <summary>Runs the use case. Business errors are thrown as AppException.</summary>
    Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default);
}
```

Một use case là một file, gồm dữ liệu vào và handler ([RenameGroup.cs](../../SocialBackEnd/Application/Features/Chat/Commands/RenameGroup.cs)):

```csharp
public sealed record RenameGroupCommand(int UserId, Guid ConversationKey, string Title);

public sealed class RenameGroupHandler(
    ChatGroupRules rules, IChatConversationRepository conversations, ChatNotifier notifier) : ICommandHandler<RenameGroupCommand, Unit>
{
    /// <summary>Renames a group. Owner only.</summary>
    public async Task<Unit> HandleAsync(RenameGroupCommand command, CancellationToken cancellationToken = default)
    {
        var (userId, conversationKey, title) = command;
        if (string.IsNullOrWhiteSpace(title)) throw new ValidationException("Tên nhóm là bắt buộc.");
        ChatGroupRules.ValidateTitleLength(title);
        var conversation = await rules.RequireGroupAsync(userId, conversationKey, cancellationToken);
        ChatGroupRules.RequireOwner(conversation, userId);

        conversation.Rename(title);
        await conversations.SaveChangesAsync(cancellationToken);
        await notifier.ConversationChangedAsync(conversation, [], cancellationToken);
        return default;
    }
}
```

Nhìn constructor là biết use case đụng tới gì. Controller chỉ nhận đúng handler nó cần:

```csharp
[HttpGet("inbox")]
public async Task<IActionResult> GetInbox(
    [FromQuery] Paganation paganation, [FromServices] IQueryHandler<GetInboxQuery, IReadOnlyList<ConvertstationResultModel>> handler, CancellationToken cancellationToken)
    => Success(await handler.HandleAsync(new GetInboxQuery(UserId, paganation), cancellationToken));
```

Lỗi ảnh bình luận biến mất nhờ cách viết không thể sai: thêm file vào chính đối tượng `comment`, EF tự điền khóa ngoại.

**Phần dùng chung để ở đâu?** Handler **không gọi handler khác**, vì sẽ tạo chuỗi phụ thuộc khó đoán. Logic chung nằm trong service nhỏ có một nhiệm vụ, ví dụ [ChatMessageDelivery.cs](../../SocialBackEnd/Application/Features/Chat/ChatMessageDelivery.cs) dùng cho cả gửi tin và ghi nhật ký cuộc gọi.

**Đánh đổi.**

- Nhiều file hơn. Tìm bằng tên use case thay vì cuộn một file dài.
- Không dùng MediatR: gọi thẳng interface thì IDE nhảy được tới code và không thêm thư viện. MediatR có ích khi cần nhiều pipeline behavior.
- Vẫn dùng chung một database. Tách database đọc và ghi chỉ đáng làm khi số đo cho thấy đọc và ghi cản nhau.
- `GetInbox` có một lần ghi (tạo phòng chat cộng đồng khi thành viên mở lần đầu). Đây là ngoại lệ có chủ ý, gọi lại không đổi kết quả, và có comment ngay tại chỗ.

---

<a id="bài-3"></a>
## Bài 3. Decorator: đo thời gian mà không sửa nghiệp vụ

**Vấn đề.** Muốn tối ưu phải biết use case nào chậm. Trước đây chỉ gửi tin nhắn có đo, bằng code chen vào giữa nghiệp vụ.

**Trước**, trong `ChatAdapter.SendMessageAsync`:

```csharp
var startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
// ... 60 dòng nghiệp vụ ...
_logger.LogInformation(
    "Chat message {MessageId} delivered in {ElapsedMs:F1} ms.",
    message.MessageId,
    System.Diagnostics.Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds);
```

**Suy nghĩ.** Việc đo giống nhau ở khoảng 50 use case. Copy là sai. Kế thừa một lớp cha buộc mọi handler dính vào nó. Decorator **cùng interface** với thứ nó bọc, nên người gọi không biết có nó.

**Sau** ([TimedHandlers.cs](../../SocialBackEnd/Application/Abstractions/TimedHandlers.cs)):

```csharp
/// <summary>Decorator that measures a command without the handler knowing it.</summary>
public sealed class TimedCommandHandler<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner, ILogger<TimedCommandHandler<TCommand, TResult>> logger) : ICommandHandler<TCommand, TResult>
{
    /// <inheritdoc />
    public Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken = default)
        => UseCaseTimer.MeasureAsync(typeof(TCommand).Name, () => inner.HandleAsync(command, cancellationToken), logger);
}
```

Lúc đăng ký DI, mỗi handler được bọc tự động ([UseCaseDependencyInjection.cs](../../SocialBackEnd/Infrastructure/Extensions/UseCaseDependencyInjection.cs)):

```csharp
services.AddScoped(handler);
services.AddScoped(port, sp => ActivatorUtilities.CreateInstance(sp, closedDecorator, sp.GetRequiredService(handler)));
```

Use case quá 500 ms ghi mức Warning, còn lại mức Debug. Chỉ ghi **tên**, không ghi nội dung, vì request chứa mật khẩu và tin nhắn riêng.

**Đánh đổi.** Khi debug phải bước qua thêm một lớp. Đăng ký bằng reflection chạy lúc khởi động, nên thiếu dependency chỉ lộ lúc chạy. Test `All_handlers_can_be_resolved` bù lại điểm yếu này.

---

<a id="bài-4"></a>
## Bài 4. Lỗi nghiệp vụ là kiểu dữ liệu, không phải chuỗi

**Vấn đề.** Xóa bình luận của người khác trả 500 thay vì 403. Nguyên nhân là một dòng `using`: code dùng nhầm `ForbiddenException` của thư viện **Minio**, middleware không nhận ra nên coi là lỗi lạ.

**Suy nghĩ.** Tầng nghiệp vụ mà import được thư viện lưu file thì sớm muộn cũng nhầm như vậy. Sửa gốc gồm hai phần: có exception riêng của mình, và **cấm** tầng này import Minio (bài 15).

**Sau.** Handler chỉ nói điều gì sai:

```csharp
if (comment.AuthorId != command.UserId) throw new ForbiddenException("Bạn không có quyền xoá bình luận này");
```

Một nơi duy nhất đổi sang mã HTTP ([GlobalExceptionMiddleware.cs](../../SocialBackEnd/Presentation/Middlewares/GlobalExceptionMiddleware.cs)):

```csharp
ForbiddenException forbiddenException => (
    HttpStatusCode.Forbidden,
    ApiResponse<object>.Fail(forbiddenException.Message)),
```

**Đánh đổi.** Exception chậm hơn trả về giá trị, và kiểu trả về không cho thấy lỗi nào có thể xảy ra. Hướng khác là kiểu `Result<T>`. Dự án đã dùng exception ở mọi nơi, nên giữ một cách duy nhất đáng giá hơn. Bù lại, mỗi method ghi rõ `<exception>` trong comment.

---

<a id="bài-5"></a>
## Bài 5. Phiên đăng nhập: một thiết bị, một phiên

**Vấn đề.** Đăng nhập điện thoại, rồi đăng nhập laptop: laptop **không nhận được refresh token**, nên bị đẩy ra khi access token hết hạn.

**Trước:**

```csharp
if (!string.IsNullOrEmpty(existingIpLogin?.RefreshToken))
{
    return new LoginResponse(
        AccessToken: accessToken,
        TokenType: Constant.PrefixAuth,
        PublicId: userPublicId,
        Role: user.Roles.FirstOrDefault()!.ToString() ?? string.Empty
    );
}
```

Code giả định "đã có phiên thì không cần tạo", nhưng phiên đó nằm trong cookie của máy khác.

**Suy nghĩ.** Đọc kỹ phần này còn thấy ba vấn đề bảo mật:

| Vấn đề | Cách sửa |
|---|---|
| Refresh token (sống 1 ngày) dùng được như access token | Mỗi loại có `audience` riêng, nên bên kiểm tra access token từ chối nó |
| Refresh token nằm nguyên văn trong database | Lưu SHA-256; người đọc được database cũng không dùng được |
| Token đặt lại mật khẩu là JWT ký bằng cùng khóa | Thay bằng chuỗi ngẫu nhiên, dùng một lần, sống 2 phút |

**Sau.** Token đúng mục đích ([JwtTokenService.cs](../../SocialBackEnd/Infrastructure/Security/JwtTokenService.cs)):

```csharp
// A different audience per purpose: the bearer handler then refuses a one-day refresh token as an access token.
private string RefreshAudience => $"{_options.Audience}/refresh";

/// <inheritdoc />
public string CreateAccessToken(UserIdentity user) => Create(user, _options.Audience, _options.AccessTokenMinutes);

/// <inheritdoc />
public string CreateRefreshToken(UserIdentity user) => Create(user, RefreshAudience, _options.RefreshTokenMinutes);
```

Tìm phiên bằng chính token ([RefreshAccessToken.cs](../../SocialBackEnd/Application/Features/Auth/Commands/RefreshAccessToken.cs)):

```csharp
// Looked up by the token itself: comparing with "the latest login" would sign out every other device.
if (!await sessions.SessionExistsAsync(int.Parse(refresh.User.UserId), AuthKeys.Hash(command.RefreshToken), cancellationToken))
    throw new UnauthorizedException("Refresh token không khớp với phiên đăng nhập hiện tại.");
```

**Vì sao SHA-256 ở đây mà mật khẩu lại dùng Argon2?** Argon2 cố tình chậm để chống đoán. Token là 256 bit ngẫu nhiên, không thể đoán, nên băm nhanh là đủ.

**Đánh đổi.** Mọi người phải đăng nhập lại **một lần** sau khi triển khai. Bảng phiên có nhiều dòng hơn. Refresh token chưa xoay vòng sau mỗi lần dùng; nên thêm khi cần phát hiện token bị trộm.

---

<a id="bài-6"></a>
## Bài 6. Transactional Outbox: lưu dữ liệu và sự kiện cùng lúc

**Vấn đề.** Tạo bài viết xong thì gửi sự kiện lên Kafka. Nếu server chết hoặc Kafka hỏng **giữa hai bước**, bài đã lưu nhưng không ai được thông báo, và không có gì để gửi lại.

**Trước:**

```csharp
await _unitOfWork.CommitAsync();
// ... server chết ở đây là mất sự kiện ...
await _applicationEventPublisher.PublishArticleCreatedAsync(articleCreatedEvent).WaitAsync(PublishTimeout);
```

**Suy nghĩ.** MySQL và Kafka không có transaction chung. Đảo thứ tự cũng không được: gửi trước rồi lưu thất bại thì thông báo về bài không tồn tại. Lối ra: **chỉ ghi vào một nơi**. Ghi sự kiện vào một bảng MySQL, trong cùng transaction với bài viết. Một tiến trình nền đọc bảng đó và gửi đi.

```mermaid
sequenceDiagram
    participant H as CreateArticleHandler
    participant DB as MySQL
    participant R as OutboxRelayWorker
    participant K as Kafka
    H->>DB: BEGIN, lưu bài viết và sự kiện, COMMIT
    H-->>H: trả lời người dùng
    loop mỗi giây
        R->>DB: lấy sự kiện chưa gửi
        R->>K: gửi
        R->>DB: đánh dấu đã gửi
    end
```

**Sau** ([CreateArticle.cs](../../SocialBackEnd/Application/Features/Articles/Commands/CreateArticle.cs)):

```csharp
await unitOfWork.ExecuteInTransactionAsync(async () =>
{
    await posts.AddAsync(article, cancellationToken);
    // Saved first because the event needs the generated id; both are committed together.
    await unitOfWork.SaveChangesAsync(cancellationToken);
    if (needsReview) outbox.Add(article.Id, new ArticleSubmittedIntegrationEvent(article.Id));
}, cancellationToken);
```

`ExecuteInTransactionAsync` là **Unit of Work**: nhận một đoạn việc, tự commit hoặc rollback, nên không ai quên `RollbackAsync` ([UnitOfWork.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/UnitOfWork.cs)):

```csharp
public async Task ExecuteInTransactionAsync(Func<Task> work, CancellationToken cancellationToken = default)
{
    // Disposing without a commit rolls back.
    await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
    await work();
    await db.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
}
```

Hai chi tiết đáng học:

- **Tải file trước khi mở transaction.** Tải chậm bên trong transaction sẽ giữ kết nối và khóa. MinIO không rollback được, nên khối `catch` xóa file bằng tay (*compensating action*).
- **Relay dừng ở lỗi đầu tiên** thay vì bỏ qua, để giữ thứ tự ([OutboxRelayWorker.cs](../../SocialBackEnd/Infrastructure/Outbox/OutboxRelayWorker.cs)).

**Vì sao không dùng Debezium như trước?** Repo không có cấu hình connector, nên phần đó không chạy lại được từ mã nguồn. Relay là C# thuần và test được.

**Đánh đổi.**

- Trễ thêm tối đa khoảng một giây, và mỗi giây có một truy vấn nhỏ.
- Sự kiện có thể gửi **hai lần** (chết sau khi gửi, trước khi đánh dấu). Bên nhận phải chịu được, xem bài 8.
- Email đặt lại mật khẩu **không** đi qua outbox, vì link là bí mật và không nên nằm trong database.
- Chat không dùng outbox vì tin nhắn nằm ở Cassandra, không chung transaction với MySQL.

---

<a id="bài-7"></a>
## Bài 7. Strategy và Template Method: bỏ `switch` trong consumer

**Vấn đề.** Mỗi loại sự kiện mới phải sửa `KafkaEventConsumer`: thêm `case`, thêm vào danh sách `RepeatableEvents`. Hạ tầng Kafka lẫn với nội dung email.

**Trước:**

```csharp
switch (envelope.EventType)
{
    case nameof(WelcomeEmailRequestedIntegrationEvent):
        {
            // Event yêu cầu gửi email chào mừng/xác thực tài khoản.
            var emailService = scope.ServiceProvider.GetRequiredService<IEmailNotificationService>();
            var payload = DeserializePayload<WelcomeEmailRequestedIntegrationEvent>(envelope);
            var model = new WelcomeEmailModel(payload.Username, payload.VerifyLink);
            await emailService.SendEmailAsync(payload.Email, model, cancellationToken);
            break;
        }
            // ... thêm 4 case, tổng hơn 130 dòng ...
```

**Suy nghĩ.** `switch` theo loại, mỗi nhánh một thuật toán, là dấu hiệu kinh điển của **Strategy**: mỗi nhánh thành một class, chọn class theo khóa. Bước giải mã JSON giống nhau ở mọi nhánh, nên đặt một lần ở lớp cha. Đó là **Template Method**: lớp cha giữ khung, lớp con điền phần khác nhau.

**Sau.** Lớp cha ([IntegrationEventHandler.cs](../../SocialBackEnd/Application/Abstractions/IntegrationEventHandler.cs)):

```csharp
public abstract class IntegrationEventHandler<TEvent> : IIntegrationEventHandler where TEvent : class
{
    /// <inheritdoc />
    public Task HandleAsync(string payload, CancellationToken cancellationToken)
        => HandleAsync(
            JsonSerializer.Deserialize<TEvent>(payload, JsonSerializerOptions.Web)
                ?? throw new JsonException($"The payload of {typeof(TEvent).Name} is empty."),
            cancellationToken);

    /// <summary>Reacts to the event.</summary>
    public abstract Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}
```

Consumer không còn biết sự kiện nào cụ thể ([KafkaEventConsumer.cs](../../SocialBackEnd/Infrastructure/Kafka/KafkaEventConsumer.cs)):

```csharp
private async Task HandleMessageAsync(IntegrationEventEnvelope envelope, CancellationToken cancellationToken)
{
    // Tạo scope mới cho mỗi message để lấy dependency scoped đúng vòng đời.
    using var scope = _serviceScopeFactory.CreateScope();
    var handlers = scope.ServiceProvider.GetKeyedServices<IIntegrationEventHandler>(envelope.EventType).ToList();
    if (handlers.Count == 0) _logger.LogWarning("Unsupported Kafka event type: {EventType}", envelope.EventType);
    foreach (var handler in handlers) await handler.HandleAsync(envelope.Payload, cancellationToken);
}
```

Thêm phản ứng mới là thêm một class. Không sửa file cũ, đúng chữ O trong SOLID.

**Đánh đổi.** Đọc consumer không thấy ngay ai xử lý; phải tìm "các class kế thừa `IntegrationEventHandler<X>`". Nếu chỉ có hai nhánh và không tăng, `switch` vẫn đơn giản hơn. Đổi tên class sự kiện sẽ làm message đang nằm trong Kafka không tìm được handler.

---

<a id="bài-8"></a>
## Bài 8. Fan-out theo lô và Idempotent Consumer

**Vấn đề.** Một message chứa id và email của **mọi** người theo dõi. Tác giả có 1 triệu người theo dõi thì message vượt giới hạn 1 MB của Kafka. Email gửi tuần tự, và Kafka gửi lại message thì mọi người nhận hai email.

**Trước:**

```csharp
FollowerUserIds = post.Author.Followers
    .Select(userFollow => userFollow.FollowerId)
    .ToList(),
EmailUserFollow = post.Author.Followers
    .Select(userFollow => userFollow.Follower.Email)
    .ToList(),
```

**Suy nghĩ.** Message nên nói **chuyện gì xảy ra**, không chở theo dữ liệu có thể đọc lại. Chỉ cần `ArticleId`. Còn danh sách người nhận thì chia nhỏ để nhiều server cùng làm:

```mermaid
flowchart LR
    A[ArticleCreated<br/>chỉ có ArticleId] --> S[SplitFollowers]
    S --> N1[NotifyFollowers<br/>người 1-100]
    S --> N2[NotifyFollowers<br/>người 101-200]
    S --> N3[...]
```

**Sau.** Chia lô ([SplitFollowers.cs](../../SocialBackEnd/Application/Features/Articles/EventHandlers/SplitFollowers.cs)):

```csharp
List<int> slice;
var lastId = 0;
do
{
    slice = await follows.GetFollowerIdsAsync(article.AuthorId, lastId, SliceSize, cancellationToken);
    if (slice.Count == 0) return;
    lastId = slice[^1];
    // The key spreads the slices over the partitions.
    await publisher.PublishAsync(
        new NotifyFollowersIntegrationEvent(integrationEvent.ArticleId, slice), $"{integrationEvent.ArticleId}:{lastId}", cancellationToken);
} while (slice.Count == SliceSize);
```

`NotifyFollowers` gửi thông báo trong app rồi chuyển lô đó cho `EmailFollowers`. Chống trùng cho từng email ([EmailFollowers.cs](../../SocialBackEnd/Application/Features/Articles/EventHandlers/EmailFollowers.cs)):

```csharp
// Claimed before sending: after a crash in between one email is missing, which annoys less than a second copy.
var claim = $"email:article:{articleId}:{user.Id}";
try
{
    if (await guard.ClaimAsync(claim, "1", RememberSent) is not null) return;
    try
    {
        await emails.SendEmailAsync(user.Email, model, token);
    }
    catch
    {
        await guard.ReleaseAsync(claim);
        throw;
    }
}
catch (Exception ex) when (!token.IsCancellationRequested)
{
    errors.Add(ex);
}
```

`ClaimAsync` là lệnh Redis `SET key value NX`: chỉ người đầu tiên thành công. Gửi lỗi thì trả lại quyền. Lần chạy lại chỉ gửi cho những người còn thiếu.

**Giữ quyền trước hay sau khi gửi?** Không có cách nào hoàn hảo, vì email và Redis không chung transaction:

- Giữ **trước**: chết ở giữa thì thiếu một email.
- Giữ **sau**: chết ở giữa thì có người nhận hai email.

Ở đây thiếu một email thông báo ít phiền hơn. Nếu là email hóa đơn thì chọn ngược lại.

**Đánh đổi.** Nhiều message hơn, và thêm một lệnh Redis cho mỗi email. Thông báo trong app chống trùng bằng truy vấn MySQL vì dữ liệu đã nằm ở đó.

---

<a id="bài-9"></a>
## Bài 9. Bulkhead: việc chậm không chặn việc nhanh

**Vấn đề.** Consumer xử lý từng message. Kiểm duyệt AI mất vài giây, gửi 100 email cũng vậy. Nếu nằm chung hàng, preview chat và thông báo bình luận phải chờ.

**Suy nghĩ.** Tên gọi lấy từ vách ngăn của tàu: một khoang ngập nước thì các khoang khác vẫn khô. Chia thành năm làn, mỗi làn có luồng riêng: `Fast`, `Background` (kiểm duyệt, quét virus), `AccountEmail` (chào mừng, quên mật khẩu) `MassEmail` (báo cho follower) và `ChatSearch` (chép tin nhắn vào Elasticsearch).

**Sau** ([KafkaEventConsumer.cs](../../SocialBackEnd/Infrastructure/Kafka/KafkaEventConsumer.cs)):

```csharp
public static string[] TopicsOf(KafkaLane lane, KafkaTopicOptions topics) => lane switch
{
    KafkaLane.Fast => [topics.DomainEvents, topics.CommentCreate, topics.ChatMessageSent],
    KafkaLane.Background => [topics.Background],
    KafkaLane.AccountEmail => [topics.Notification],
    KafkaLane.MassEmail => [topics.MassEmail],
    KafkaLane.ChatSearch => [topics.ChatMessageSent],
    _ => throw new ArgumentOutOfRangeException(nameof(lane))
};
```

Bản đầu chỉ có hai làn, và email nằm chung với kiểm duyệt. Khi máy chủ thư hỏng, bài mới phải chờ gần một phút mới được duyệt. Số đo ở [bài 18](#bài-18).

**Bẫy khi tách làn:** consumer group mới bắt đầu đọc từ message **cũ nhất** còn lưu. Nếu `AccountEmail` dùng group mới, mọi email chào mừng và quên mật khẩu còn trong Kafka sẽ được gửi lại. Vì vậy nó dùng chung group với làn `Fast`, làn đã đọc topic này trước đó.

Sự kiện nào vào làn chậm do publisher quyết định ([KafkaEventPublisher.cs](../../SocialBackEnd/Infrastructure/Kafka/KafkaEventPublisher.cs)). Năm làn là năm đối tượng của **cùng một class**:

```csharp
// Registered by hand: AddHostedService keeps only one instance per class.
foreach (var lane in Enum.GetValues<KafkaLane>())
    services.AddSingleton<IHostedService>(sp => ActivatorUtilities.CreateInstance<KafkaEventConsumer>(sp, lane));
```

`AddHostedService` bỏ qua lần đăng ký thứ hai của cùng một kiểu, nên phải đăng ký bằng tay. Đây là lỗi âm thầm dễ gặp.

**Một topic, hai làn.** `ChatMessageSent` cần hai việc: cập nhật preview (nhanh) và chép vào Elasticsearch (có thể treo). Trước đây một handler làm cả hai, nên Elasticsearch treo thì thông báo bình luận cũng phải chờ. Giờ tách thành `UpdateInboxPreview` và `IndexChatMessage`, mỗi handler một làn. Hai làn cùng đọc một topic nhưng khác consumer group, nên Kafka giao mỗi tin cho **cả hai** và nhớ vị trí riêng của từng group:

```csharp
public static bool Handles(KafkaLane lane, Type handler)
    => (lane == KafkaLane.ChatSearch) == (handler == typeof(IndexChatMessage));
```

Email follower thì dùng topic riêng, vì đó là một sự kiện mới. Ở đây sự kiện giữ nguyên, chỉ thêm người đọc, nên thêm topic là gửi Kafka hai lần cho cùng một nội dung.

Group mới cũng đọc lại mọi tin chat còn lưu. Khác với email, việc này vô hại: Elasticsearch bỏ qua phiên bản nó đã có, và tin từng bị sót được bù lại.

| Elasticsearch treo, gửi 10 tin chat rồi một sự kiện khác (máy dev, Kafka thật) | Trước | Sau |
|---|---|---|
| Làn `Fast` bị giữ mỗi tin | 60 giây | không bị giữ |
| Sự kiện khác được xử lý | sau hơn 3 phút (dừng đo) | sau khoảng 1 giây |

Con số 60 giây cũng là một bài học: code đã đặt giới hạn 5 giây cho từng lời gọi, nhưng thư viện tự gọi kiểm tra server trước và dùng giới hạn mặc định. Vì vậy giới hạn giờ đặt ở `ConnectionSettings`, áp dụng cho mọi lời gọi.

**Server hỏng khác với tin hỏng.** Thử 3 lần rồi đưa vào dead-letter là đúng với một tin bị lỗi. Nhưng khi Elasticsearch ngừng một giờ thì **mọi** tin đều lỗi, và dead-letter đầy tin không có gì sai. Vì vậy adapter phân biệt hai trường hợp:

| Lỗi | Exception | Consumer làm gì |
|---|---|---|
| Không kết nối được, hết giờ, đầy ổ đĩa (403, 429), lỗi 5xx | `ServiceUnavailableException` | Chờ 10 giây rồi đọc lại **đúng tin đó** |
| Elasticsearch từ chối nội dung | Loại khác | Thử 3 lần rồi vào dead-letter |

```csharp
catch (ServiceUnavailableException ex)
{
    Task.Delay(UnavailableDelay, stoppingToken).GetAwaiter().GetResult();
    consumer.Seek(result.TopicPartitionOffset);
    continue;
}
```

Kafka vốn đã là một hàng đợi bền, nên để tin nằm ở đó thay vì chép sang nơi khác. Dùng `Seek` rồi đọc lại, không lặp tại chỗ, vì Kafka loại consumer không đọc gì trong 5 phút. Chỉ làm được vậy vì `ChatSearch` có làn riêng: ở làn chung, chờ như thế sẽ chặn mọi việc khác.

Các tin thật sự vào dead-letter thì admin phát lại bằng `POST api/DeadLetter/replay` sau khi sửa xong nguyên nhân ([KafkaDeadLetterReplay.cs](../../SocialBackEnd/Infrastructure/Kafka/KafkaDeadLetterReplay.cs)). Mỗi lần gọi chỉ đọc tới điểm cuối **tại lúc bắt đầu**. Nếu không, tin vẫn lỗi sẽ quay lại dead-letter và vòng lặp không bao giờ dừng.

Khi Kafka cũng hỏng, backend tự làm hai việc này. `ChatMessageSideEffectWorker` cũng chia hai vòng lặp, nên preview không chờ Elasticsearch. Phần tìm kiếm nằm trong bộ nhớ, tối đa 10.000 tin, và mất nếu server khởi động lại đúng lúc đó.

**Đánh đổi.** Mỗi làn thêm một luồng và một kết nối Kafka. Hai sự kiện ở hai làn không còn thứ tự với nhau. Muốn xử lý nhanh hơn thì tăng partition và số server; một consumer vẫn làm từng message một.

---

<a id="bài-10"></a>
## Bài 10. Kiểm duyệt nền: đừng bắt người dùng chờ AI

**Vấn đề.** Tạo bình luận gọi Gemini ngay trong request: chậm vài giây, và Gemini hỏng thì không ai bình luận được. Với bài viết, đoạn kiểm duyệt đã bị **comment lại**, nên bài không được kiểm duyệt.

**Trước:**

```csharp
// var validateArticle = await _geminiArticlePort.ValidateArticle(articleValidateParam);

// if (!validateArticle)
// {
//     _logger.LogInformation($"value of validate: {validateArticle}");
//     return Constant.ResponseStatusArticle.BadParamOfArticle;
// }
```

**Suy nghĩ.** Người dùng cần biết "đã nhận", không cần chờ kết quả. Vậy lưu với trạng thái **chờ duyệt**, trả lời ngay, và kiểm duyệt ở làn chậm. Chỉ tác giả thấy nội dung đang chờ.

```mermaid
stateDiagram-v2
    [*] --> Draft
    [*] --> PendingReview: đăng
    Draft --> PendingReview: đăng
    PendingReview --> Published: AI duyệt
    PendingReview --> RemovedByModerator: AI từ chối
    Published --> PendingReview: tác giả sửa nội dung
    Published --> HiddenByAuthor: tác giả ẩn
```

**Sau.** Quy tắc chuyển trạng thái nằm trong chính entity, không rải ở nhiều handler ([Post.cs](../../SocialBackEnd/Domain/Entities/Post.cs)):

```csharp
public bool RequestStatus(PostStatus requested, bool contentChanged)
{
    if (Status == PostStatus.RemovedByModerator) throw new ForbiddenException("Bài viết đã bị gỡ nên không thể chỉnh sửa.");
    // While waiting, the author's last wish is still "published".
    if (requested == PostStatus.PendingReview) requested = PostStatus.Published;
    if (requested == PostStatus.Locked && Status == PostStatus.Locked) return false;
    if (requested is not (PostStatus.Draft or PostStatus.Published or PostStatus.HiddenByAuthor))
        throw new ValidationException("Trạng thái bài viết không hợp lệ.");

    if (requested == PostStatus.Published && !contentChanged && Status == PostStatus.Published) return false;
    // Articles from before this column was used: without it an edit would be announced as a new article.
    if (Status == PostStatus.Published) PublishedAtUtc ??= CreatedAtUtc;
    Status = requested == PostStatus.Published ? PostStatus.PendingReview : requested;
    return Status == PostStatus.PendingReview;
}
```

**Bẫy tranh chấp.** AI đang đọc bản cũ thì tác giả sửa thành nội dung xấu. Nếu kết quả "đạt" được áp dụng, nội dung xấu lên trang. Cách chặn: chỉ áp dụng khi bài **chưa đổi** kể từ lúc đọc, kiểm tra và ghi trong một câu lệnh ([PostRepository.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/PostRepository.cs)):

```csharp
public async Task<bool> TryDecideAsync(int articleId, DateTime? readUpdatedAtUtc, PostStatus status, DateTime? publishedAtUtc, CancellationToken cancellationToken = default)
    // Check and change in one statement, so an edit cannot slip in between.
    => await DbContext.Posts
        .Where(x => x.Id == articleId && x.Status == PostStatus.PendingReview && x.UpdatedAtUtc == readUpdatedAtUtc)
        .ExecuteUpdateAsync(set => set
            .SetProperty(x => x.Status, status)
            .SetProperty(x => x.PublishedAtUtc, publishedAtUtc), cancellationToken) > 0;
```

Test `Edit_during_the_check_is_checked_again` dựng lại đúng tình huống này.

**Chiều ngược lại cũng có bẫy.** Tác giả mở bài đang chờ duyệt và tải thêm ảnh; trong lúc tải, AI duyệt xong bản cũ. EF Core chỉ ghi các cột **đã đổi so với lúc đọc**. Trạng thái lúc đọc là "chờ duyệt", lúc lưu cũng là "chờ duyệt", nên EF bỏ qua cột đó, và bản mới thừa hưởng "đã duyệt" của bản cũ. Vì vậy khi cần duyệt lại phải ép ghi cột trạng thái:

```csharp
public void KeepPending(Post article) => DbContext.Entry(article).Property(x => x.Status).IsModified = true;
```

Lỗi này lọt qua lần viết đầu và chỉ lộ ra khi review lại bằng câu hỏi "nếu việc kia xen vào giữa lúc đọc và lúc ghi thì sao?". Test `Approval_during_an_edit_does_not_publish_the_edit` giữ cho nó không quay lại.

**Null Object.** Máy dev không có khóa Gemini thì đặt `Moderation:Enabled=false`. DI đưa vào [DisabledContentModerator.cs](../../SocialBackEnd/Infrastructure/Gemini/DisabledContentModerator.cs), luôn trả "đạt". Handler không cần `if (enabled)`.

**Đánh đổi.**

- Bài hiện với người khác chậm vài giây. Giao diện phải báo "Đang kiểm duyệt", nếu không người dùng tưởng đăng lỗi.
- AI hỏng thì nội dung **nằm chờ**, thử lại 3 lần rồi vào dead-letter. Mình chọn an toàn thay vì tự duyệt. Người vận hành phải theo dõi topic dead-letter.
- Mỗi bài viết giờ tốn một lần gọi Gemini. Video chưa được kiểm tra.

---

<a id="bài-11"></a>
## Bài 11. Read model và keyset pagination

**Vấn đề.** Bảng tin nạp **toàn bộ** bình luận và cảm xúc của mỗi bài chỉ để đếm:

```csharp
    CountComment = x.Comments.Count,
    CountReact = x.Reactions.Count
```

20 bài, mỗi bài 5.000 bình luận, là 100.000 dòng cho một lần mở trang. Bản nháp của người khác cũng lọt vào bảng tin.

**Suy nghĩ.** Entity phục vụ việc **ghi**. Màn hình cần hình dạng khác: vài cột và hai con số. Đây là nửa "Q" của CQRS: tạo một hình dạng riêng để đọc và để database đếm.

**Sau** ([ArticleReadStore.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/ArticleReadStore.cs)):

```csharp
private static readonly Expression<Func<Post, ArticleRow>> ToRow = x => new ArticleRow(
    x.Id, x.AuthorId, x.Author.PublicId, x.Author.DisplayName, x.Author.ProfileImageUrl,
    x.Title, x.Body, x.Status, x.CreatedAtUtc,
    x.Attachments.OrderBy(a => a.Id).Select(a => a.FilePath).ToList(),
    x.Comments.Count(c => c.Status == CommentStatus.Published || c.Status == CommentStatus.Locked),
    x.Reactions.Count);
```

**Phân trang.** `OFFSET 10000 LIMIT 20` bắt database đọc rồi bỏ 10.000 dòng. Thêm nữa, có bài mới chen vào giữa hai lần tải thì trang 2 lặp lại bài của trang 1. **Keyset** nhớ bài cuối cùng đã thấy:

```csharp
=> await (beforeId is { } id ? Visible.Where(x => x.Id < id) : Visible)
    .OrderByDescending(x => x.Id)
    .Take(take)
    .Select(ToRow)
    .ToListAsync(cancellationToken);
```

Id tăng dần và là khóa chính, nên database nhảy thẳng tới vị trí. Không cần thêm index.

**Đánh đổi.** Không nhảy được tới "trang 57", chỉ có "tải thêm". Hợp với bảng tin, không hợp với bảng quản trị. Danh sách bình luận vẫn dùng số trang vì số lượng nhỏ. Client cũ gọi `page=2` nhận lỗi 400 có hướng dẫn, thay vì nhận lại trang 1 mãi mãi.

---

<a id="bài-12"></a>
## Bài 12. Cache-aside bằng Decorator

**Vấn đề.** Trang đầu bảng tin giống nhau với mọi người, nhưng mỗi lượt mở đều truy vấn MySQL.

**Suy nghĩ.** Ba câu phải trả lời **trước** khi cache:

1. *Dữ liệu có riêng tư không?* Chỉ cache phần chung. Quyền sửa và bài đang chờ duyệt tính riêng cho từng người, sau khi lấy từ cache.
2. *Khi nào cũ?* Xóa cache khi có bài được duyệt, sửa hoặc xóa.
3. *Cache hỏng thì sao?* Đọc thẳng database. Trang chậm hơn, nhưng không lỗi.

**Sau.** Vẫn là Decorator như bài 3, nên handler không biết có Redis ([CachedArticleReadStore.cs](../../SocialBackEnd/Infrastructure/cache/CachedArticleReadStore.cs)):

```csharp
public async Task<IReadOnlyList<ArticleRow>> GetPublishedAsync(int? beforeId, int take, CancellationToken cancellationToken = default)
{
    if (beforeId is not null || take > CachedRows) return await inner.GetPublishedAsync(beforeId, take, cancellationToken);

    List<ArticleRow>? rows = null;
    await TryAsync(async () => rows = await cache.GetAsync<List<ArticleRow>>(FirstPageKey, cancellationToken));
    if (rows is null)
    {
        rows = [.. await inner.GetPublishedAsync(null, CachedRows, cancellationToken)];
        await TryAsync(() => cache.SetAsync(FirstPageKey, rows, Lifetime, cancellationToken));
    }

    return rows.Take(take).ToList();
}
```

**Vì sao vẫn cần hạn 30 giây khi đã xóa chủ động?** Có một khe hở: người A đọc database, người B sửa bài và xóa cache, rồi A mới ghi bản cũ vào cache. Hạn ngắn giới hạn thiệt hại ở 30 giây.

**Đánh đổi.** Số bình luận và cảm xúc trên bảng tin có thể trễ tối đa 30 giây. Chỉ sửa, xóa hoặc duyệt **bài viết** mới xóa cache; nếu mỗi bình luận cũng xóa thì lúc đông người cache gần như không được dùng. Chỉ trang đầu được cache, vì gần như ai cũng đọc nó.

---

<a id="bài-13"></a>
## Bài 13. Trạng thái dùng chung: optimistic locking và Memento

**Vấn đề.** Cuộc gọi nằm trong bộ nhớ của một server. Thêm server thứ hai: An gọi qua server 1, Bình nhận ở server 2 và thấy "cuộc gọi đã kết thúc". Khởi động lại là mất mọi cuộc gọi.

**Trước:**

```csharp
public T Use<T>(Func<Dictionary<Guid, CallSession>, T> action)
{
    lock (_gate)
    {
        var result = action(_calls);
        foreach (var call in _calls.Values.Where(x => x.IsEnded).ToArray()) _calls.Remove(call.Id);
        return result;
    }
}
```

`lock` chỉ có tác dụng trong một tiến trình.

**Suy nghĩ.** Hai cách để nhiều server cùng sửa một dữ liệu:

- **Khóa bi quan**: giữ khóa phân tán rồi mới sửa. Server giữ khóa mà chết thì phải chờ hết hạn.
- **Khóa lạc quan**: cứ sửa, lúc ghi kiểm tra xem có ai sửa trước không. Có thì làm lại.

Va chạm ở cuộc gọi hiếm và thao tác ngắn, nên lạc quan hợp hơn.

**Sau** ([RedisCallRegistry.cs](../../SocialBackEnd/Infrastructure/Call/RedisCallRegistry.cs)):

```csharp
var before = await database.StringGetAsync(Key);
var calls = Read(before);
var result = action(calls);
var after = JsonSerializer.Serialize(calls.Values.Where(x => !x.IsEnded).Select(x => x.ToSnapshot()));
// Most uses only look; they need no write and cannot collide.
if (after == (before.IsNull ? "[]" : before.ToString())) return result;

var transaction = database.CreateTransaction();
transaction.AddCondition(before.IsNull ? Condition.KeyNotExists(Key) : Condition.StringEqual(Key, before));
_ = transaction.StringSetAsync(Key, after, Lifetime);
if (await transaction.ExecuteAsync()) return result;
```

Vì `action` có thể chạy lại, nó **chỉ được sửa dữ liệu cuộc gọi**. Gửi SignalR hay ghi nhật ký phải nằm ngoài. Quy tắc này ghi trong comment của port [ICallRegistry.cs](../../SocialBackEnd/Application/Ports/Outbound/Call/ICallRegistry.cs).

**Memento.** `CallSession` giữ trạng thái trong field private. Để lưu xuống Redis mà không mở các field cho mọi người, nó tự xuất và nhận một bản chụp `CallSnapshot` ([CallSession.cs](../../SocialBackEnd/Domain/Entities/CallSession.cs)):

```csharp
/// <summary>Returns the complete state for storage (Memento), so nobody else needs access to the private fields.</summary>
public CallSnapshot ToSnapshot() => new(
    Id, ConversationKey, IsDirect, IsVideo, CallerUserId, StartedAtUtc, AnsweredAtUtc,
    new(_participants), new(_offlineSince), new(_mediaSessions), new(_mediaLostSince));
```

**Đánh đổi.** Redis hỏng thì không gọi được (gọi trong bộ nhớ thì vẫn được). Mọi cuộc gọi nằm chung một key, đủ cho vài trăm cuộc gọi cùng lúc; nhiều hơn thì tách mỗi cuộc gọi một key. Điểm này được ghi bằng comment `shortcut:` ngay trong code.

---

<a id="bài-14"></a>
## Bài 14. Giới hạn tốc độ: đếm đúng đối tượng

**Vấn đề.** REST có khai báo giới hạn 100 request/phút nhưng chưa bật. Nếu bật nguyên trạng, **cả hệ thống** dùng chung một bộ đếm, và một script có thể khóa mọi người. Giới hạn của chat thì đếm theo từng server.

**Trước:**

```csharp
options.AddFixedWindowLimiter("api",
    limiterOptions =>
    {
        limiterOptions.PermitLimit = 100; // Số lượng request tối đa trong một window
        limiterOptions.Window = TimeSpan.FromMinutes(1); // Thời gian của một window
        limiterOptions.QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst; // Xử lý request theo thứ tự đến
        limiterOptions.QueueLimit = 0; // Không cho phép xếp hàng, trả về lỗi ngay khi vượt quá giới hạn
    });
```

**Suy nghĩ.** Câu hỏi đầu tiên không phải "bao nhiêu" mà là "đếm **ai**". Đã đăng nhập thì đếm theo người dùng, chưa thì theo địa chỉ IP ([RateLimitExtensions.cs](../../SocialBackEnd/Presentation/Extensions/RateLimitExtensions.cs)):

```csharp
public static string GetPartition(HttpContext context)
    => context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId
        ? $"user:{userId}"
        : $"ip:{context.Connection.RemoteIpAddress}";
```

Vì cần biết người dùng, `UseRateLimiter` phải đứng **sau** `UseAuthentication`.

**Token bucket cho chat.** Mỗi người có một xô 20 lượt, đầy lại 1 lượt mỗi giây: gõ dồn vài tin thì được, gửi liên tục thì không. Đọc, tính, ghi phải là một bước, nếu không hai request song song cùng tiêu một lượt. Redis chạy script Lua như một bước duy nhất ([RedisChatRateLimiter.cs](../../SocialBackEnd/Infrastructure/chat/RedisChatRateLimiter.cs)):

```lua
tokens = math.min(burst, tokens + math.max(0, now - at) * per_second / 1000)
local allowed = tokens >= 1
if allowed then tokens = tokens - 1 end
redis.call('HSET', KEYS[1], 'tokens', tostring(tokens), 'at', now)
```

**Đánh đổi.** Redis hỏng thì **cho qua** (*fail open*), vì được chat quan trọng hơn chặn spam. Nếu là giới hạn số lần nhập mật khẩu thì nên cân nhắc ngược lại. Giới hạn REST vẫn đếm theo từng server, đủ để chặn lạm dụng và không tốn lệnh Redis cho mỗi request.

---

<a id="bài-15"></a>
## Bài 15. Fitness function: để máy giữ kiến trúc

**Vấn đề.** Lỗi ở bài 4 xảy ra vì không có gì ngăn tầng Application import Minio. Tài liệu không ngăn được, review thì có lúc sót.

**Sau.** Một test đọc mã nguồn và báo lỗi khi tầng trong biết tầng ngoài ([ArchitectureTests.cs](../../SocialBackEnd.Tests/ArchitectureTests.cs)):

```csharp
public void Inner_layers_do_not_depend_on_outer_ones()
{
    var offenders = new[] { "Application", "Domain" }
        .SelectMany(layer => Directory.EnumerateFiles(Path.Combine(Root, layer), "*.cs", SearchOption.AllDirectories))
        .Where(file => ForbiddenUsing().IsMatch(File.ReadAllText(file)))
        .Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/'));

    Assert.Empty(offenders);
}
```

**Cách áp dụng vào code cũ.** Lúc đầu test có danh sách ngoại lệ gồm 5 file chưa sửa. Danh sách chỉ được ngắn đi, và giờ đã về 0. Đây là cách đưa luật mới vào dự án cũ mà không phải sửa tất cả trong một lần.

**Đánh đổi.** Test dựa trên regex, không hiểu cú pháp C#. Hướng chặt hơn là tách thành nhiều project để trình biên dịch chặn, nhưng phải di chuyển gần hết file.

---

<a id="bài-16"></a>
## Bài 16. Quét virus nền: cách ly trước, công bố sau

**Vấn đề.** Người dùng tải tệp lên ở bốn chỗ: bài viết, bình luận, ảnh đại diện, ảnh chat. Không chỗ nào kiểm tra virus. Quét ngay trong request thì an toàn, nhưng người dùng phải chờ thêm, và máy quét hỏng thì không ai đăng được gì.

**Trước**, trong `UpdateProfile`: ảnh vừa tải lên được dùng ngay.

```csharp
replacedImage = user.ProfileImageUrl;
user.ProfileImageUrl = await media.SaveUserProfileImageAsync(user.Id, image, cancellationToken);
```

**Suy nghĩ.** Quét nền nghĩa là có một khoảng thời gian tệp đã lưu mà chưa biết sạch hay không. Câu hỏi quan trọng nhất là **ai thấy tệp trong khoảng đó**. Có hai cách:

- *Hiện ngay, gỡ sau nếu nhiễm:* nhanh, nhưng người nhận có thể đã mở tệp.
- *Cách ly (quarantine), hiện khi sạch:* chậm một chút, nhưng không ai khác nhận tệp chưa quét.

Dự án chọn cách ly. Mỗi loại tệp dùng lại cơ chế ẩn phù hợp với nó:

| Tệp | Đang quét thì ẩn nhờ | Khi sạch | Khi nhiễm |
|---|---|---|---|
| Bài viết, bình luận | Trạng thái `PendingReview` có sẵn ([bài 10](#bài-10)) | Sang bước kiểm duyệt AI | Từ chối cả bài, xóa tệp, báo lý do |
| Ảnh đại diện | Ảnh cũ vẫn được dùng | Thay ảnh, xóa ảnh cũ | Giữ ảnh cũ, xóa tệp, báo người dùng |
| Ảnh chat | Tin đến ngay, ảnh không có link | Gửi link qua SignalR | Ô ảnh ghi "bị chặn", xóa tệp |

```mermaid
flowchart LR
    U[Người dùng] -->|tải lên| H[Handler]
    H --> M[(MinIO<br/>chưa ai thấy)]
    H -->|cùng transaction| O[(Outbox)]
    H -->|trả lời ngay| U
    O --> K[[Kafka<br/>làn Background]] --> E[Event handler]
    E --> F[FileScanner]
    F --> M
    F --> V[IVirusScanner] -.-> C[ClamAV]
    E -->|sạch| P[Công bố]
    E -->|nhiễm| X[Xóa và báo]
```

**Sau, bước 1: port chỉ nói điều nghiệp vụ cần** ([IVirusScanner.cs](../../SocialBackEnd/Application/Ports/Outbound/IVirusScanner.cs)).

```csharp
/// <summary>Returns the name of the malware, or null when the file is clean.</summary>
/// <exception cref="Exception">No verdict could be reached. The file must stay hidden and be scanned again.</exception>
Task<string?> FindVirusAsync(Stream content, CancellationToken cancellationToken = default);
```

Có **ba** kết quả, không phải hai: sạch, nhiễm, và *không biết*. "Không biết" là exception, nên không ai lỡ tay coi nó là sạch. Nguyên tắc này gọi là *fail closed*.

**Bước 2: adapter** ([ClamAvVirusScanner.cs](../../SocialBackEnd/Infrastructure/ClamAv/ClamAvVirusScanner.cs)). Giao thức `INSTREAM` của ClamAV chỉ gồm các khối "độ dài + dữ liệu", nên không cần thêm thư viện. Phần đáng đọc là cách hiểu câu trả lời: chỉ đúng chữ `OK` mới là sạch.

```csharp
if (reply == prefix + "OK") return null;
return reply.StartsWith(prefix, StringComparison.Ordinal) && reply.EndsWith(found, StringComparison.Ordinal)
    ? reply[prefix.Length..^found.Length]
    : throw new InvalidOperationException($"ClamAV gave no verdict: \"{reply}\".");
```

Nếu viết "không chứa `FOUND` là sạch", một tệp quá lớn (ClamAV trả `size limit exceeded`) sẽ lọt qua.

**Bước 3: chạy nền, và chịu được chạy lại** ([CheckProfileImage.cs](../../SocialBackEnd/Application/Features/Users/EventHandlers/CheckProfileImage.cs)).

```csharp
// A repeated event finds the image in use, or already deleted as infected.
if (user is null || user.ProfileImageUrl == upload.ObjectKey || !await media.FileExistsAsync(upload.ObjectKey, cancellationToken)) return;
```

Không cần viết `BackgroundService` mới. Consumer Kafka làn Background ([bài 9](#bài-9)) đã là một `BackgroundService`, có sẵn thử lại, dead-letter và chạy được trên nhiều server.

**Bước 4: ảnh chat, hai database không chung transaction.** Tin nhắn ở Cassandra, outbox ở MySQL. Phải chọn ghi bên nào trước, bằng câu hỏi "chết ở giữa thì sao?":

- Ghi tin trước: tin có ảnh nhưng không có sự kiện quét, ảnh **bị ẩn mãi**.
- Ghi sự kiện trước: có sự kiện nhưng không có tin, handler thử vài lần rồi bỏ. **Vô hại**, nên chọn cách này ([SendMessage.cs](../../SocialBackEnd/Application/Features/Chat/Commands/SendMessage.cs)).

Trạng thái quét nằm ngay trong key lưu cùng tin: `unchecked:chat/1/a.png`, rồi thành `chat/1/a.png` hoặc `blocked:chat/1/a.png` ([ChatImageKey.cs](../../SocialBackEnd/Application/Features/Chat/ChatImageKey.cs)). Nhờ vậy không cần thêm cột, đọc một trang tin không tốn thêm truy vấn, và ảnh cũ tự động được coi là đã kiểm tra.

**Bẫy tranh chấp.** Người gửi sửa chữ đúng lúc máy quét vừa xong. Nếu câu lệnh sửa ghi lại cả danh sách ảnh đã đọc từ trước, ảnh quay về "đang kiểm tra" mãi mãi. Vì vậy sửa chữ chỉ ghi chữ, quét ảnh chỉ ghi ảnh. Test `Edit_does_not_undo_a_scan_that_finished_meanwhile` giữ điều này.

### Hai lỗi chỉ lộ ra khi chạy với dịch vụ thật

Toàn bộ test đều xanh, nhưng chạy thử với MySQL và Cassandra thật thì gặp hai lỗi 500:

| Lỗi | Nguyên nhân | Vì sao test không thấy |
|---|---|---|
| Bình luận có tệp không lưu được | Model cho `Attachments.PostId` để trống, nhưng bảng do migration tạo thì không | Test tạo bảng **từ model** (`EnsureCreated`), không chạy migration |
| Tin nhắn chỉ có chữ không lưu được | Driver Cassandra không nhận `Unset` cho cột kiểu `list` | Test thay Cassandra bằng bộ nhớ |

Bài học: bản thay thế (SQLite, bộ nhớ) chỉ kiểm tra được **logic của mình**, không kiểm tra được **giả định của mình về hệ thống khác**. Mỗi adapter cần ít nhất một test chạy với hệ thống thật. Giờ test MySQL chạy đúng các migration, và có [CassandraChatMessageStoreTests.cs](../../SocialBackEnd.Tests/CassandraChatMessageStoreTests.cs).

**Đánh đổi.**

- ClamAV tốn khoảng 1,1 GB RAM, và gấp đôi trong lúc nạp mẫu virus mới. Máy dev có thể đặt `VirusScan:Enabled=false`; khi đó **mọi tệp được coi là sạch**, nên không dùng ở môi trường thật.
- ClamAV hỏng thì tệp nằm ẩn. Adapter chờ kết nối tối đa 1 phút, consumer thử 3 lần rồi đưa vào dead-letter. Trong lúc chờ, các việc khác ở làn Background cũng chậm theo, và sự kiện trong dead-letter phải phát lại bằng tay.
- Bài nháp chưa được quét cho tới khi đăng. Trước đó giao diện chỉ hiện tệp cho tác giả.
- Tệp được tải từ MinIO hai lần: để quét và để AI xem ảnh. Chấp nhận, vì đây là việc nền.
- Quét virus chỉ tìm mẫu **đã biết**. Nó không thay cho kiểm tra loại tệp hay giới hạn dung lượng.

**Keyword:** quarantine, fail closed, ClamAV INSTREAM, EICAR test file, dual write problem, test double

---

<a id="bài-17"></a>
## Bài 17. Hai việc cùng lúc: single-flight và ràng buộc ở database

**Vấn đề.** Ba lỗi trông không liên quan, nhưng cùng một gốc: code chỉ đúng khi mọi việc xảy ra **lần lượt**.

| Người dùng thấy | Việc xảy ra cùng lúc |
|---|---|
| Tự bị đăng xuất | Hai request cùng gặp token hết hạn |
| Bình luận của mình biến thành của người khác | Bình luận của hai người cùng được duyệt |
| Một người có hai cảm xúc trên một bài (nếu làm sơ sài) | Bấm đúp |

**Bước 1: single-flight cho token.** Trước đây request thứ hai cũng xin làm mới, nhưng gửi token **vừa được thay**. Backend trả "chưa hết hạn", và frontend hiểu là phiên đã chết nên xóa token.

Sau ([http-client.ts](../../../SocialFrontend/social-tech-fe/src/shared/api/http-client.ts)):

```ts
const current = tokenStorage.get();
if (current && current !== refusedToken) return current;
if (!refusedToken) return null;

pendingRefresh ??= requestAccessToken(refusedToken).finally(() => {
    pendingRefresh = null;
});
return pendingRefresh;
```

Hai câu hỏi trước khi làm mới: *"có ai thay token rồi không?"* thì dùng luôn token đó; *"có ai đang xin không?"* thì chờ chung kết quả. Backend cũng bỏ luật "phải hết hạn mới được đổi": luật đó không chặn được kẻ xấu, vì họ vẫn cần refresh token, mà chỉ phạt người mở hai tab.

Chỉ lỗi **401** mới xóa token. Trước đây server sập (503) cũng làm mọi người bị đăng xuất.

**Bước 2: nhận diện bằng id, không bằng thứ tự.** Bình luận tạm được thay bằng "sự kiện kế tiếp", mà sự kiện đó có thể là của người khác. Giờ bình luận tạm nhận id từ kết quả của **chính request đã tạo ra nó** ([use-article-comments.ts](../../../SocialFrontend/social-tech-fe/src/features/articles/components/comment-article/use-article-comments.ts)). Sự kiện đến trước hay sau kết quả đều đúng.

Hai màn hình từng chép cùng 150 dòng xử lý này, nên lỗi cũng có hai bản. Giờ cả hai dùng chung một hook.

**Bước 3: để database giữ luật "mỗi người một cảm xúc".** Kiểm tra rồi mới thêm là không đủ: hai request có thể cùng kiểm tra thấy "chưa có". Unique index `(PostId, UserId)` chặn được; request thua đổi sang cập nhật ([PostRepository.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/PostRepository.cs)):

```csharp
catch (DbUpdateException)
{
    // A second click was faster and inserted the row.
    if (await ReplaceAsync() == 0) throw;
}
```

Thử 20 request cùng lúc trên MySQL: tất cả trả 200, database có đúng một dòng.

**Vì sao lỗi luồng không bị test phát hiện?** Backend có API theo dõi và test của nó xanh, nhưng API nhận id số mà hồ sơ luôn giấu (`id = 0`), và không có nút nào gọi nó. Từng phần đúng, cả luồng thì đứt. Với luồng chính, hãy đi thử từ nút bấm tới database ít nhất một lần.

**Đánh đổi.**

- Tổng cảm xúc trên bảng tin có thể trễ tới 30 giây. Xóa cache mỗi lần ai đó bấm "Like" thì cache gần như vô dụng.
- Danh sách bình luận là một dãy phẳng có ghi "Trả lời X", không phải cây. Phân trang và đếm đơn giản, đổi lại khó theo dõi một cuộc trao đổi dài.
- Đổi token chưa hết hạn được phép, nên mỗi phiên có thể có vài access token cùng sống.

**Keyword:** single-flight, race condition, unique constraint, upsert, optimistic UI, reconciliation

---

<a id="bài-18"></a>
## Bài 18. Tối ưu: đo trước, rồi bỏ việc làm lại

**Vấn đề.** Năm chỗ chậm có chung một gốc: hệ thống **làm lại một việc đã làm**, hoặc làm nhiều hơn mức cần.

| Chỗ chậm | Việc thừa |
|---|---|
| Gửi email | Mỗi email mở một kết nối SMTP và xin một token OAuth |
| Ảnh | Mỗi lần tải trang tạo một link mới, nên trình duyệt tải lại ảnh cũ |
| Chat | Mỗi tin hoặc tín hiệu "đang gõ" nạp cả 250 thành viên |
| Hồ sơ, bình luận | Trả mọi bài viết; `limit=1000000` cũng được chấp nhận |
| Bảng tin | Mỗi bình luận xóa cache |

**Suy nghĩ.** Đo trước khi sửa, vì trực giác về hiệu năng hay sai. Đo xong thì sửa chỗ người dùng phải chờ lâu nhất trước.

**Kết quả đo** (trên máy dev, chỉ để so sánh trước và sau):

| Phép đo | Trước | Sau |
|---|---|---|
| Bài mới phải chờ, khi đang gửi 100 email qua máy chủ thư hỏng | 53,8 giây | khoảng 1 giây |
| Gửi 100 email, 5 luồng (máy chủ giả lập, mỗi lượt trả lời 50 ms) | 15,7 giây, 100 kết nối, 100 token | 6,6 giây, 5 kết nối, 1 token |
| "Đang gõ" trong nhóm 250 người | 23,2 ms | 7,3 ms |
| Gửi tin trong nhóm 250 người | 21,7 ms | 17,2 ms |

### Bước 1: tách làn trước, tăng tốc sau

Email nhanh hơn vẫn có ngày máy chủ thư bị treo. Vì vậy việc đầu tiên là **không cho email chặn việc khác**. `NotifyFollowers` cũ làm hai việc có tốc độ khác nhau, giờ thành hai handler:

```csharp
await notifications.SendAsync(integrationEvent.FollowerIds, NotificationType.ArticlePublished, ...);
// If this fails the slice is repeated: people who got the notice are skipped, and every mail has its own claim.
await publisher.PublishAsync(new EmailFollowersIntegrationEvent(articleId, integrationEvent.FollowerIds), ...);
```

Có năm làn, xem [bài 9](#bài-9). Email tài khoản và email hàng loạt cũng tách nhau: người quên mật khẩu không nên chờ sau 1.000 email thông báo.

### Bước 2: Object Pool cho kết nối SMTP

Bắt tay TCP, TLS và đăng nhập tốn nhiều lượt đi về hơn chính lá thư. **Sau** ([MailAdapter.cs](../../SocialBackEnd/Infrastructure/Notifications/email/MailAdapter.cs)):

```csharp
var smtpClient = await TakeIdleAsync(cancellationToken) ?? await ConnectAsync(cancellationToken);
try
{
    await smtpClient.SendAsync(mimeMessage, cancellationToken);
}
catch
{
    // Unknown state; the next mail gets a fresh connection.
    smtpClient.Dispose();
    throw;
}

_idle.Add((smtpClient, DateTime.UtcNow));
```

Kết nối cũ có thể đã bị máy chủ đóng. Có hai cách phát hiện:

- Cứ gửi, lỗi thì gửi lại: có thể thành **hai email**, vì không biết lá đầu đã đi chưa.
- Hỏi bằng lệnh `NOOP` trước khi gửi: tốn thêm một lượt, nhưng không bao giờ gửi trùng. Mình chọn cách này.

Token cũng được giữ tới một phút trước khi hết hạn ([OAuth2AccessTokenProvider.cs](../../SocialBackEnd/Infrastructure/Notifications/email/OAuth2AccessTokenProvider.cs)). `SemaphoreSlim` bảo đảm năm kết nối cùng mở chỉ xin một token, đúng ý tưởng single-flight của [bài 17](#bài-17).

### Bước 3: link ảnh giống nhau trong nửa giờ

Trình duyệt nhận ra ảnh cũ bằng URL. Link ký chứa giờ ký, nên mỗi giây là một URL khác. Cách sửa là **làm tròn giờ ký** xuống đầu nửa giờ ([MinioFileStorageAdapter.cs](../../SocialBackEnd/Infrastructure/Minio/MinioFileStorageAdapter.cs)):

```csharp
.WithExpiry(expiryInSeconds + LinkChangeSeconds)
.WithRequestDate(DateTimeOffset.FromUnixTimeSeconds(now - now % LinkChangeSeconds).UtcDateTime)
.WithHeaders(new Dictionary<string, string> { ["response-cache-control"] = $"private, max-age={LinkChangeSeconds}, immutable" });
```

Vì sao không lưu link vào Redis? Cùng đầu vào thì chữ ký giống nhau, nên mọi server tự tính ra **cùng một link** mà không cần hỏi nhau. Tính lại được thì không cần lưu.

### Bước 4: chỉ nạp thứ sẽ dùng

Quyền vào phòng chỉ cần biết **người gửi** có phải thành viên không. `RequireAsync` giờ nạp đúng một thành viên; danh sách người nhận là một câu truy vấn chỉ lấy id. Use case nào thật sự sửa danh sách thì gọi `RequireWithMembersAsync` ([ChatAccessPolicy.cs](../../SocialBackEnd/Application/Features/Chat/ChatAccessPolicy.cs)).

Cẩn thận với EF: đoạn này trông như chỉ lấy hai cột, nhưng thật ra nạp cả entity, vì `ToDictionaryAsync` chọn cột **sau** khi dữ liệu về tới server. Phải có `Select` trước:

```csharp
.Select(x => new { x.UserId, x.NickName })
.ToDictionaryAsync(x => x.UserId, x => x.NickName!, cancellationToken);
```

Giới hạn số dòng nằm ở một nơi, `Paganation.ToRange()`: tối đa 100, trang âm hoặc quá lớn được sửa lại.

### Bước 5: sửa lỗi lệch 7 tiếng ở gốc

MySQL trả `DateTime` mà không ghi đó là UTC. JSON vì thế thiếu chữ `Z`, và trình duyệt ở Việt Nam hiểu nhầm là giờ địa phương. Trước đây vài nơi đã tự vá bằng `SpecifyKind`, nơi nào quên thì sai. Giờ một dòng trong [AppDbContext.cs](../../SocialBackEnd/Infrastructure/Persistence/AppDbContext.cs) áp dụng cho mọi cột:

```csharp
configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
```

Cùng một lỗi phải vá ở nhiều nơi thì chỗ sửa đúng thường nằm thấp hơn, ở điểm chung mà mọi nơi đi qua.

**Đánh đổi.**

- Năm làn là năm consumer cho mỗi server: thêm luồng và kết nối Kafka.
- Kết nối rảnh vẫn chiếm chỗ tới lần gửi sau. Kết nối rảnh quá một phút sẽ bị thay.
- Link ảnh sống 60 đến 90 phút thay vì đúng 60. Ai có link thì xem được lâu hơn một chút.
- Hồ sơ chỉ liệt kê 20 bài mới nhất và 300 ký tự đầu mỗi bài. Tổng số bài vẫn đúng.
- Số bình luận trên bảng tin có thể trễ tới 30 giây.

**Keyword:** object pool, connection reuse, bulkhead, over-fetching, projection, deterministic URL, `Cache-Control: immutable`, value converter

---

<a id="bài-19"></a>

## Bài 19. Luật nằm trong entity, quyền xem nằm ở một nơi

**Vấn đề.** AI từ chối nhầm một bài thì tác giả hết đường: không sửa, không khiếu nại được, và không ai duyệt lại. Muốn thêm kiểm duyệt bởi người, ta phải trả lời hai câu hỏi ở rất nhiều chỗ:

- Bài đang ở trạng thái này thì **ai được làm gì**?
- Người này có **được thấy** bài đó không? Câu này khó hơn từ khi có tài khoản riêng tư.

**Trước.** Handler tự kiểm tra quyền, tự so sánh và gán từng cột (trích `UpdateArticle.cs`):

```csharp
if (article.AuthorId != command.UserId) throw new ForbiddenException("...");
var title = request.Title ?? article.Title;
var body = request.Content ?? article.Body;
var needsReview = article.RequestStatus(..., contentChanged: title != article.Title || body != article.Body || added.Count > 0);
article.Title = title;
article.Body = body;
article.UpdatedAtUtc = DateTime.UtcNow;
```

Handler thứ hai cần sửa bài sẽ phải chép lại đoạn này, và chỉ cần quên dòng `contentChanged` là có bài lên trang mà không qua kiểm duyệt.

**Suy nghĩ.** Handler nên trả lời "làm theo thứ tự nào": đọc, tải tệp, lưu, gửi sự kiện. Entity nên trả lời "có được phép không, và kết quả là gì". Dấu hiệu nhận biết: câu `if` nào **vẫn đúng khi đổi MySQL sang database khác** thì thuộc về entity.

**Sau** ([UpdateArticle.cs](../../SocialBackEnd/Application/Features/Articles/Commands/UpdateArticle.cs), [Post.cs](../../SocialBackEnd/Domain/Entities/Post.cs)):

```csharp
article.EnsureAuthor(command.UserId);
var needsReview = article.Edit(request.Title, request.Content, added.Count > 0, request.Status);
```

Quyết định của người kiểm duyệt là một bảng chuyển trạng thái, đọc được như bảng yêu cầu:

```csharp
public PostStatus Decide(ModerationAction action) => (action, Status) switch
{
    (ModerationAction.Keep, _) => Status,
    (ModerationAction.Remove, not (PostStatus.Draft or PostStatus.RemovedByModerator)) => PostStatus.RemovedByModerator,
    (ModerationAction.Restore, PostStatus.RemovedByModerator or PostStatus.Locked or PostStatus.PendingReview) => PostStatus.Published,
    (ModerationAction.Lock, PostStatus.Published) => PostStatus.Locked,
    _ => throw new ConflicException("...")
};
```

### Ai gỡ bài quyết định đường quay lại

| Bài bị gỡ bởi | Tác giả sửa rồi gửi lại | Tác giả khiếu nại |
|---|---|---|
| AI | Được, nhưng nội dung phải thật sự khác | Được |
| Người kiểm duyệt | Không, trả 403 | Được |

Vì sao phải khác nội dung? Nếu không, cùng một đoạn văn có thể gửi cho AI nhiều lần tới khi lọt. Vì sao người gỡ thì không cho sửa? Vì sửa xong bài lại đi qua AI, tức là **máy lật quyết định của người**.

### Quyết định về đúng bản mình đã đọc

Người kiểm duyệt mở bài lúc 9:00, tác giả sửa lúc 9:01, nút "Khôi phục" được bấm lúc 9:02. Nếu cứ thế lưu, bản 9:01 lên trang mà chưa ai đọc. Vì vậy request gửi kèm `seenUpdatedAtUtc`, và câu `UPDATE` chỉ chạy khi giá trị đó chưa đổi. Lệch thì trả 409. Đây lại là optimistic locking của [bài 13](#bài-13), nhưng lần này "phiên bản" đi vòng qua màn hình của người dùng.

### Quyền xem: một hàm cho mọi câu truy vấn

Bài viết được đọc từ rất nhiều đường: chi tiết, bảng tin, tìm kiếm, đã lưu, bình luận, cảm xúc, nhóm SignalR. Tài khoản riêng tư chỉ cần hở **một** đường là vô nghĩa. Vì vậy điều kiện nằm đúng một chỗ ([ArticleVisibility.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/ArticleVisibility.cs)):

```csharp
public static IQueryable<Post> VisibleTo(this IQueryable<Post> posts, int viewerId)
    => posts.Where(x => x.AuthorId == viewerId
        || ((x.Status == PostStatus.Published || x.Status == PostStatus.Locked)
            && (!x.Author.IsPrivateAccount || x.Author.Followers.Any(follow => follow.FollowerId == viewerId))));
```

Nó trả về `IQueryable`, nên EF ghép vào câu SQL. Lọc sau khi tải về sẽ làm trang 10 bài chỉ còn 3.

Người không được xem nhận **404**, không phải 403. 403 cũng là một câu trả lời: nó xác nhận bài đó có tồn tại.

**Đánh đổi.**

- Entity vẫn có setter công khai, nên trình biên dịch chưa cấm được việc gán `Status` trực tiếp. Đóng setter phải sửa nhiều file và test, nên mình làm dần khi chạm tới.
- `VisibleTo` nằm ở Infrastructure vì nó là biểu thức cho EF. Luật xem bài vì thế không nằm cùng chỗ với các luật khác.
- Bài của tài khoản riêng tư không nằm trong bảng tin chung, vì bảng tin đó dùng chung một cache. Chúng nằm ở danh sách "Đang theo dõi".

**Keyword:** rich domain model, anemic domain model, state transition table, optimistic concurrency, query object, 404 vs 403

---

<a id="bài-20"></a>

## Bài 20. Biết hệ thống hỏng trước khi người dùng báo

**Vấn đề.** Hệ thống có nhiều phần chạy nền, và phần nền hỏng thì **không ai thấy màn hình lỗi**: bài cứ "đang kiểm duyệt", email không tới. Trước đây chỉ biết khi có người vào xem topic Kafka.

**Suy nghĩ.** Có ba câu hỏi khác nhau, đừng trả lời bằng một công cụ:

| Câu hỏi | Ai hỏi | Trả lời ở |
|---|---|---|
| Tiến trình này còn sống không? | Docker, Kubernetes | `/health/live` |
| Nó có phục vụ được không? | Load balancer | `/health/ready` |
| Việc nền có chậm hay kẹt không? | Người vận hành | `GET api/DeadLetter/status` và thông báo cho admin |

### Sống và sẵn sàng là hai chuyện

`/health/live` không gọi tới server nào khác. Nếu nó kiểm tra MySQL, thì khi MySQL hỏng, Kubernetes sẽ khởi động lại **mọi** backend. Việc đó không chữa được MySQL, chỉ gây thêm sự cố.

`/health/ready` hỏi từng server ([HealthCheckExtensions.cs](../../SocialBackEnd/Infrastructure/Monitoring/HealthCheckExtensions.cs)). Elasticsearch hỏng thì chỉ mất tìm kiếm chat, nên trạng thái là `Degraded` và vẫn trả 200. Địa chỉ này mở cho mọi người, nên chỉ nêu tên và trạng thái; nguyên nhân nằm trong log.

### Đo độ trễ, không chỉ đếm số tin

"Tồn 500 tin" có thể là bình thường. "Tin vừa xử lý đã chờ 2 phút" thì ai cũng hiểu. Vì vậy mỗi làn có cả hai số ([KafkaEventMonitor.cs](../../SocialBackEnd/Infrastructure/Kafka/KafkaEventMonitor.cs)). Đo theo từng làn thì nhìn vào là biết phần nào hỏng, đúng với cách chia Bulkhead ở [bài 9](#bài-9).

### Cảnh báo một lần, không phải mỗi phút

[DeadLetterWatcher.cs](../../SocialBackEnd/Infrastructure/Monitoring/DeadLetterWatcher.cs) đếm mỗi phút, nhưng chỉ nhắc admin **mỗi giờ một lần**, và nhiều server chỉ gửi chung một thông báo:

```csharp
// Shared by all servers, so admins get one message and not one per server.
if (await guard.ClaimAsync("dead-letter:alert", "1", RemindAfter) is not null) return;
```

Cảnh báo quá nhiều thì người ta sẽ tắt nó đi, và như vậy còn tệ hơn không có.

### Thu hồi token mà không cần danh sách token

Đổi mật khẩu xong, thiết bị bị mất vẫn dùng được tới 120 phút, vì JWT tự chứng minh nó hợp lệ. Có hai cách chữa:

- Lưu mọi token đã phát để xóa từng cái: phải ghi và dọn một danh sách lớn.
- Lưu **một mốc giờ** cho mỗi người: token phát trước mốc này không còn giá trị.

Mình chọn cách hai ([AccessRevoker.cs](../../SocialBackEnd/Application/Features/Auth/AccessRevoker.cs)). Key trong Redis tự hết hạn khi mọi token cũ cũng đã hết hạn, nên không cần dọn. Thiết bị còn phiên mở sẽ tự xin token mới; thiết bị khác bị đăng xuất ngay.

### Chỉ tin proxy mình biết

Sau proxy, mọi request có cùng một IP, nên mọi khách chưa đăng nhập dùng chung một giới hạn. Header `X-Forwarded-For` chứa IP thật, nhưng **ai cũng tự ghi được header này**. Nếu tin tất cả, kẻ dò mật khẩu chỉ cần đổi header là có giới hạn mới. Vì vậy `ReverseProxy:Known` mặc định trống, và chỉ địa chỉ có trong danh sách mới được tin ([ProxyExtensions.cs](../../SocialBackEnd/Presentation/Extensions/ProxyExtensions.cs)).

**Đánh đổi.**

- Mỗi request có đăng nhập đọc thêm một key Redis.
- Số liệu các làn nằm trong bộ nhớ của từng server và mất khi khởi động lại. Khi cần biểu đồ theo thời gian thì nên dùng Prometheus.
- Kết nối SignalR đang mở của thiết bị khác vẫn sống tới khi nó ngắt, vì token chỉ được kiểm tra lúc kết nối.

**Keyword:** liveness, readiness, graceful degradation, consumer lag, alert fatigue, token revocation, trusted proxy

---

<a id="bài-21"></a>

## Bài 21. Kiểm tra kiến trúc bằng một chức năng mới

**Vấn đề.** Cộng đồng có bảng trong database nhưng chưa có chức năng. Đây là dịp kiểm tra các bài trước: thêm một chức năng thì phải **sửa** bao nhiêu code cũ?

| Phần | Việc phải làm |
|---|---|
| Tạo, tham gia, rời, liệt kê | Thêm file mới trong `Features/Communities`, một controller và hai repository |
| Bài trong cộng đồng | Thêm một nhánh vào `ListAsync` và hai cột vào read model; phân trang, quyền xem, cảm xúc và lưu bài dùng lại nguyên vẹn |
| Kiểm duyệt, quét virus, thông báo | Không sửa gì |
| Phòng chat | Không sửa gì, vì `ChatAccessPolicy` hỏi bảng thành viên |

**Lỗ hổng tìm thấy trên đường đi.** API tạo bài đã nhận `ComunityId` từ lâu nhưng không kiểm tra: người ngoài gắn được bài vào bất kỳ cộng đồng nào.

**Trước:**

```csharp
CommunityId = request.ComunityId,
```

**Sau** ([CommunityRules.cs](../../SocialBackEnd/Application/Features/Communities/CommunityRules.cs)), gọi trước khi tạo bài và khi chuyển bài sang cộng đồng khác:

```csharp
await memberships.EnsureCanPostAsync(request.ComunityId, command.UserId, cancellationToken);
```

Luật này cần đọc database nên nằm ở Application. Luật chỉ cần dữ liệu của chính nó, như "người tạo không được rời", thì nằm trong entity ([CommunityMembership.cs](../../SocialBackEnd/Domain/Entities/CommunityMembership.cs)):

```csharp
public void Leave()
{
    if (Role == CommunityMemberRole.Owner) throw new ValidationException("...");
    if (Status != CommunityMemberStatus.Banned) Status = CommunityMemberStatus.Left;
}
```

Vì sao rời mà không xóa dòng? Nếu xóa, người bị cấm chỉ cần rời rồi vào lại là hết bị cấm.

**Hai người cùng tạo một tên, hoặc bấm "Tham gia" hai lần.** Kiểm tra trước rồi mới lưu luôn có khe hở ở giữa. Chốt thật là unique index trong database, như [bài 17](#bài-17); code chỉ dịch lỗi của nó thành câu trả lời dễ hiểu.

**Đánh đổi.**

- Số thành viên được đếm mỗi lần đọc, không lưu sẵn. Luôn đúng, nhưng chậm dần khi có cộng đồng rất đông. Lúc đó mới nên lưu sẵn.
- Bản đầu chỉ có cộng đồng công khai, vì làm cộng đồng kín nửa vời là lộ bài. [Bài 22](#bài-22) làm phần đó.

**Keyword:** open/closed principle, invariant, soft delete, unique constraint, denormalization

---

<a id="bài-22"></a>

## Bài 22. Cộng đồng kín: một điều kiện, nhiều lối rò

**Vấn đề.** "Chỉ thành viên đọc được bài" nghe như một điều kiện `if`. Nhưng một bài viết đi ra ngoài bằng nhiều đường. Trước khi viết code, hãy liệt kê hết:

| Đường ra | Chặn ở đâu |
|---|---|
| Danh sách, chi tiết, tìm kiếm, hồ sơ, bình luận, cảm xúc | `VisibleTo(viewerId)`, một chỗ cho tất cả |
| Bảng tin chung | Bộ lọc riêng, vì danh sách này được cache chung cho mọi người nên không biết ai đang xem |
| Thông báo và email cho follower | Bộ lọc riêng, vì follower của tác giả chưa chắc là thành viên |
| Thông báo "có người trả lời bạn" | Hỏi `IsVisibleAsync` trước khi gửi, vì người nhận có thể đã rời |
| Chuyển kín thành công khai | Entity từ chối |
| Trang đang mở khi quyền mất đi | [Bài 23](#bài-23) |
| Xóa cộng đồng | Bài được ẩn **trước khi** bỏ `CommunityId` |

Chuyển công khai và xóa là hai dòng dễ quên nhất: không ai "đọc" bài cả, nhưng dữ liệu đổi trạng thái và bài thành công khai.

### 22.1. Thêm vào một chỗ, mọi nơi cùng đúng

**Trước** ([ArticleVisibility.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/ArticleVisibility.cs)):

```csharp
x.AuthorId == viewerId
|| (đã đăng && (tác giả công khai || viewer là follower))
```

**Sau:**

```csharp
x.AuthorId == viewerId
|| (đã đăng && (tác giả công khai || viewer là follower)
    && (không thuộc cộng đồng || cộng đồng không kín || viewer là thành viên))
```

Hồ sơ, lưu bài, cảm xúc và báo cáo không sửa dòng nào. Đây là lợi ích của việc gom luật "ai đọc được gì" về một nơi từ trước.

### 22.2. Máy trạng thái trong entity

Tư cách thành viên có bốn trạng thái. Để rải `if` trong handler thì sớm muộn sẽ có một chuyển đổi sai lọt qua. [CommunityMembership.cs](../../SocialBackEnd/Domain/Entities/CommunityMembership.cs) ghi ra các chuyển đổi hợp lệ, còn lại đều bị từ chối:

```csharp
Status = (decision, Status) switch
{
    (MemberDecision.Accept, PendingApproval) => Active,
    (MemberDecision.Decline, PendingApproval) => Left,
    (MemberDecision.Ban, _) => Banned,
    (MemberDecision.Unban, Banned) => Left,
    _ => throw new ConflicException("...")
};
```

### 22.3. Rời đúng lúc bị cấm

Hai request chạy cùng lúc:

1. Bình bấm "Rời": server đọc trạng thái `Active`.
2. Người tạo bấm "Cấm": server ghi `Banned`.
3. Request của Bình ghi `Left`, đè lên `Banned`. Bình vào lại được.

**Trước:** `builder.Property(x => x.Status).HasConversion<int>()`

**Sau:** thêm `.IsConcurrencyToken()`. EF Core tự thêm trạng thái đã đọc vào điều kiện:

```sql
UPDATE CommunityMemberships SET Status = 4 WHERE Id = 7 AND Status = 2
```

Không có dòng nào khớp thì EF ném `DbUpdateConcurrencyException`, và repository đổi thành lỗi 409. Không cần khóa, không cần thêm cột.

### 22.4. Test xanh trên SQLite, hỏng trên MySQL

Bản đầu của chức năng xóa ẩn bài bằng một câu `ExecuteUpdate` có điều kiện trên bảng cộng đồng. Test trên SQLite xanh, nhưng MySQL báo lỗi cú pháp: thư viện nối MySQL không dịch được `UPDATE` có join. Cách sửa là hỏi "có kín không" bằng một câu riêng, sau khi đã khóa dòng cộng đồng trong cùng transaction.

Bài học: database trong bộ nhớ giúp test nhanh, nhưng không thay được một lần chạy trên database thật trước khi giao.

**Đánh đổi.**

- Mỗi câu đọc bài có thêm một join tới cộng đồng và một `EXISTS` tới bảng thành viên. Cả hai đi qua index có sẵn.
- Xóa cộng đồng giữ lại bài, nên người tạo không dọn được bài của người khác. Ngược lại, không ai mất bài vì quyết định của người khác.
- Hai người cùng thao tác thì người sau nhận lỗi 409 và phải tải lại, thay vì hệ thống tự đoán ý.

**Keyword:** state machine, optimistic concurrency, compare-and-swap, information leak, fail closed

---

<a id="bài-23"></a>

## Bài 23. Quyền thay đổi sau khi đã mở cửa

**Vấn đề.** Kiểm tra quyền lúc vào là chưa đủ. Quyền có thể mất trong khi kết nối vẫn mở, vai trò có thể đổi chủ, và dữ liệu có thể nằm ở nơi mà lệnh xóa không với tới.

### 23.1. Gửi tín hiệu, không gửi nội dung

Người đọc mở một bài trong cộng đồng kín. Hub kiểm tra quyền rồi cho vào nhóm SignalR. Mười phút sau người đó bị cấm, nhưng vẫn ở trong nhóm và nhận mọi bình luận mới.

**Suy nghĩ.** Có hai hướng:

1. *Đuổi người đó khỏi nhóm.* Phải biết họ có những kết nối nào, ở server nào, đang mở bài nào. Và phải nhớ làm ở **mọi** nơi khiến quyền mất đi: bị cấm, tự rời, bỏ theo dõi tài khoản riêng tư, cộng đồng chuyển thành kín.
2. *Không gửi nội dung nữa.* Chỉ gửi "có bình luận mới, id 42". Trình duyệt hỏi lại API, và API vốn đã kiểm tra quyền.

Hướng 2 đúng với mọi lý do mất quyền, kể cả lý do sẽ được thêm sau này.

**Trước:** gửi tên người viết và nội dung cho cả nhóm.

**Sau** ([AnnounceComment.cs](../../SocialBackEnd/Application/Features/Comments/EventHandlers/AnnounceComment.cs)):

```csharp
// user 0 is nobody
if (!await articles.IsVisibleAsync(comment.ArticleId, viewerId: 0, cancellationToken))
{
    await realtime.SendToPostAsync(..., new { id, postId, isRestricted = true }, ...);
    return;
}
```

Câu hỏi "ai cũng đọc được không?" chính là "một người không có quan hệ gì có đọc được không?", nên dùng lại `VisibleTo` với người xem số 0.

**Đánh đổi.** Mỗi người đang mở bài kín gọi thêm một request cho mỗi bình luận. Bài công khai có nhiều người xem hơn thì vẫn được gửi thẳng nội dung.

### 23.2. Một sự thật, một nơi lưu

Bản đầu nhận ra chủ cộng đồng bằng `CreatedByUserId`, trong khi bảng thành viên cũng có `Role = Owner`. Khi chưa chuyển nhượng được thì hai nơi luôn khớp. Thêm chuyển quyền là phải sửa cả hai, và quên một nơi là có hai chủ.

Giờ chỉ `Role` quyết định; `CreatedByUserId` là lịch sử. Chuyển quyền đổi hai dòng trong một lần lưu ([CommunityMembership.cs](../../SocialBackEnd/Domain/Entities/CommunityMembership.cs)):

```csharp
Role = CommunityMemberRole.Moderator;
heir.Role = CommunityMemberRole.Owner;
```

`Role` cũng là concurrency token như ở [bài 22](#bài-22). Chuyển cho hai người cùng lúc thì lần sau thấy mình không còn là chủ và nhận lỗi 409. Test `Double_handover_has_one_winner` dựng đúng tình huống đó.

### 23.3. Xóa ở nhiều kho dữ liệu

Cộng đồng nằm ở MySQL, tin chat ở Cassandra, ảnh ở MinIO, chỉ mục ở Elasticsearch. Không có transaction nào bao được cả bốn. Outbox ([bài 6](#bài-6)) giải quyết: lệnh dọn dẹp được ghi **cùng transaction** với lệnh xóa.

- **Thứ tự quan trọng:** xóa ảnh trước, xóa tin sau. Tên tệp ảnh chỉ có trong tin nhắn; xóa tin trước rồi server chết thì không ai còn biết phải xóa tệp nào.
- **Chạy lại được:** xóa thứ đã xóa thì không sao.
- **Hai sự kiện thay vì một:** Elasticsearch ngừng thì làn của nó đứng đợi. Gộp chung thì kiểm duyệt và quét virus cũng phải đợi theo ([bài 9](#bài-9)).

**Đánh đổi.** Dữ liệu biến mất sau khoảng một giây chứ không phải ngay lập tức. Người dùng không thấy khác biệt, vì phòng chat đã mất trong MySQL ngay từ đầu.

### 23.4. Dữ liệu được ghi sau khi đã dọn

Người gửi được kiểm tra quyền, rồi cộng đồng bị xóa và dọn xong, rồi tin mới được ghi vào Cassandra. Không còn ai biết để xóa tin đó.

**Suy nghĩ.** Có ba cách:

1. *Kiểm tra lại ngay sau khi ghi.* Mọi tin nhắn phải trả thêm một câu truy vấn cho một chuyện hầu như không xảy ra.
2. *Kiểm tra ở làn nền khi nhận sự kiện của tin.* Không làm chậm việc gửi. Đây là bản đầu tiên của dự án, và nó còn hai lỗ: cảm xúc không phát sự kiện nào, và server có thể sập sau khi ghi tin nhưng trước khi phát sự kiện.
3. *Dọn lần nữa sau 10 phút.* Sau khi phòng chat bị xóa, mọi request mới đều bị từ chối. Chỉ những request đang chạy dở mới ghi được, và chúng xong trong vài giây. Mười phút sau thì mọi thứ đã nằm yên.

Cách 3 không cần biết **cái gì** được ghi muộn hay **vì sao**, nên bao trùm cả hai lỗ. Cách 2 trở thành thừa và đã được bỏ.

**Sau** ([ManageCommunity.cs](../../SocialBackEnd/Application/Features/Communities/Commands/ManageCommunity.cs)):

```csharp
foreach (var chat in await communities.DeleteAsync(community.Id, cancellationToken))
foreach (var delay in new[] { TimeSpan.Zero, SecondCleanup })
{
    outbox.Add(community.Id, new ChatDeletedIntegrationEvent(chat), delay);
    outbox.Add(community.Id, new ChatSearchCleanupIntegrationEvent(chat), delay);
}
```

**Vì sao hẹn trong outbox mà không dùng `Task.Delay`?** Server khởi động lại thì `Task.Delay` mất, còn dòng trong MySQL thì không. Lịch hẹn cũng được ghi cùng transaction với lệnh xóa.

**Đánh đổi.** Dữ liệu ghi muộn tồn tại tới khoảng 10 phút, dù không ai xem được. Và cách này dựa vào giả định "không request nào chạy quá 10 phút", chứ không phải một bảo đảm tuyệt đối.

### 23.5. Một quy tắc, hai đường vào

Gỡ một bài khỏi cộng đồng và xóa cả cộng đồng có cùng câu hỏi: bài rời cộng đồng kín thì ai được đọc? Viết hai lần thì sớm muộn hai câu trả lời sẽ khác nhau, và một bên làm lộ bài.

Vì vậy [CommunityRepository.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/CommunityRepository.cs) chỉ có một hàm `ReleaseAsync(articles, ...)`; hai đường vào chỉ khác nhau ở tập bài được truyền vào. Khi gom lại, một lỗ hổng cũ lộ ra: bài **bị khóa** cũng được chuyển thành "ẩn", mà bài ẩn thì tác giả sửa và đăng lại được. Sửa một chỗ là cả hai đường cùng đúng.

**Keyword:** thin event, claim check, revocation, single source of truth, eventual consistency, compensating action, idempotency, delayed message, grace period

---

<a id="bài-24"></a>

## Bài 24. Thực hành: một chức năng từ yêu cầu đến code

Các bài trước giải thích từng mảnh. Bài này đi hết một chức năng thật, theo đúng thứ tự suy nghĩ: **quản lý gỡ bài của thành viên khỏi cộng đồng** (commit `3afaf61` và `f54ea37`).

### Bước 1. Hỏi cho rõ trước khi viết

Yêu cầu chỉ có một câu: "quản lý gỡ được bài của thành viên". Câu đó còn để ngỏ nhiều điều:

| Câu hỏi | Trả lời | Vì sao |
|---|---|---|
| Gỡ khỏi cộng đồng hay khỏi toàn hệ thống? | Khỏi cộng đồng | Quản lý chỉ có quyền trong cộng đồng của mình |
| Bài của cộng đồng kín thì sao? | Chuyển thành ẩn | Rời cộng đồng kín mà vẫn hiện là làm lộ bài |
| Gỡ được bài của quản lý khác không? | Không, chỉ chủ mới được | Giống luật cấm thành viên đã có |
| Tác giả có biết không? | Có | Bài biến mất không lý do sẽ bị coi là lỗi |

Hãy tìm luật tương tự đã có trong hệ thống trước khi nghĩ ra luật mới. Ba trong bốn câu trả lời ở trên lấy từ đó.

### Bước 2. Viết test trước

Mỗi dòng của bảng trên thành một trường hợp trong [CommunityTests.cs](../../SocialBackEnd.Tests/CommunityTests.cs):

```csharp
[Theory]
[InlineData(false, PostStatus.Published, PostStatus.Published)]
[InlineData(true,  PostStatus.Published, PostStatus.HiddenByAuthor)]
[InlineData(false, PostStatus.Locked,    PostStatus.Locked)]
[InlineData(true,  PostStatus.Locked,    PostStatus.RemovedByModerator)]
public async Task Managers_remove_articles(bool isPrivate, PostStatus before, PostStatus after)
```

Hai dòng cuối không có trong yêu cầu. Chúng xuất hiện khi liệt kê: "bài có những trạng thái nào, và mỗi trạng thái thì sao?". Chính dòng cuối tìm ra lỗ hổng ở [bài 23.5](#bài-23): tác giả có thể thoát lệnh khóa.

### Bước 3. Đặt mỗi luật vào đúng tầng

| Luật | Cần biết gì | Đặt ở đâu |
|---|---|---|
| Quản lý không gỡ bài của quản lý khác | Hai tư cách thành viên | Entity: `CommunityMembership.EnsureMayRemoveArticleOf` |
| Người gọi phải là quản lý | Database | Application: `RequireRoleAsync`, dùng lại |
| Gỡ, xóa cache, báo tác giả theo thứ tự nào | Nhiều port | Application: [RemoveArticle.cs](../../SocialBackEnd/Application/Features/Communities/Commands/RemoveArticle.cs) |
| Đổi trạng thái và rời cộng đồng cùng lúc | SQL | Infrastructure: `CommunityRepository.ReleaseAsync` |
| Đường dẫn và mã HTTP | HTTP | Presentation: `CommunityController`, ba dòng |

Cách chọn nhanh: luật chỉ cần dữ liệu của chính đối tượng thì vào entity. Cần hỏi nơi khác thì vào handler.

### Bước 4. Viết handler như kể lại câu chuyện

```csharp
var community = await communities.GetByIdAsync(...) ?? throw new NotFoundException("...");
var actor = await memberships.RequireRoleAsync(..., CommunityMemberRole.Moderator, ...);
var article = await posts.GetByIdAsync(...);
if (article is not { Status: Published or Locked } || article.CommunityId != community.Id)
    throw new NotFoundException("Bài viết không có trong cộng đồng này.");
actor.EnsureMayRemoveArticleOf(...);

await unitOfWork.ExecuteInTransactionAsync(() => communities.RemoveArticleAsync(...));
await feedCache.InvalidateAsync();
if (article.AuthorId != command.UserId) await notifications.TellAsync(...);
```

Ba điều đáng để ý:

- **Kiểm tra hết rồi mới ghi.** Không có lúc nào dữ liệu đổi được một nửa rồi báo lỗi quyền.
- **Bài nháp trả về 404, không phải 403.** 403 sẽ cho quản lý biết là có một bài nháp ở đó.
- **Xóa cache và thông báo nằm sau transaction.** Nếu transaction hỏng thì tác giả không bị báo nhầm.

### Bước 5. Frontend chỉ hiện nút

Nút "Gỡ khỏi cộng đồng" hiện theo `canManage` do backend trả về. Quản lý vẫn thấy nút ở bài của chủ, và nhận thông báo từ chối của backend khi bấm. Frontend không chép lại luật, vì luật nằm ở hai nơi thì sẽ có ngày lệch nhau.

### Bước 6. Thử với dịch vụ thật

Test tự động chạy trên SQLite và trên MySQL thật, vì hai bên chấp nhận SQL khác nhau ([bài 22.4](#bài-22)). Sau đó chạy app và bấm trên trình duyệt bằng ba tài khoản: chủ, quản lý, thành viên.

**Đánh đổi.** Tác giả vẫn đăng lại vào cộng đồng được nếu còn là thành viên. Chặn điều đó cần thêm một danh sách "bài đã bị gỡ". Hiện quản lý đã có lệnh cấm, nên chưa cần.

**Bài tập.** Tự làm chức năng "quản lý ghim một bài lên đầu cộng đồng", theo sáu bước trên. `Post` đã có cột `IsPinned` nhưng chưa dùng. Gợi ý câu hỏi cho bước 1: ghim được mấy bài? Bài bị gỡ hoặc bị khóa thì còn ghim không? Phân trang theo `before` xử lý bài ghim thế nào?

**Keyword:** acceptance criteria, boundary case, separation of concerns, information disclosure

---

## Những lỗi thật và cách tìm ra

Mỗi dòng là một lỗi đã xảy ra trong dự án này. Cột cuối là thói quen nên giữ.

| Lỗi | Vì sao lọt qua | Tìm ra nhờ | Thói quen |
|---|---|---|---|
| Bình luận có tệp không lưu được | Test tạo bảng từ model, không chạy migration | Chạy app với MySQL thật | Test trên đúng schema mà người dùng có |
| Xóa cộng đồng hỏng trên MySQL | SQLite chấp nhận câu lệnh đó | Chạy lại test trên MySQL | Database giả chỉ để chạy nhanh |
| Tin chỉ có chữ không lưu được vào Cassandra | Test dùng kho trong bộ nhớ | Test với Cassandra thật | Mỗi adapter cần ít nhất một test với dịch vụ thật |
| Giờ hiển thị lệch 7 tiếng | Hai bên đều "đúng", chỉ thiếu ghi chú UTC | Nhìn màn hình | Xem kết quả bằng mắt, không chỉ đọc test |
| Bản mới lên trang mà không qua kiểm duyệt | Hai việc hiếm khi xảy ra cùng lúc | Đọc lại code và hỏi "nếu bị sửa ở giữa thì sao?" | Kiểm tra lại điều kiện ngay trong câu lệnh ghi |
| Timeout ghi 5 giây nhưng thực tế 60 giây | Thư viện tự thử lại nhiều lần | Đo | Không tin con số cấu hình khi chưa đo |
| Test báo sai chỗ vì sự kiện rơi vào dead-letter giả | Đối tượng giả nuốt lỗi trong im lặng | Test khẳng định "không có dead-letter" | Kiểm tra cả điều **không** được xảy ra |

---

## Các pattern có sẵn trong dự án, nên đọc thêm

| Pattern | Ở đâu | Ý chính |
|---|---|---|
| Circuit Breaker | [ChatMessageSideEffectWorker.cs](../../SocialBackEnd/Infrastructure/chat/ChatMessageSideEffectWorker.cs) | Kafka lỗi thì bỏ qua 30 giây, làm trực tiếp trong tiến trình |
| Failover | [GeminiClientRouter.cs](../../SocialBackEnd/Infrastructure/Gemini/GeminiClientRouter.cs) | Khóa API hết hạn mức thì chuyển sang khóa khác |
| Producer-Consumer | [ChatMessageSideEffectQueue.cs](../../SocialBackEnd/Infrastructure/chat/ChatMessageSideEffectQueue.cs) | Gửi tin xong ngay, việc phụ làm sau |
| Policy | [ChatAccessPolicy.cs](../../SocialBackEnd/Application/Features/Chat/ChatAccessPolicy.cs) | Một nơi duy nhất quyết định ai được vào phòng chat |
| Factory Method | `ChatMessage.Create`, `ChatConversation.CreateGroup` | Không tạo được đối tượng sai quy tắc |

## Tự kiểm tra

1. Muốn gửi thêm thông báo Slack khi có bài mới, cần thêm và sửa những file nào? (Gợi ý: bài 7. Thêm một port, một adapter, một handler; chỉ sửa chỗ đăng ký DI của adapter.)
2. Vì sao `UseAsync` của `ICallRegistry` không được gửi SignalR bên trong `action`? (Bài 13.)
3. Relay chết ngay sau khi gửi Kafka, trước khi đánh dấu. Chuyện gì xảy ra với bài viết, với email? (Bài 6 và 8.)
4. Đổi thứ tự `UseRateLimiter` và `UseAuthentication` thì hai người cùng công ty bị ảnh hưởng ra sao? (Bài 14.)
5. Cache cả `isPermissionEdit` thì lỗi gì xảy ra? (Bài 12.)
6. Vì sao `FindVirusAsync` ném exception khi ClamAV không trả lời, thay vì trả `null`? (Bài 16.)
7. Người kiểm duyệt bấm "Khôi phục" sau khi tác giả vừa sửa bài. Vì sao phải trả 409? (Bài 19.)
8. Vì sao `/health/live` không được kiểm tra MySQL? (Bài 20.)
9. Vì sao rời cộng đồng không xóa dòng thành viên? (Bài 21.)
10. Thêm chức năng "chia sẻ bài qua link". Phải kiểm tra gì để bài của cộng đồng kín không lộ? (Bài 22.)
11. Một người bị cấm khi đang mở bài. Vì sao không cần đuổi họ khỏi nhóm SignalR? (Bài 23.)
12. Vì sao hẹn lượt dọn thứ hai trong outbox mà không dùng `Task.Delay`? (Bài 23.)

## Thêm một use case mới, từng bước

1. Viết test trong `SocialBackEnd.Tests` mô tả hành vi mong muốn, chạy và thấy nó **đỏ**.
2. Tạo `Application/Features/<Tên>/Commands/<UseCase>.cs` gồm record và handler.
3. Cần hệ thống ngoài mới? Khai báo interface trong `Application/Ports/Outbound`, viết adapter trong `Infrastructure`, đăng ký DI. Handler thì được đăng ký tự động.
4. Thêm action vào controller: đọc request, gọi handler, bọc kết quả.
5. Có báo cho nơi khác? Dùng `IEventOutbox.Add` trong cùng transaction, và viết một `IntegrationEventHandler<T>` chịu được chạy lại.
6. Chạy toàn bộ test. `ArchitectureTests` báo nếu phụ thuộc sai chiều hoặc thiếu đăng ký.
