# Kiến trúc backend SocialTech

Tài liệu này dành cho người sửa code backend. Hệ thống làm được gì, ai được làm gì và cách vận hành nằm ở [system-overview.vi.md](system-overview.vi.md).

Đọc từ trên xuống: toàn hệ thống, rồi các tầng bên trong backend, rồi từng chức năng. Lý do chọn từng pattern, kèm code trước và sau, nằm ở [refactor-design-patterns.vi.md](refactor-design-patterns.vi.md).

## 1. Toàn hệ thống

```mermaid
flowchart LR
    FE[Trình duyệt<br/>Next.js] -->|REST| API[Backend<br/>ASP.NET Core 8]
    FE <-->|SignalR| API
    FE <-->|WebRTC| LK[LiveKit]
    LK -->|webhook| API
    API --> MY[(MySQL)]
    API --> CA[(Cassandra)]
    API --> RE[(Redis)]
    API --> MI[(MinIO)]
    API --> ES[(Elasticsearch)]
    API <--> KA[[Kafka]]
    API --> GE[Gemini]
    API --> SM[SMTP]
    API --> AV[ClamAV<br/>quét virus]
```

| Kho | Giữ gì | Vì sao |
|---|---|---|
| MySQL | Tài khoản, bài viết, bình luận, thông báo, thành viên phòng chat, outbox | Cần quan hệ và transaction |
| Cassandra | Tin nhắn, biểu cảm của tin nhắn | Chủ yếu ghi thêm, đọc theo thời gian trong một phòng |
| Redis | Online, cuộc gọi, giới hạn tốc độ, chống trùng, cache, backplane SignalR | Mọi server cần thấy cùng một trạng thái, truy cập nhanh |
| MinIO | Ảnh, video | Tệp lớn không nên nằm trong database |
| Elasticsearch | Chỉ mục tìm tin nhắn | Tìm theo từ |
| Kafka | Việc làm sau, có thể thử lại | Tách người dùng khỏi việc chậm |

Nhiều kho nghĩa là dữ liệu giữa các kho **không cập nhật cùng lúc**. MySQL là nguồn chính của bài viết và Cassandra là nguồn chính của tin nhắn; cache và chỉ mục tìm kiếm chỉ là bản sao.

## 2. Bên trong backend

Clean Architecture cho **chiều phụ thuộc**, cộng với ý tưởng port và adapter của Hexagonal cho **đường biên**.

```mermaid
flowchart LR
    subgraph IN["Adapter vào"]
        C[Controller]
        H[SignalR Hub]
        K[Kafka consumer]
        W[Worker định kỳ]
    end
    subgraph APP["Application"]
        PI["Port vào<br/>ICommandHandler, IQueryHandler,<br/>IIntegrationEventHandler"]
        F["Handler<br/>Features/*"]
        PO["Port ra<br/>Ports/Outbound/*"]
        PI --> F --> PO
    end
    D["Domain<br/>Entity và quy tắc"]
    subgraph OUT["Adapter ra (Infrastructure)"]
        R[MySQL, Redis, Cassandra,<br/>MinIO, Kafka, Gemini, SMTP, ClamAV]
    end
    C & H & K & W --> PI
    F --> D
    R -.->|cài đặt| PO
```

| Thư mục | Được biết | Không được biết |
|---|---|---|
| [Domain](../../SocialBackEnd/Domain/) | Chính nó | Database, HTTP, mọi thứ khác |
| [Application](../../SocialBackEnd/Application/) | Domain, port | Infrastructure, Presentation, Minio, Redis, Kafka |
| [Infrastructure](../../SocialBackEnd/Infrastructure/) | Application, Domain, thư viện | |
| [Presentation](../../SocialBackEnd/Presentation/) | Application | |

Ba điểm dễ nhầm:

