# Tài liệu hệ thống SocialTech

Dành cho người mới vào dự án: hệ thống làm được gì, ai được làm gì, dữ liệu đi đâu, chạy và xử lý sự cố ra sao. Không cần biết code trước.

- Muốn hiểu **code được chia thế nào**: đọc [backend-architecture.vi.md](backend-architecture.vi.md).
- Muốn hiểu **vì sao viết như vậy**: đọc [refactor-design-patterns.vi.md](refactor-design-patterns.vi.md).

## 1. Hệ thống làm được gì

| Nhóm | Chức năng | Màn hình | Chi tiết |
|---|---|---|---|
| Tài khoản | Đăng ký, xác minh email, đăng nhập nhiều thiết bị, quên và đổi mật khẩu | `/register`, `/login` | [5.1](backend-architecture.vi.md#51-đăng-nhập) |
| Người dùng | Hồ sơ, theo dõi, tài khoản riêng tư, tìm người | `/profile` | [5.2](backend-architecture.vi.md#52-người-dùng-và-theo-dõi) |
| Bài viết | Đăng, sửa, bản nháp, lưu, thả cảm xúc, bình luận, tìm kiếm | `/news`, `/articles/new` | [5.3](backend-architecture.vi.md#53-bài-viết-kiểm-duyệt-và-bảng-tin) |
| Kiểm duyệt | AI kiểm tra, báo cáo, khiếu nại, hàng đợi cho người duyệt | `/moderation` | [5.3](backend-architecture.vi.md#53-bài-viết-kiểm-duyệt-và-bảng-tin) |
| Cộng đồng | Công khai hoặc kín, nội quy, quản lý, cấm, phòng chat riêng | `/communities` | [5.10](backend-architecture.vi.md#510-cộng-đồng) |
| Chat | 1-1, nhóm, cộng đồng, ảnh, tìm tin nhắn, chặn | `/chat` | [chat-and-call-system](chat-and-call-system.vi.md) |
| Gọi | Thoại và video | Trong `/chat` | [voice-and-video-call](voice-and-video-call.vi.md) |
| Thông báo | Trong app theo thời gian thực, và email khi có bài mới | Chuông trên thanh menu | [5.5](backend-architecture.vi.md#55-thông-báo) |

## 2. Ai được làm gì

Có **hai loại vai trò** và chúng độc lập với nhau. Người kiểm duyệt của hệ thống không tự động là quản lý của một cộng đồng, và ngược lại.

### Vai trò trong toàn hệ thống

| Việc | Khách | Thành viên | Moderator | Admin |
|---|---|---|---|---|
| Đăng ký, đăng nhập, đặt lại mật khẩu | Có | Có | Có | Có |
| Đọc, đăng bài, chat, tham gia cộng đồng | | Có | Có | Có |
| Báo cáo và khiếu nại | | Có | Có | Có |
| Xem hàng đợi, gỡ, khóa, khôi phục nội dung **của người khác** | | | Có | Có |
| Cấp hoặc thu vai trò Moderator | | | | Có |
| Đọc và xóa cache, xem và phát lại dead-letter | | | | Có |

Admin đầu tiên phải đặt trực tiếp trong database. Role được khai báo ở [UserRole.cs](../../SocialBackEnd/Common/Enum/UserRole.cs).

### Vai trò trong một cộng đồng

| Việc | Người ngoài | Thành viên | Quản lý | Chủ |
|---|---|---|---|---|
| Đọc bài của cộng đồng công khai | Có | Có | Có | Có |
| Đọc bài của cộng đồng kín | | Có | Có | Có |
| Đăng bài, vào phòng chat | | Có | Có | Có |
| Duyệt người xin vào, cấm, bỏ cấm | | | Thành viên thường | Mọi người |
| Gỡ bài khỏi cộng đồng | | | Của mình và thành viên thường | Mọi bài |
| Sửa thông tin và nội quy, đặt quản lý, chuyển quyền, xóa cộng đồng | | | | Có |

Người bị cấm: như người ngoài, thêm là không bình luận và không xin vào lại được.

### Khi nào chat được với nhau

- **1-1:** hai người theo dõi lẫn nhau và không ai chặn ai.
- **Cộng đồng:** đang là thành viên. Rời hoặc bị cấm thì mất phòng chat ngay.

## 3. Ba hành trình chính

### 3.1. Từ đăng ký đến bài viết đầu tiên

```mermaid
sequenceDiagram
    participant U as Người dùng
    participant S as Hệ thống
    participant N as Việc nền
    U->>S: đăng ký
    S-->>U: "hãy kiểm tra email"
    N-->>U: email có link xác minh
    U->>S: bấm nút xác minh, rồi đăng nhập
    U->>S: đăng bài kèm ảnh
    S-->>U: "đang kiểm duyệt", chỉ mình thấy
    N->>N: quét virus, rồi AI kiểm tra
    N-->>U: bài lên bảng tin, hoặc thông báo bị từ chối
    N-->>S: báo cho người theo dõi trong app và qua email
```

Điều người dùng hay thắc mắc: bài không hiện ngay với người khác. Đó là chủ ý, không phải lỗi.

### 3.2. Khi nội dung bị từ chối

| Ai gỡ | Tác giả làm được gì |
|---|---|
| AI | Sửa nội dung rồi gửi lại, hoặc khiếu nại |
| Người kiểm duyệt | Chỉ khiếu nại. Đã bị bác thì không khiếu nại lại được |
| Quản lý cộng đồng | Bài vẫn là của tác giả, chỉ rời khỏi cộng đồng đó |

### 3.3. Một tin nhắn

1. Tin được ghi vào Cassandra rồi đẩy ngay tới người nhận.
2. Dòng xem trước trong hộp thư và chỉ mục tìm kiếm cập nhật sau, thường dưới một giây.
3. Ảnh hiện "Đang kiểm tra" cho tới khi quét virus xong.

## 4. Dữ liệu nằm ở đâu

| Dữ liệu | Nơi giữ bản chính | Bản sao | Mất bản sao thì sao |
|---|---|---|---|
| Tài khoản, bài viết, bình luận, cộng đồng, thông báo | MySQL | Trang đầu bảng tin trong Redis, 30 giây | Tự đọc lại từ MySQL |
| Tin nhắn và cảm xúc của tin | Cassandra | Tin nhắn trong Elasticsearch | Không tìm thấy tin cũ cho tới khi chép lại |
| Ảnh, video | MinIO | Trình duyệt giữ khoảng nửa giờ | Tự tải lại |
| Đang online, cuộc gọi, giới hạn tốc độ, token bị thu hồi, link xác minh và đặt lại mật khẩu | Redis | Không có | Cuộc gọi đang diễn ra bị mất, link trong email phải xin lại. Access token đã đăng xuất có thể dùng lại tới khi hết hạn |
| Việc nền đang chờ | Bảng outbox trong MySQL, rồi Kafka | | Phần còn trong outbox không mất khi Kafka hỏng |

**Cần sao lưu:** MySQL, Cassandra và MinIO. Kafka, Redis và Elasticsearch không cần: mất chúng chỉ mất dữ liệu ngắn hạn hoặc bản sao.

### Xóa thì cái gì mất

| Xóa | Mất theo | Được giữ |
|---|---|---|
| Bài viết | Bình luận, cảm xúc, tệp | Bài đang có báo cáo chờ xử lý thì không xóa được |
| Tin nhắn | Nội dung và ảnh | Một dòng "đã xóa" |
| Cộng đồng | Thành viên, phòng chat, toàn bộ tin và ảnh chat | Bài viết, thuộc về tác giả. Bài của cộng đồng kín bị ẩn |

## 5. Frontend nói chuyện với backend

| Kênh | Dùng cho | Code |
|---|---|---|
| REST `/api/...` | Mọi thao tác thông thường | [http-client.ts](../../../SocialFrontend/social-tech-fe/src/shared/api/http-client.ts) |
| SignalR `/notificationHub` | Thông báo, bình luận mới của bài đang mở | [NotificationHub.cs](../../SocialBackEnd/Infrastructure/Notifications/Internal/NotificationHub.cs) |
| SignalR `/chatHub` | Tin nhắn, đang gõ, đã xem, online, báo cuộc gọi | [ChatHub.cs](../../SocialBackEnd/Infrastructure/chat/ChatHub.cs) |
| WebRTC | Hình và tiếng, đi thẳng tới LiveKit | [call-provider.tsx](../../../SocialFrontend/social-tech-fe/src/providers/call-provider.tsx) |

- Access token gửi trong header `Authorization`; refresh token nằm trong cookie mà JavaScript không đọc được.
- Danh sách dài tải tiếp bằng `before=<id cuối>` (bảng tin, bài viết) hoặc `Page` và `Limit` (thành viên, bình luận).
- Tên sự kiện chat nằm trong `ChatEvents` ở [IChatRealtime.cs](../../SocialBackEnd/Application/Ports/Outbound/Chat/IChatRealtime.cs).
- **Quy tắc:** ẩn nút ở frontend chỉ để dễ dùng. Quyền luôn do backend quyết định.

## 6. Chạy trên máy dev

1. Tạo `SocialBackEnd/.env.prod` với các biến mà [docker-compose.yml](../../SocialBackEnd/docker-compose.yml) cần. File này không được commit.
2. Trong `SocialBackEnd`, bật các dịch vụ: `docker compose --env-file .env.prod up -d`.
3. Tạo bảng: `dotnet ef database update`. Backend **không** tự chạy migration.
4. Chạy backend: `dotnet run --launch-profile http`, địa chỉ `http://localhost:5019`.
5. Trong `SocialFrontend/social-tech-fe`: `npm install`, rồi `npm run dev`, địa chỉ `http://localhost:3000`.
6. Mở `http://localhost:5019/health/ready` để biết dịch vụ nào chưa sẵn sàng.

Máy yếu có thể bỏ bớt:

| Không chạy | Cần đặt | Hệ quả |
|---|---|---|
| ClamAV | `VirusScan:Enabled=false` | Mọi tệp được coi là sạch |
| Gemini | `Moderation:Enabled=false` | Bài lên thẳng sau khi quét virus |
| Elasticsearch | Không cần | Không tìm được tin nhắn |
| LiveKit | Không cần | Không gọi được |

### Cấu hình quan trọng

Đặt bằng biến môi trường, thay `:` bằng `__` (ví dụ `Moderation__Enabled`).

| Khóa | Ý nghĩa |
|---|---|
| `ConnectionStrings:DefaultConnection`, `jwt:SecretKey` | Bí mật. Không dùng giá trị trong `appsettings.json` cho server thật |
| `FRONTEND_URL` | Gốc của link trong email. Thiếu thì link dẫn về `localhost` |
| `NEXT_PUBLIC_API_BASE_URL` | Địa chỉ backend, đọc **lúc build** frontend. Đổi thì phải build lại |
| `Cors:Origins` | Địa chỉ frontend được phép gọi |
| `ReverseProxy:Known` | IP của proxy. Thiếu thì mọi khách chưa đăng nhập dùng chung một giới hạn request |
| `Minio:Endpoint` | Cổng **API** của MinIO. Trong docker-compose là 9000; 9001 là trang quản trị và backend sẽ báo lỗi. `appsettings.json` đang ghi 9001, nên phải đặt `Minio__Endpoint=localhost:9000` |

## 7. Vận hành và sự cố

| Hiện tượng | Nguyên nhân thường gặp | Việc cần làm |
|---|---|---|
| Bài viết mãi "đang kiểm duyệt" | ClamAV hoặc Gemini ngừng, hoặc Kafka hỏng | Xem `/health/ready` và `GET api/DeadLetter/status`; sửa xong thì `POST api/DeadLetter/replay` |
| Admin nhận thông báo có tin trong dead-letter | Một việc nền hỏng 3 lần | Đọc log để biết lý do, sửa, rồi phát lại. Kafka chỉ giữ tin 7 ngày |
| Ảnh chat mãi "Đang kiểm tra" | ClamAV ngừng | Như trên |
| Đăng nhập báo 403 dù đúng mật khẩu | Email chưa xác minh | Bấm "Gửi lại email xác minh" ở trang đăng nhập |
| Link trong email dẫn về `localhost` | Thiếu `FRONTEND_URL` | Đặt biến rồi khởi động lại |
| Mọi thao tác đều lỗi, kể cả đăng nhập | Redis hoặc MySQL ngừng; `/health/ready` báo cái nào | Bật lại dịch vụ đó |
| Tìm tin nhắn không ra | Elasticsearch ngừng | Bật lại; tin được bù tự động |
| Nhiều lỗi 429 | Một người vượt giới hạn, hoặc thiếu `ReverseProxy:Known` | Kiểm tra cấu hình proxy trước |

**Khi một dịch vụ hỏng, phần còn lại vẫn chạy:**

| Hỏng | Vẫn dùng được | Không dùng được |
|---|---|---|
| Kafka | Đọc, đăng bài, chat | Bài mới phải chờ duyệt; thông báo và email đến muộn |
| Elasticsearch | Tất cả, trừ tìm tin nhắn | Tìm tin nhắn |
| Máy chủ thư | Tất cả, trừ email | Đăng ký mới và quên mật khẩu |
| Cassandra | Bài viết, cộng đồng | Chat |
| MinIO | Đọc và viết chữ | Tải lên và xem ảnh, video |
| Redis | | Gần như toàn bộ: mỗi request đều hỏi Redis xem token có bị thu hồi không |
| MySQL | | Gần như toàn bộ |

## 8. Giới hạn hiện tại

- Chưa chạy thử với hai backend cạnh nhau, và chưa kiểm tra với Gemini, Gmail, MinIO, LiveKit thật trong đợt refactor.
- AI chưa xem nội dung video, và chưa xem ảnh trong bình luận.
- CI chưa chạy test.
- `appsettings.json` đã commit có chứa khóa JWT và mật khẩu MySQL. Phải đổi trước khi dùng cho server thật.

## 9. Từ hay gặp

| Từ | Nghĩa trong dự án này |
|---|---|
| Làn (lane) | Một nhóm việc nền chạy riêng, chậm cũng không kéo chậm nhóm khác |
| Outbox | Bảng giữ sự kiện chờ gửi, ghi cùng lúc với dữ liệu nên không thất lạc |
| Dead-letter | Nơi chứa việc nền đã hỏng 3 lần, chờ người xử lý |
| Port, adapter | Lời khai "tôi cần gì", và phần code đáp ứng nó bằng một công nghệ cụ thể |
| Handler | Đoạn code thực hiện đúng một việc của người dùng |
| `PublicId` | Mã người dùng được phép lộ ra ngoài, khác với id số trong database |