- SignalR hub và Kafka consumer nằm trong thư mục `Infrastructure`, nhưng **vai trò** là adapter vào. Vai trò quyết định bởi "ai gọi ai", không phải bởi tên thư mục.
- Tất cả nằm trong **một project**. Trình biên dịch không chặn được phụ thuộc sai, nên [ArchitectureTests.cs](../../SocialBackEnd.Tests/ArchitectureTests.cs) làm việc đó.
- `IFormFile` của ASP.NET Core vẫn được dùng trong Application. Đây là ngoại lệ có chủ ý.

### Cấu trúc một chức năng

```text
Application/Features/Articles/
├── Commands/        thay đổi dữ liệu: CreateArticle, UpdateArticle, DeleteArticle
├── Queries/         chỉ đọc: GetNews, GetArticle
├── EventHandlers/   phản ứng với sự kiện: ReviewArticle, SplitFollowers, NotifyFollowers
└── ArticleMapper.cs phần dùng chung trong chức năng
```

Bốn quy tắc:

1. Một use case là một file, gồm dữ liệu vào và handler.
2. Handler không gọi handler khác. Phần dùng chung là một service nhỏ.
3. Quy tắc của một đối tượng nằm trong entity (`Post.RequestStatus`, `CallSession`), không nằm trong controller.
4. Query không thay đổi dữ liệu. Hai ngoại lệ có ghi chú tại chỗ: `GetInbox` tạo phòng cộng đồng ở lần mở đầu tiên, và `SearchMessages` bù chỉ mục tìm kiếm.

## 3. Đường đi của một request

```mermaid
sequenceDiagram
    participant B as Trình duyệt
    participant M as Middleware
    participant C as Controller
    participant T as TimedCommandHandler
    participant H as Handler
    participant P as Port ra
    B->>M: HTTP
    M->>M: bắt lỗi, CORS, xác thực, giới hạn tốc độ
    M->>C: request hợp lệ
    C->>T: Command
    T->>H: Command (bắt đầu đo)
    H->>P: đọc, ghi
    P-->>H: kết quả
    H-->>C: kết quả (ghi thời gian)
    C-->>B: ApiResponse
```

- **Lỗi:** handler ném `NotFoundException`, `ForbiddenException`...; [GlobalExceptionMiddleware.cs](../../SocialBackEnd/Presentation/Middlewares/GlobalExceptionMiddleware.cs) là nơi duy nhất đổi sang mã HTTP.
- **Giới hạn:** 300 request/phút cho mỗi người dùng, hoặc mỗi IP nếu chưa đăng nhập, đếm theo từng server. `MediaController` và webhook LiveKit được miễn.
- **Đăng ký DI:** [UseCaseDependencyInjection.cs](../../SocialBackEnd/Infrastructure/Extensions/UseCaseDependencyInjection.cs) tự tìm handler. Port và adapter đăng ký trong [ServiceDependencyInjection.cs](../../SocialBackEnd/Infrastructure/Extensions/ServiceDependencyInjection.cs).

## 4. Đường đi của một sự kiện

```mermaid
flowchart LR
    H[Handler] -->|cùng transaction| O[(Bảng outbox)]
    O -->|OutboxRelayWorker<br/>mỗi giây| T{Loại sự kiện}
    T -->|nhanh| F[[domain, comment, chat]]
    T -->|chậm| G[[socialtech.background]]
    T -->|email tài khoản| N[[socialtech.notifications]]
    T -->|email hàng loạt| M[[socialtech.mass-email]]
    F --> CF[Consumer làn Fast]
    F -->|chỉ topic chat| CS[Consumer làn ChatSearch]
    G --> CB[Consumer làn Background]
    N --> CN[Consumer làn AccountEmail]
    M --> CM[Consumer làn MassEmail]
    CF & CB & CN & CM & CS --> E[IIntegrationEventHandler]
    CF & CB & CN & CM & CS -->|hỏng 3 lần| D[[dead-letter]]
```

| Sự kiện | Phát khi | Ai xử lý | Làn |
|---|---|---|---|
| `EmailVerificationRequested` | Tạo tài khoản, hoặc xin gửi lại link xác minh | `SendAccountEmails.cs` | AccountEmail |
| `ForgetPasswordEmailRequested` | Quên mật khẩu (gửi thẳng, **không** qua outbox vì chứa link bí mật) | `SendAccountEmails.cs` | AccountEmail |
| `ArticleSubmitted` | Đăng hoặc sửa bài | `ReviewArticle` | Background |
| `ArticleCreated` | Bài được duyệt lần đầu | `SplitFollowers` | Fast |
| `NotifyFollowers` | Mỗi 100 người theo dõi (gửi thẳng) | `NotifyFollowers` | Background |
| `EmailFollowers` | Sau khi 100 người đó có thông báo trong app (gửi thẳng) | `EmailFollowers` | MassEmail |
| `CommentSubmitted` | Viết hoặc sửa bình luận | `ReviewComment` | Background |
| `CommentCreated` | Bình luận mới được duyệt | `AnnounceComment` | Fast |
| `ProfileImageUploaded` | Đổi ảnh đại diện | `CheckProfileImage` | Background |
| `ChatImagesSent` | Gửi tin có ảnh (ghi outbox **trước** khi ghi tin vào Cassandra) | `CheckChatImages` | Background |
| `ChatDeleted` | Xóa cộng đồng (cùng transaction) | `PurgeChat`: xóa ảnh, tin và cảm xúc | Background |
| `ChatSearchCleanup` | Như trên | `RemoveChatFromSearch` | ChatSearch |
| `ChatMessageSent` | Gửi, sửa, xóa tin nhắn (qua hàng đợi trong bộ nhớ) | `UpdateInboxPreview`<br/>`IndexChatMessage` | Fast<br/>ChatSearch |

Tên trong bảng bỏ hậu tố `IntegrationEvent`. Máy chủ thư hỏng chỉ làm chậm hai làn email, Elasticsearch hỏng chỉ làm chậm làn ChatSearch. Kết nối SMTP và token OAuth được dùng lại, xem [bài 18](refactor-design-patterns.vi.md#bài-18).

**Hẹn giờ.** `outbox.Add(..., delay)` ghi thời điểm đến hạn vào `CreatedAtUtc`; relay bỏ qua dòng chưa đến hạn. Lịch hẹn nằm trong MySQL nên không mất khi server khởi động lại.

**Cam kết giao nhận.** Sự kiện qua outbox được giao **ít nhất một lần**, nên handler phải chịu được chạy lại. Message không đọc được vào dead-letter ngay; lỗi khác thử 3 lần. Riêng `ServiceUnavailableException` (server cần dùng đang ngừng) thì consumer chờ và đọc lại tin đó, không đưa vào dead-letter; hiện chỉ Elasticsearch báo lỗi này.

**Dead-letter.** Sau khi sửa nguyên nhân, admin gọi `POST api/DeadLetter/replay` để xử lý lại. Kafka mặc định chỉ giữ tin 7 ngày. Có tin trong dead-letter thì mọi admin nhận thông báo trong app, nhắc lại mỗi giờ.

**Theo dõi.** `GET api/DeadLetter/status` (chỉ admin) cho biết số tin tồn và độ trễ của từng làn trên server đó. `/health/live` cho biết tiến trình còn sống; `/health/ready` cho biết từng server phụ thuộc còn chạy không. Lý do tách ra: [bài 20](refactor-design-patterns.vi.md#bài-20).

## 5. Kiến trúc từng chức năng

### 5.1 Đăng nhập

Code: [Features/Auth](../../SocialBackEnd/Application/Features/Auth/), [JwtTokenService.cs](../../SocialBackEnd/Infrastructure/Security/JwtTokenService.cs)

```mermaid
sequenceDiagram
    participant B as Trình duyệt
    participant C as AuthController
    participant H as LoginHandler
    participant DB as MySQL
    B->>C: email, mật khẩu
    C->>H: LoginCommand
    H->>DB: kiểm tra, tạo một phiên mới
    H-->>C: access token và refresh token
    C-->>B: access token trong body, refresh token trong cookie HttpOnly
```

- Mỗi lần đăng nhập là một phiên. Đăng xuất chỉ kết thúc phiên đó; đặt lại mật khẩu kết thúc tất cả; đổi mật khẩu giữ lại thiết bị đang dùng.
- Đổi mật khẩu cần mật khẩu hiện tại. Nhập sai được đếm chung với đăng nhập sai.
- Đổi hoặc đặt lại mật khẩu làm **mọi** access token cũ mất giá trị ngay ([AccessRevoker.cs](../../SocialBackEnd/Application/Features/Auth/AccessRevoker.cs)). Thiết bị đang dùng tự xin token mới. Kết nối SignalR đang mở thì còn sống tới khi ngắt.
- Email chưa xác minh thì không đăng nhập được: đúng mật khẩu trả 403, sai mật khẩu vẫn trả 401. Link xác minh dẫn tới trang có nút bấm, vì nhiều chương trình thư tự mở link.
- Frontend chỉ gửi một yêu cầu làm mới token, dù nhiều request cùng hết hạn. Lý do: [bài 17](refactor-design-patterns.vi.md#bài-17).
- Database chỉ giữ SHA-256 của refresh token.
- Hai loại token có `audience` khác nhau, nên không dùng thay nhau được.

### 5.2 Người dùng và theo dõi

Code: [Features/Users](../../SocialBackEnd/Application/Features/Users/)

- Theo dõi bằng `PublicId`: `POST /api/User/follow/{publicId}` và `unfollow/{publicId}`. Id số không bao giờ ra khỏi backend. Hai người theo dõi nhau thì chat 1-1 được.
- Tài khoản riêng tư: theo dõi trở thành **yêu cầu**, chủ tài khoản trả lời ở `follow-requests/{publicId}/accept` hoặc `decline`. Người đang theo dõi từ trước được giữ nguyên.
- Chủ tài khoản xem người theo dõi ở `GET /api/User/followers` và gỡ bằng `DELETE /api/User/followers/{publicId}`. Người bị gỡ không được báo; với tài khoản riêng tư, họ mất quyền xem ngay và phải gửi yêu cầu lại.
- Tìm người bằng `GET /api/User/search?text=`.
- Vai trò kiểm duyệt do admin cấp ở `PUT /api/User/moderator/{publicId}`. Admin đầu tiên phải đặt trong database.
- Tạo tài khoản và sự kiện email xác minh nằm trong một transaction.
- Link đặt lại mật khẩu là chuỗi ngẫu nhiên trong Redis, sống 2 phút, dùng một lần.
- Hồ sơ chỉ hiện bài đang chờ duyệt cho chính tác giả. `postCounts` là tổng số bài; danh sách đầy đủ lấy ở `GET /api/Article/list/Author`.
- Ảnh đại diện mới chỉ thay ảnh cũ sau khi quét virus xong. Ảnh nhiễm bị xóa và người dùng nhận thông báo.

### 5.3 Bài viết, kiểm duyệt và bảng tin

Code: [Features/Articles](../../SocialBackEnd/Application/Features/Articles/), [ArticleReadStore.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/ArticleReadStore.cs)

```mermaid
sequenceDiagram
    participant U as Tác giả
    participant H as CreateArticle
    participant DB as MySQL
    participant R as ReviewArticle
    participant V as ClamAV
    participant G as Gemini
    participant S as SplitFollowers
    participant N as NotifyFollowers
    participant E as EmailFollowers
    U->>H: nội dung và ảnh
    H->>H: tải ảnh lên MinIO
    H->>DB: bài PendingReview và ArticleSubmitted
    H-->>U: "đang kiểm duyệt"
    DB-->>R: qua outbox và Kafka
    R->>V: quét mọi tệp
    R->>G: kiểm tra chữ và ảnh, nếu không có virus
    R->>DB: Published và ArticleCreated, nếu bài chưa bị sửa
    DB-->>S: qua outbox và Kafka
    S-->>N: mỗi message 100 người
    N->>N: thông báo trong app, bỏ qua người đã nhận
    N-->>E: cùng 100 người, qua làn MassEmail
    E->>E: gửi email, bỏ qua người đã nhận
```

**Đường đọc tách riêng.** `GetNews` không dùng entity mà dùng `IArticleReadStore`, trả về đúng các cột cần hiện:

```mermaid
flowchart LR
    Q[GetNews] --> C[CachedArticleReadStore]
    C -->|trang đầu, 30 giây| R[(Redis)]
    C -->|còn lại hoặc Redis lỗi| A[ArticleReadStore] --> M[(MySQL)]
```

- Trang sau gọi với `before=<id bài cuối>`; `page=2` trả lỗi 400.
- Sửa, xóa hoặc duyệt bài thì xóa cache. Bình luận thì không, nên số bình luận có thể trễ tới 30 giây.
- Cache chỉ chứa phần chung. Quyền sửa và bài đang chờ duyệt được tính riêng cho người xem.
- Cảm xúc: `PUT /api/Article/reaction/{id}` với `{"reaction":"Like"}`, hoặc `null` để bỏ. Mỗi người một cảm xúc trên mỗi bài, do unique index giữ. Tổng số trên bảng tin có thể trễ tới 30 giây vì nằm trong cache; cảm xúc của chính người xem thì luôn mới.
- `Moderation:Enabled=false` tắt kiểm duyệt, dùng cho máy không có khóa Gemini.
- Video được quét virus, nhưng chưa được kiểm tra nội dung.
- Có tệp nhiễm thì cả bài bị từ chối, tệp bị xóa, và Gemini không được gọi.
- Các danh sách khác nhau theo từng người (`Followed`, `Own`, `Saved`, `Author`, `Search`) dùng chung `GET /api/Article/list/{kind}` và không qua cache. Tìm kiếm dùng `LIKE`, đủ cho hiện tại.
- Ai được xem bài nào chỉ được quyết định trong [ArticleVisibility.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/ArticleVisibility.cs). Bảng tin chung chỉ có bài của tài khoản công khai.

**Báo cáo, khiếu nại và quyết định.** Code: [Features/Moderation](../../SocialBackEnd/Application/Features/Moderation/)

```mermaid
stateDiagram-v2
    [*] --> Draft
    [*] --> PendingReview: đăng bài
    Draft --> PendingReview: đăng bài
    PendingReview --> Published: AI hoặc người duyệt
    PendingReview --> RemovedByModerator: AI hoặc người gỡ
    Published --> PendingReview: tác giả sửa
    Published --> RemovedByModerator: người gỡ
    Published --> Locked: người khóa
    Locked --> Published: người mở khóa
    Locked --> RemovedByModerator: người gỡ
    RemovedByModerator --> PendingReview: tác giả sửa, chỉ khi AI gỡ
    RemovedByModerator --> Published: người khôi phục
```

- Người đọc gửi `report`, tác giả gửi `appeal`; cả hai vào chung một hàng đợi, cũ nhất trước.
- Quyết định gửi kèm phiên bản người kiểm duyệt đã đọc. Nội dung đổi trong lúc đó thì trả 409.
- Không ai được tự kiểm duyệt nội dung của mình. Bình luận dùng cùng bộ luật.
- Vì sao như vậy: [bài 19](refactor-design-patterns.vi.md#bài-19).

### 5.4 Bình luận

Code: [Features/Comments](../../SocialBackEnd/Application/Features/Comments/)

Cùng khung với bài viết: lưu chờ duyệt, `ReviewComment` quyết định, `AnnounceComment` báo cho tác giả bài, người được trả lời và những ai đang mở bài. Mọi tệp đính kèm được quét virus; AI chỉ kiểm tra chữ, chưa kiểm tra nội dung ảnh. Sửa bình luận sẽ kiểm duyệt lại, nhưng không thông báo lần nữa.

- Danh sách trả về cả bình luận lẫn trả lời, mới nhất trước; `replyToName` cho biết đang trả lời ai. Nhờ vậy số đếm khớp với danh sách.
- Bài bị khóa thì không ai bình luận được, cũng không gửi lại được bình luận đã bị gỡ; trả lỗi 403.
- Bình luận bị AI gỡ thì tác giả sửa rồi gửi lại được (`canResubmit`). Do người gỡ thì chỉ khiếu nại được.
- Mỗi trang tối đa 100 dòng, giống mọi danh sách dùng `Paganation`.

### 5.5 Thông báo

Code: [Features/Notifications](../../SocialBackEnd/Application/Features/Notifications/)

`NotificationSender` là đường duy nhất tạo thông báo: ghi MySQL trước, đẩy SignalR sau. Người đang offline vẫn thấy khi quay lại. Trước khi ghi, nó bỏ qua người đã được báo về cùng một việc. Lần đầu tải 50 thông báo; cũ hơn thì gọi `GetOlderNotifications(beforeId)` trên hub.

### 5.6 Chat

Code: [Features/Chat](../../SocialBackEnd/Application/Features/Chat/). Chi tiết: [chat-and-call-system.vi.md](chat-and-call-system.vi.md)

```mermaid
flowchart LR
    HUB[ChatHub] & CTL[ChatController] --> S[SendMessage]
    S --> L[IChatRateLimiter<br/>Redis]
    S --> P[ChatAccessPolicy<br/>MySQL]
    S --> D[ChatMessageDelivery]
    D --> CA[(Cassandra)]
    D --> RT[SignalR tới thành viên]
    D --> Q[Hàng đợi trong bộ nhớ]
    Q --> K[[Kafka]]
    K -->|làn Fast| U[UpdateInboxPreview]
    K -->|làn ChatSearch| I[IndexChatMessage]
    Q -.->|Kafka lỗi, bỏ qua 30 giây| U & I
```

- Elasticsearch ngừng thì `IndexChatMessage` chờ, và tin được bù khi nó chạy lại. Preview không bị ảnh hưởng, kể cả khi Kafka cũng hỏng.

- Người nhận thấy tin ngay sau khi Cassandra ghi xong. Preview và tìm kiếm cập nhật sau.
- Chat **không** dùng outbox, vì tin nhắn ở Cassandra không chung transaction với MySQL. Server chết đột ngột có thể làm thiếu vài preview, nhưng không mất tin nhắn đã ghi.
- Ảnh được quét virus ở nền. Tin đến ngay, còn ảnh hiện "Đang kiểm tra" cho tới khi `CheckChatImages` gửi `chat.message.updated`.
- `RequireAsync` chỉ nạp người đang thao tác, danh sách người nhận là truy vấn riêng chỉ lấy id. Chỉ use case sửa hoặc liệt kê thành viên mới gọi `RequireWithMembersAsync`.
- `ChatMessageDelivery` dùng chung cho tin của người dùng và nhật ký cuộc gọi.

### 5.7 Gọi thoại và video

Code: [Features/Calls](../../SocialBackEnd/Application/Features/Calls/). Chi tiết: [voice-and-video-call.vi.md](voice-and-video-call.vi.md)

```mermaid
flowchart LR
    HUB[ChatHub] --> C[StartCall, AcceptCall, ExitCall]
    WK[CallTimeoutWorker] --> X[ExpireCalls]
    WH[LiveKit webhook] --> M[SetCallMedia]
    C & X & M --> R[ICallRegistry<br/>Redis, compare-and-set]
    R --> S[CallSession<br/>quy tắc]
    C & X --> P[CallPublisher<br/>SignalR và nhật ký chat]
```

- Trạng thái nằm trong Redis nên nhiều server cùng xử lý được một cuộc gọi, và khởi động lại không làm mất.
- `CallSession` giữ mọi quy tắc. Registry chỉ lo đọc, ghi và phát hiện va chạm.
- Hình và tiếng đi thẳng tới LiveKit, không qua backend.

### 5.8 Cache cho quản trị

[CacheController.cs](../../SocialBackEnd/Presentation/Controllers/CacheController.cs) đọc và xóa cache trực tiếp, chỉ dành cho `Role_Admin`.

### 5.9 Quét virus cho tệp tải lên

Code: [FileScanner.cs](../../SocialBackEnd/Application/Features/Media/FileScanner.cs), [Infrastructure/ClamAv](../../SocialBackEnd/Infrastructure/ClamAv/). Lý do và đánh đổi: [bài 16](refactor-design-patterns.vi.md#bài-16)

- Link ảnh giữ nguyên trong nửa giờ trên mọi server để trình duyệt cache được, và sống 60 đến 90 phút.
- Mọi tệp được lưu ở trạng thái ẩn, quét ở làn Background, rồi mới hiện cho người khác.
- Máy quét không trả lời rõ ràng thì tệp **tiếp tục bị ẩn**. Sau 3 lần thử, sự kiện vào dead-letter.
- `VirusScan:Enabled=false` coi mọi tệp là sạch, chỉ dùng cho máy dev không chạy ClamAV.
- Cổng của ClamAV chỉ mở cho chính máy đó, vì nó không có mật khẩu.

### 5.10 Cộng đồng

Code: [Features/Communities](../../SocialBackEnd/Application/Features/Communities/), [CommunityController.cs](../../SocialBackEnd/Presentation/Controllers/CommunityController.cs)

| Việc | API |
|---|---|
| Tạo, liệt kê, xem | `POST`, `GET /api/Community`, `GET /api/Community/{id}` |
| Tham gia (hoặc xin tham gia), rời | `PUT`, `DELETE /api/Community/{id}/membership` |
| Sửa (gồm nội quy), xóa (chủ) | `PUT`, `DELETE /api/Community/{id}` |
| Đọc nội quy | `GET /api/Community/{id}/rules` |
| Xem người chờ duyệt, thành viên, người bị cấm (quản lý) | `GET /api/Community/{id}/members?status=PendingApproval\|Active\|Banned` |
| Duyệt, từ chối, cấm, bỏ cấm (quản lý) | `POST /api/Community/{id}/members/{publicId}/accept\|decline\|ban\|unban` |
| Đặt hoặc thôi quản lý, chuyển quyền sở hữu (chủ) | `POST /api/Community/{id}/members/{publicId}/promote\|demote\|makeowner` |
| Gỡ bài khỏi cộng đồng (quản lý) | `DELETE /api/Community/{id}/articles/{articleId}` |
| Đọc bài | `GET /api/Article/list/Community?community={id}` |
| Đăng bài | `POST /api/Article/create` kèm `ComunityId` |

- **Công khai:** ai cũng đọc và tham gia được, nhưng chỉ thành viên được đăng. Bài vẫn qua kiểm duyệt và vẫn xuất hiện ở bảng tin chung.
- **Kín:** ai cũng tìm thấy tên, nhưng chỉ thành viên đọc được bài, và người quản lý duyệt từng người. Bài không lên bảng tin chung và không gửi thông báo hay email cho follower của tác giả. Điều kiện nằm ở [ArticleVisibility.cs](../../SocialBackEnd/Infrastructure/Persistence/Repositories/ArticleVisibility.cs).
- Công khai chuyển thành kín được, nhưng không có chiều ngược lại, vì bài viết cho thành viên sẽ bị lộ.
- **Vai trò:** mỗi cộng đồng có đúng một chủ. Quản lý chỉ quyết định về thành viên thường; chủ quyết định mọi việc. Quyền đọc từ cột `Role` của bảng thành viên, còn `CreatedByUserId` chỉ là lịch sử. Rời hoặc bị cấm thì mất vai trò.
- **Cấm:** người bị cấm không đăng, không bình luận và không vào lại được, và mất phòng chat ngay. Ở cộng đồng công khai họ vẫn đọc được bài.
- **Gỡ bài:** bài chỉ rời cộng đồng, vẫn thuộc về tác giả, và tác giả được báo. Bài của cộng đồng công khai vẫn công khai; bài của cộng đồng kín chuyển thành "ẩn". Quản lý không gỡ được bài của chủ hoặc quản lý khác. Gỡ bài khỏi toàn hệ thống vẫn là việc của người kiểm duyệt. Tác giả còn là thành viên thì đăng lại vào cộng đồng được; muốn chặn thì cấm người đó.
- **Bài đang bị khóa trong cộng đồng kín** không chuyển thành "ẩn" mà thành "bị kiểm duyệt gỡ", cả khi gỡ bài lẫn khi xóa cộng đồng. Nếu không, tác giả có thể sửa và đăng lại để thoát lệnh khóa.
- **Xóa:** phòng chat, danh sách thành viên và thông báo liên quan mất theo. Tin chat trong Cassandra, ảnh và chỉ mục tìm kiếm được xóa ở chạy nền; bài viết thuộc về tác giả nên được giữ. Bài của cộng đồng kín chuyển thành "ẩn", chỉ tác giả thấy.
- Tên được đổi thành `Slug` không dấu và slug là duy nhất, nên "Lập trình" và "lap trinh" không cùng tồn tại.
- Phòng chat đi theo tư cách thành viên: tham gia là thấy, rời là mất. `ChatAccessPolicy` đã có sẵn luật này.
- Chủ phải chuyển quyền sở hữu rồi mới rời được. Khi rời, dòng dữ liệu vẫn còn, nên người bị cấm không thoát lệnh cấm bằng cách rời rồi vào lại.
- **Bình luận trực tiếp:** với bài mà không phải ai cũng đọc được, SignalR chỉ gửi id. Trình duyệt hỏi lại API, nơi quyền được kiểm tra. Vì vậy người vừa bị cấm không nhận được nội dung mới dù trang còn mở.
- **Ghi muộn:** tin nhắn hoặc cảm xúc được gửi đúng lúc xóa có thể được ghi sau khi đã dọn, kể cả khi server sập ngay sau đó. Vì vậy lệnh xóa hẹn sẵn lượt dọn thứ hai sau 10 phút trong outbox.
- **Chưa có:** giải thích dài cho từng điều nội quy. Cột `MemberCount`, `PostCount` chưa được dùng; số thành viên được đếm trực tiếp.

## 6. Chạy nhiều server

| Phần | Nhiều server cùng chạy? | Nhờ đâu |
|---|---|---|
| REST | Được | Không giữ trạng thái |
| SignalR | Được, cần sticky session ở load balancer | Backplane Redis |
| Cuộc gọi, online, giới hạn chat | Được | Redis |
| Outbox relay | Được | Mỗi lúc một server, giữ quyền trong Redis |
| Kafka consumer | Được, tối đa bằng số partition | Consumer group |
| Giới hạn REST | Mỗi server đếm riêng: N server cho phép gấp N lần. Sau proxy phải khai báo `ReverseProxy:Known` | Chấp nhận |

Phần này mới được kiểm chứng bằng test với Redis thật, chưa chạy thử hai backend cạnh nhau.

## 7. Khi nào làm thêm

Đừng làm trước. Mỗi mục có dấu hiệu để bắt đầu:

| Dấu hiệu | Việc nên làm |
|---|---|
| Log báo use case quá 500 ms | Xem câu truy vấn của đúng use case đó trước |
| Làn Background hoặc MassEmail tồn đọng ngày càng nhiều | Tăng partition và số server |
| ClamAV hoặc Gemini hay ngừng lâu và dead-letter đầy bài chờ duyệt | Cho adapter của chúng ném `ServiceUnavailableException`, sau khi tách làn riêng |
| Tìm bài viết chậm, hoặc cần tìm không dấu | Chép bài viết vào Elasticsearch như tin chat |
| Cần biểu đồ độ trễ theo thời gian | Xuất số liệu của các làn cho Prometheus |
| Hàng trăm cuộc gọi cùng lúc | Tách mỗi cuộc gọi một key Redis |
| MySQL quá tải vì đọc | Thêm read replica cho `IArticleReadStore` |
| Hai nhóm cùng sửa một project và cản nhau | Tách project theo chức năng |
| Cần chặn chính xác số request | Đưa giới hạn REST vào Redis |

Cách thêm một use case mới, từng bước: xem [cuối tài liệu pattern](refactor-design-patterns.vi.md#thêm-một-use-case-mới-từng-bước).
