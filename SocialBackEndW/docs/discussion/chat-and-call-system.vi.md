# Hệ thống chat và gọi thoại/video của SocialTech

Tài liệu cho người mới vào dự án: chức năng có gì, một tin nhắn và một cuộc gọi đi qua những đâu, vì sao thiết kế như vậy, còn giới hạn nào. Mỗi phần có **Keyword** để tự tìm hiểu thêm.

Các tài liệu chat cũ trong thư mục này (`chat-design-strategies-seminar.md`, `chat-realtime-system-design.vi.md`, `chat-usage-flow.vi.md`, `chat-system-design-seminar.md`) mô tả bản trước. Chỗ nào khác nhau thì theo tài liệu này.

## Mục lục

1. [Chức năng](#1-chức-năng)
2. [Kiến trúc tổng quan](#2-kiến-trúc-tổng-quan)
3. [Luồng gửi một tin nhắn](#3-luồng-gửi-một-tin-nhắn)
4. [Tối ưu tốc độ gửi tin](#4-tối-ưu-tốc-độ-gửi-tin)
5. [Quyền truy cập](#5-quyền-truy-cập)
6. [Lưu trữ tin nhắn](#6-lưu-trữ-tin-nhắn)
7. [Ảnh, trả lời, biểu cảm, sửa, xóa](#7-ảnh-trả-lời-biểu-cảm-sửa-xóa)
8. [Chưa đọc, đã xem, đang gõ, online](#8-chưa-đọc-đã-xem-đang-gõ-online)
9. [Tìm kiếm tin nhắn](#9-tìm-kiếm-tin-nhắn)
10. [Gọi thoại và video](#10-gọi-thoại-và-video)
11. [Frontend](#11-frontend)
12. [Lỗi đã sửa và lý do](#12-lỗi-đã-sửa-và-lý-do)
13. [Chạy trên Ubuntu bằng Docker](#13-chạy-trên-ubuntu-bằng-docker)
14. [Kiểm tra](#14-kiểm-tra)
15. [Giới hạn và bước tiếp theo](#15-giới-hạn-và-bước-tiếp-theo)

## 1. Chức năng

| Chức năng | 1-1 | Nhóm | Cộng đồng |
|---|---|---|---|
| Ai được tham gia | Hai người theo dõi lẫn nhau | Người được thành viên mời, phải theo dõi lẫn nhau với người mời; tối đa 250 | Mọi thành viên đang hoạt động |
| Gửi chữ (tối đa 4000 ký tự), emoji, ảnh | Có | Có | Có |
| Trả lời, thả biểu cảm, sửa, xóa với mọi người | Có | Có | Có |
| Tìm tin nhắn (Ctrl+F) | Có | Có | Có |
| Số tin chưa đọc | Có | Có | Có |
| Tắt thông báo | Có | Có | Có |
| Chặn người dùng | Có | Không | Không |
| Đang gõ, đã xem | Có | Nhóm tối đa 20 người | Không |
| Biệt danh | Có | Có | Không |
| Quản lý thành viên | Không | Đổi tên, thêm, xóa, rời nhóm | Quản lý ở phần cộng đồng |
| Gọi thoại, video | Có | Nhóm tối đa 20 người | Không |

Ảnh: JPG, PNG, WebP, mỗi ảnh tối đa 10 MB, mỗi tin tối đa 5 ảnh. Có thể dán ảnh từ clipboard.

Có hai nơi để chat, dùng chung một component `ChatPanel`:

- **Trang `/chat`**: hai cột. Cuộc trò chuyện đang mở nằm trong URL (`/chat?c=...`) nên tải lại trang vẫn giữ nguyên.
- **Khung nổi**: chạy ở mọi trang khác, mở tối đa 3 khung. Khung nổi tự ẩn khi vào `/chat`.

## 2. Kiến trúc tổng quan

```mermaid
flowchart LR
    B[Trình duyệt] <-->|SignalR: tin nhắn, báo hiệu cuộc gọi| H[ChatHub]
    B -->|REST: lịch sử, ảnh, nhóm, tìm kiếm| C[ChatController]
    H --> A[Features/Chat, Features/Calls]
    C --> A
    A --> S[(MySQL: hội thoại, thành viên)]
    A --> K[(Cassandra: tin nhắn, biểu cảm)]
    A --> R[(Redis: chống gửi trùng, online,<br/>cuộc gọi, giới hạn tốc độ)]
    H <-->|backplane giữa các server| R
    A --> M[(MinIO: ảnh)]
    A -->|hàng đợi trong bộ nhớ| W[SideEffectWorker]
    W --> Q[Kafka]
    Q -->|làn Fast| P[UpdateInboxPreview]
    Q -->|làn ChatSearch| I[IndexChatMessage]
    W -.->|Kafka lỗi| P & I
    P --> S
    I --> E[(Elasticsearch: tìm kiếm)]
    B <-->|WebRTC: hình và tiếng| L[LiveKit]
```

Backend theo **Hexagonal Architecture**: `Application` chỉ biết các interface (port), `Infrastructure` cài đặt chúng. Nhờ vậy test chạy được toàn bộ luật nghiệp vụ mà không cần Cassandra, Redis hay LiveKit.

| Tầng | File chính |
|---|---|
| Cửa vào | `Presentation/Controllers/ChatController.cs`, `Infrastructure/chat/ChatHub.cs` |
| Nghiệp vụ | `Application/Features/Chat/*`, `Application/Features/Calls/*` (mỗi use case một file) |
| Domain | `Domain/Entities/ChatMessage.cs`, `ChatConversation.cs`, `CallSession.cs` |
| Hạ tầng | `Infrastructure/chat/*`, `Infrastructure/Call/*`, `Infrastructure/Elasticsearch/ElasticsearchChatSearchIndex.cs` |

**Vì sao dùng nhiều loại kho dữ liệu?** Mỗi kho phục vụ một kiểu truy cập. Thành viên và quyền cần quan hệ và transaction nên ở MySQL. Tin nhắn chỉ ghi thêm và đọc theo thời gian trong một hội thoại nên hợp với Cassandra. Tìm theo từ cần chỉ mục đảo ngược nên ở Elasticsearch. Cái giá là dữ liệu ở các kho không cập nhật cùng lúc, xem [phần 4](#4-tối-ưu-tốc-độ-gửi-tin).

**Hướng khác:** với vài nghìn người dùng, một PostgreSQL duy nhất (kèm `pg_trgm` để tìm kiếm) là đủ và dễ vận hành hơn nhiều. Dự án giữ các kho hiện tại vì chúng đã có sẵn và mục tiêu là học cách phối hợp chúng.

**Keyword:** hexagonal architecture, ports and adapters, polyglot persistence, eventual consistency, CQRS

## 3. Luồng gửi một tin nhắn

```mermaid
sequenceDiagram
    participant A as Trình duyệt A
    participant S as SendMessage
    participant R as Redis
    participant C as Cassandra
    participant B as Trình duyệt B
    participant W as Worker
    A->>A: Hiện ngay tin "Đang gửi"
    A->>S: SendMessage(clientMessageId)
    S->>S: Kiểm tra nội dung và quyền (MySQL)
    S->>R: SET NX clientMessageId
    S->>C: Ghi tin nhắn
    S-->>W: Đưa vào hàng đợi, không chờ
    S->>B: chat.message.created
    S->>A: Trả tin đã lưu, thay cho tin tạm
    W->>W: Kafka, preview inbox, chỉ mục tìm kiếm
```

Ba điểm cần hiểu:

1. **Hiện trước, xác nhận sau (optimistic UI).** Tin xuất hiện ngay khi nhấn Enter. Nếu lỗi, tin chuyển sang trạng thái có nút "Gửi lại".
2. **Gửi lại không tạo tin trùng (idempotency).** Trình duyệt tạo `clientMessageId` một lần cho mỗi tin. Redis giữ cặp *id tin + thời gian gửi* của lần đầu. Lần gửi lại dùng đúng cặp đó, nên kể cả khi lần đầu chết giữa chừng thì lần sau cũng ghi vào **cùng một dòng** Cassandra.
3. **Gửi theo người, không theo phòng.** Server lấy danh sách thành viên từ MySQL cho từng sự kiện rồi gửi tới các user id. Bản cũ dùng SignalR group, nên người đã bị xóa vẫn nhận tin cho tới khi mất kết nối.

**Vì sao không giữ SignalR group?** Group nhanh hơn một chút vì khỏi truy vấn thành viên, nhưng phải đồng bộ mỗi khi có người vào, ra, bị cấm. Quên một chỗ là lộ tin nhắn. Một truy vấn SQL có index rẻ hơn rủi ro đó.

**Keyword:** optimistic UI, idempotency key, Redis SET NX, at-least-once delivery, fan-out on write, SignalR user vs group

## 4. Tối ưu tốc độ gửi tin

### Vấn đề của bản cũ

Bản cũ **chờ Kafka xác nhận xong mới gửi tin cho người nhận**. Khi Kafka chậm hoặc chết, người gửi phải chờ tới khi thư viện Kafka hết thời gian (mặc định của `message.timeout.ms` là 5 phút). Consumer Kafka lại dùng chung vòng lặp với việc gửi email, nên một email chậm cũng làm chậm preview của chat.

### Cách làm mới

Chỉ giữ trên đường gửi những việc người dùng cần để thấy tin: kiểm tra quyền, chống trùng, ghi Cassandra, phát SignalR. Việc còn lại chạy nền.

| Việc | Trước | Sau |
|---|---|---|
| Ghi Kafka | Người gửi phải chờ | Chạy nền, tối đa 3 giây; lỗi thì bỏ qua Kafka 30 giây và xử lý ngay trong tiến trình |
| Preview inbox, chỉ mục tìm kiếm | Phụ thuộc Kafka | Chạy nền, có đường dự phòng |
| Câu lệnh Cassandra | Phân tích lại | Prepared statement, dùng lại |
| Kết nối Cassandra | Mở ở tin đầu tiên | Mở sẵn khi khởi động |
| Trên màn hình người gửi | Chờ server | Hiện ngay |

### Số đo

| Phép đo | Kết quả |
|---|---|
| Bản cũ, Kafka treo | Test gửi tin hết thời gian chờ |
| Bản mới, thời gian xử lý ở server, 157 tin | Trung vị 2,3–2,9 ms; p95 7–15 ms (3 lần chạy) |
| Bản mới, từ lúc gõ ở A tới khi hiện ở B, 20 tin | Trung vị 50–62 ms, gồm cả thời gian công cụ điều khiển trình duyệt |

**Đọc số này cho đúng:** đo trên một máy, code thật, nhưng MySQL được thay bằng SQLite, còn Cassandra và Redis thay bằng bộ nhớ. Số này cho thấy *phần code* không còn là nút thắt; nó **không phải** độ trễ khi chạy thật. Khi chạy thật, xem dòng log `SendMessageCommand took ... ms` (mức Debug, hoặc Warning khi quá 500 ms).

**Hướng khác:** *transactional outbox* bảo đảm không mất việc nền khi server chết, và dự án dùng nó cho bài viết và bình luận (`OutboxRelayWorker`). Chat chưa dùng vì tin nhắn nằm ở Cassandra, không chung transaction với bảng outbox ở MySQL. Hiện tại nếu server chết đột ngột, vài preview hoặc bản ghi tìm kiếm có thể thiếu, nhưng **tin nhắn thì không mất**.

**Keyword:** hot path, tail latency p95 p99, System.Threading.Channels, BackgroundService, circuit breaker, transactional outbox, prepared statement

## 5. Quyền truy cập

Mọi thao tác đều đi qua `ChatAccessPolicy.RequireAsync`:

- 1-1 và nhóm: phải là thành viên chưa rời.
- Cộng đồng: phải là thành viên đang hoạt động, không bị cấm.
- Không có quyền thì trả lỗi "không tìm thấy", để người ngoài không dò được hội thoại nào tồn tại.
- Nhắn 1-1, tạo nhóm, mời người: phải theo dõi lẫn nhau. Nếu không, ai cũng kéo được người lạ vào nhóm.

**Vì sao gom vào một lớp?** Bản cũ kiểm tra rải rác, và hàm kiểm tra xử lý nhóm như cộng đồng nên nhóm luôn bị từ chối. Một luật ở một chỗ thì chỉ phải đúng một lần.

**Keyword:** broken access control (OWASP A01), IDOR, authorization policy, defense in depth

## 6. Lưu trữ tin nhắn

```sql
PRIMARY KEY ((conversation_key), sent_at_utc, message_id)
WITH CLUSTERING ORDER BY (sent_at_utc DESC, message_id DESC)
```

- `conversation_key` là **partition key**: mọi tin của một hội thoại nằm cạnh nhau, đọc 50 tin mới nhất chỉ chạm một partition.
- Muốn sửa hay xóa phải có đủ khóa, nên FE luôn gửi cặp `messageId` và `sentAtUtc`. Đó là lý do `ChatMessageRef` có hai trường.
- Thời gian được cắt về mili giây vì Cassandra chỉ lưu tới đó. Nếu không cắt, tìm lại tin vừa gửi sẽ không khớp.
- Tải tin cũ dùng **cursor** (`beforeUtc`) thay cho `OFFSET`, vì `OFFSET` càng sâu càng chậm và lệch khi có tin mới.

Biểu cảm ở bảng riêng `chat_message_reactions`, khóa gồm người dùng. Mỗi người có một dòng cho mỗi tin nên hai người thả cùng lúc không ghi đè nhau.

**Hạn chế:** partition của hội thoại rất lớn sẽ phình to mãi. Cách xử lý thường dùng là thêm "tháng" vào partition key (bucketing).

**Keyword:** wide-column store, partition key, clustering key, time bucketing, tombstone, keyset pagination

## 7. Ảnh, trả lời, biểu cảm, sửa, xóa

**Ảnh** đi hai bước: tải lên trước (`POST /api/Chat/images`), rồi gửi tin kèm `attachmentKeys`.

- Server đọc **byte đầu của file** để biết loại ảnh, không tin phần mở rộng hay `Content-Type`.
- Key có dạng `chat/{userId}/{guid}.png`. Server chỉ nhận key thuộc chính người gửi, nên không thể đính kèm ảnh của người khác để đọc trộm.
- Ảnh được **quét virus ở nền** sau khi gửi. Tin đến ngay, ô ảnh ghi "Đang kiểm tra ảnh…" cho cả hai bên. Quét xong, server gửi `chat.message.updated` kèm link, hoặc đánh dấu ảnh bị chặn. Xem [bài 16](refactor-design-patterns.vi.md#bài-16).
- Với ảnh đã quét sạch, người xem nhận **link có chữ ký, hết hạn sau 1 giờ**. Endpoint media công khai từ chối mọi đường dẫn bắt đầu bằng `chat/`.

*Hướng khác:* để trình duyệt tải thẳng lên MinIO bằng presigned PUT, giảm tải cho backend nhưng phải kiểm tra file sau khi tải lên. Nên đổi khi hỗ trợ file lớn hoặc video.

**Trả lời**: tin lưu id và thời gian của tin gốc. Server tìm tin gốc **trong cùng hội thoại**, nếu không sẽ lộ nội dung của hội thoại khác qua phần trích dẫn.

**Sửa, xóa**: chỉ người viết. Xóa là *soft delete*: dòng còn lại để giữ thứ tự, nội dung bị xóa trắng, ảnh bị xóa khỏi MinIO, chỉ mục tìm kiếm được cập nhật.

**Keyword:** magic number file signature, presigned URL, unrestricted file upload, soft delete

## 8. Chưa đọc, đã xem, đang gõ, online

> Phần này chỉ tóm tắt. Phân tích từng bước, biểu đồ và các hướng khác nằm ở [presence-and-read-receipts.vi.md](presence-and-read-receipts.vi.md).

- **Chưa đọc**: MySQL lưu *mốc đã đọc* của từng người. Số chưa đọc là số tin của người khác sau mốc đó. Chỉ cần ghi một dòng khi đọc, thay vì ghi trạng thái cho từng tin và từng người.
- **Đã xem**: chỉ tính khi tab đang hiển thị, cửa sổ đang được chọn **và** danh sách đang ở cuối. FE gửi giờ của tin mới nhất đang hiện, và mốc chỉ tiến chứ không lùi.
- **Đang gõ**: gửi tối đa một lần mỗi 3 giây, tự biến mất sau 4 giây. Không cần sự kiện "ngừng gõ" vốn hay bị mất khi đứt mạng.
- **Online**: mỗi kết nối giữ một lease 30 giây trong Redis và được gia hạn mỗi 10 giây. Đóng tab thì chờ 10 giây rồi mới báo offline, nên F5 không làm nhấp nháy. Server chết thì lease tự hết hạn.
- **Tắt thông báo**: hội thoại vẫn đếm tin chưa đọc nhưng không cộng vào số trên thanh đầu trang.
- **Chặn**: hai bên không nhắn, không gọi được trong chat 1-1 và không thấy trạng thái của nhau. Người bị chặn không được báo là mình bị chặn. Nhóm chung vẫn hoạt động bình thường.

Nhóm trên 20 người không phát "đang gõ" và "đã xem": mỗi lần gõ sẽ nhân lên theo số thành viên.

### Giới hạn tốc độ

`RedisChatRateLimiter` cấp cho mỗi người một "xô" 20 lượt, đầy lại 1 lượt mỗi giây, dùng cho gửi tin, thả biểu cảm và gọi. Tín hiệu nhỏ (đang gõ, đã xem) có xô riêng: 30 lượt, đầy lại 10 lượt mỗi giây. Người dùng thường không chạm tới, còn script gửi liên tục thì bị chặn với lỗi 429.

**Keyword:** last-read watermark, presence, Page Visibility API, throttle vs debounce, heartbeat, lease, token bucket

## 9. Tìm kiếm tin nhắn

Bấm vào khung chat rồi nhấn **Ctrl+F**, hoặc bấm biểu tượng kính lúp. Kết quả báo số tin và số từ khớp. **Enter** tới kết quả sau, **Shift+Enter** về kết quả trước, **Esc** đóng. Chọn một kết quả thì khung chat cuộn tới đúng tin đó.

### Tìm tương đối hoạt động thế nào

| Bạn gõ | Tìm được | Nhờ |
|---|---|---|
| `chao`, `CHÀO` | chào | Bộ lọc `lowercase`, `asciifolding` |
| `deadlin` | deadline | `match_phrase_prefix`: từ cuối có thể chưa gõ xong |
| `deadlnie` | deadline | `fuzziness: AUTO`: cho sai 1–2 ký tự tùy độ dài từ |

Truy vấn nhiều từ yêu cầu **đủ mọi từ**. Nếu chỉ cần một từ thì "khách hàng" sẽ ra mọi tin có chữ "hàng".

### Các quyết định đáng chú ý

- **Đổi sang chỉ mục `socialtech-messages-v2`**: bản cũ khai báo sai định dạng ngày nên từ chối mọi tài liệu, tìm kiếm chưa từng có dữ liệu.
- **Tin cũ được chép dần**: lần tìm đầu tiên trong một hội thoại sẽ chép lịch sử của nó (tối đa 10.000 tin gần nhất) vào chỉ mục. Không cần chạy script cho toàn hệ thống.
- **External versioning**: tin sửa có thể tới trước tin gốc vì chạy nền. Elasticsearch chỉ nhận phiên bản mới hơn, nên nội dung cũ không ghi đè nội dung mới.
- **Đánh dấu từ khớp bằng ký tự riêng** `U+E000`, `U+E001` thay cho thẻ HTML. Bản thử đầu dùng ký tự điều khiển `U+0001` và bị cắt mất ở đầu, cuối câu; chỉ Elasticsearch thật mới lộ ra lỗi này. FE tự dựng thẻ `<mark>`, nên nội dung tin nhắn không bao giờ được hiểu là HTML (chống XSS).

### Tốc độ

Đo bằng Elasticsearch 7.17.5 thật (một node, heap 512 MB) với 100.000 tin, trong đó hội thoại được tìm có 10.000 tin, 300 lần tìm:

| Trung vị | p95 | Chậm nhất |
|---|---|---|
| 5,8 ms | 7,7 ms | 13,0 ms |

Nhanh nhờ lọc theo hội thoại trước (`filter`, không tính điểm) rồi mới so từ trong chỉ mục đảo ngược. Lần tìm đầu tiên của một hội thoại cũ chậm hơn vì phải chép lịch sử.

Nếu ổ đĩa đầy trên 95%, Elasticsearch tự khóa ghi: tin mới không vào chỉ mục, log báo `flood-stage watermark`. Chat vẫn gửi được bình thường.

FE chờ 200 ms sau lần gõ cuối rồi mới tìm, và hủy yêu cầu cũ khi người dùng gõ tiếp.

**Hướng khác:** `LIKE '%...%'` không dùng được index và Cassandra không hỗ trợ; tìm trong những tin đã tải ở FE thì nhanh nhưng bỏ sót tin cũ; Meilisearch hoặc Typesense nhẹ hơn, đáng cân nhắc nếu dự án chưa có Elasticsearch.

**Keyword:** inverted index, analyzer, asciifolding, fuzzy search, Levenshtein distance, optimistic concurrency external version, debounce, AbortController

## 10. Gọi thoại và video

> Phần này chỉ tóm tắt. Phân tích từng bước, đánh đổi và các cách tối ưu nằm ở [voice-and-video-call.vi.md](voice-and-video-call.vi.md).

### Hai đường riêng biệt

- **Báo hiệu (signaling)**: ai gọi ai, đổ chuông, nhận, từ chối, kết thúc. Đi qua `ChatHub`, do backend quyết định.
- **Hình và tiếng (media)**: đi thẳng giữa trình duyệt và LiveKit bằng WebRTC. Backend không chạm vào.

```mermaid
sequenceDiagram
    participant A as Người gọi
    participant S as Backend
    participant B as Người nhận
    participant L as LiveKit
    A->>S: StartCall
    S->>S: Kiểm tra quyền, số người, đang bận
    S->>B: call.incoming
    S-->>A: Token vào phòng
    A->>L: Kết nối, bật micro
    B->>S: AcceptCall
    S-->>B: Token vào phòng
    S->>A: call.updated (joined)
    B->>L: Kết nối
    A->>S: Rời cuộc gọi (HTTP keepalive)
    S->>B: call.updated (isEnded)
    S->>S: Ghi "Cuộc gọi video · 05:12" vào chat
```

### Các luật

- Không ai nhận trong **45 giây** thì thành cuộc gọi nhỡ.
- Tải lại hoặc đóng trang thì rời cuộc gọi ngay. Tab sập hoặc mất mạng thì LiveKit báo qua webhook, chờ thêm **10 giây** rồi mới bị đưa ra. Webhook không tới thì dựa vào trạng thái online, chờ 30 giây.
- Mỗi người chỉ ở một cuộc gọi. Người đang bận sẽ không đổ chuông.
- Cuộc gọi nhóm vẫn tiếp tục khi có người rời. Thành viên vào muộn bằng cách bấm nút gọi.
- Token chỉ mở **một phòng**, sống 5 phút (chỉ cần lúc kết nối lần đầu).

Trạng thái cuộc gọi nằm trong Redis (`RedisCallRegistry`). Mỗi thay đổi chỉ được ghi khi chưa ai sửa trước, nếu có thì làm lại. Nếu không, hai người cùng tắt máy có thể ghi hai dòng nhật ký.

### Vì sao chọn LiveKit (SFU)

| Hướng | Mỗi người phải gửi | Ưu | Nhược |
|---|---|---|---|
| P2P mesh | n − 1 luồng | Không cần server media | Quá khoảng 4 người là máy và đường truyền quá tải |
| **SFU (LiveKit)** | 1 luồng | Nhóm đông, chỉnh chất lượng theo từng người | Thêm một server và băng thông |
| MCU | 1 luồng, nhận 1 luồng | Nhẹ nhất cho máy người dùng | Server phải trộn hình, tốn CPU |
| P2P cho 1-1, SFU cho nhóm | Tùy loại | Tiết kiệm băng thông server | Phải bảo trì hai bộ code gọi |

Yêu cầu là gọi nhóm như Teams hoặc Messenger nên cần SFU. Dùng SFU cho cả 1-1 để chỉ có một đường code. Con số 20 lấy theo Teams, vốn tắt nút gọi khi nhóm chat quá 20 người. **Đây là giới hạn đặt trong code, chưa đo tải với 20 người.**

Hai tùy chọn giúp nhóm đông vẫn mượt: `adaptiveStream` (ô hình nhỏ chỉ nhận video độ phân giải thấp) và `dynacast` (không ai xem thì ngừng gửi).

**Trình duyệt chỉ cho dùng micro và camera trên HTTPS hoặc `localhost`.** Mở qua `http://192.168.x.x` thì không gọi được.

**Keyword:** WebRTC, SFU vs MCU vs mesh, signaling, ICE, STUN, TURN, simulcast, dynacast, secure context, JWT grant

## 11. Frontend

| File | Vai trò |
|---|---|
| `src/providers/chat-provider.tsx` | Kết nối SignalR, dữ liệu chat, gửi và gửi lại |
| `src/features/chat/chat-state.ts` | Hàm thuần: ghép tin, tránh trùng, cập nhật inbox |
| `src/providers/call-provider.tsx` | Đổ chuông, nhận, vào phòng LiveKit |
| `src/features/chat/components/chat-panel.tsx` | Một cuộc trò chuyện hoàn chỉnh, dùng cho cả trang và khung nổi |
| `src/features/call/components/call-overlay.tsx` | Cuộc gọi đến và màn hình gọi |

Những chỗ dễ sai:

- **Giữ vị trí cuộn khi tải tin cũ.** Thêm tin ở trên làm nội dung nhảy xuống. `MessageList` cộng thêm đúng phần chiều cao tăng lên trong `useLayoutEffect`, trước khi trình duyệt vẽ.
- **Bộ gõ tiếng Việt.** Enter lúc đang ghép chữ không được gửi tin, nên phải kiểm tra `isComposing`.
- **Mất mạng rồi có lại.** Tin gửi trong lúc mất mạng có thể bị thiếu ở giữa. Khi kết nối lại, FE tải lại trang mới nhất và bỏ các trang cũ thay vì ghép và để lại lỗ hổng.
- **Đổi tài khoản trên cùng tab.** Toàn bộ dữ liệu chat bị xóa khi user id đổi.
- **`livekit-client` tải khi cần** (dynamic import), trang không gọi điện không phải tải thêm.

**Keyword:** React Context, useLayoutEffect, scroll anchoring, IME composition, dynamic import code splitting, ARIA live region

## 12. Lỗi đã sửa và lý do

| Lỗi | Nguyên nhân | Cách sửa |
|---|---|---|
| Nhóm chat không dùng được | Hàm kiểm tra quyền xử lý nhóm như cộng đồng | `ChatAccessPolicy` xét theo từng loại |
| Cộng đồng không mở được lần đầu | Hội thoại chỉ được tạo khi có tin đầu tiên, mà chưa mở được thì không gửi được | Tạo khi tải inbox; unique index chống tạo trùng |
| Sửa tin báo thành công nhưng tải lại là mất | Endpoint không làm gì, chỉ trả 200 | Ghi thật vào Cassandra |
| Xóa tin luôn lỗi | Route có ký tự thừa, id sai kiểu | Viết lại endpoint |
| Tin bị lặp, không sửa được | Mỗi lần đọc lịch sử lại sinh `MessageId` mới | `ChatMessage.Rehydrate` giữ nguyên id đã lưu |
| Đặt biệt danh lỗi 500 | `[StringLength]` đặt trên `Guid` | Bỏ attribute sai, thêm `[MaxLength]` cho tên |
| Ai cũng thêm được người lạ vào nhóm | Không kiểm tra theo dõi lẫn nhau | Kiểm tra khi tạo và khi mời |
| Người bị xóa vẫn nhận tin | Vẫn còn trong SignalR group | Gửi theo danh sách thành viên hiện tại |
| Người nhận bị ngắt kết nối khi người gửi tải lại trang | Truyền `CancellationToken` của người gửi vào `SendAsync`; SignalR đóng kết nối nhận khi việc ghi bị hủy | `IChatRealtime.SendAsync` không nhận token nữa |
| Tải inbox mất khoảng 1,6 giây khi có 200.000 hội thoại | Truy vấn lọc từ bảng hội thoại nên MySQL đọc mọi hội thoại trong hệ thống | Bắt đầu từ các dòng thành viên của chính người dùng, vốn có index theo `UserId`. Người ở trong cộng đồng 100.000 thành viên: 71 ms |
| Tin Kafka xử lý lỗi bị bỏ qua mãi mãi | Consumer gặp lỗi vẫn đọc tiếp | Thử 3 lần với sự kiện lặp lại được, sau đó đưa vào topic `socialtech.dead-letter`. Elasticsearch ngừng thì chờ, không tính là lỗi của tin |
| Chỉ thấy 100 hội thoại đầu | FE không tải thêm | Tải tiếp khi cuộn, mỗi trang 50 |
| "Đã xem" khi người nhận chưa nhìn thấy tin | Chỉ xét tab đang hiển thị, và đánh dấu tới giờ hiện tại | Xét cả cửa sổ và vị trí cuộn, đánh dấu tới giờ của tin đang hiện |
| Trả lời được vào tin đã xóa | Không kiểm tra | `SendMessageAsync` từ chối |
| Tải lại trang khi đang gọi làm cuộc gọi treo mãi | Không báo server; trang mới vẫn online nên không bị dọn | Rời cuộc gọi bằng request HTTP `keepalive` khi trang đóng |
| Tab đang gọi bị sập trong khi còn tab khác mở thì cuộc gọi treo mãi | Suy ra việc rời cuộc gọi từ trạng thái online | Nhận webhook của LiveKit, nơi biết chắc ai trong phòng |
| Gọi lần đầu trên `localhost` không kết nối được | Xin quyền micro sau khi kết nối, trong khi trình duyệt giấu địa chỉ nội bộ tới lúc có quyền | Xin quyền trước |
| Kết nối lần đầu lỗi thì chat chết tới khi tải lại | `withAutomaticReconnect` không áp dụng cho lần `start()` đầu | FE tự thử lại mỗi 5 giây |

Lỗi người nhận bị ngắt kết nối chỉ lộ ra khi chạy hai trình duyệt thật cùng lúc. Unit test không thấy được, vì lỗi nằm ở hành vi của thư viện.

**Migration `AddUniqueCommunityChatConversation`**: EF sinh lệnh xóa index cũ trước rồi mới tạo index mới. MySQL từ chối vì khóa ngoại đang dùng index cũ, nên thứ tự đã được đổi bằng tay. Trước khi chạy, kiểm tra dữ liệu trùng:

```sql
SELECT CommunityId, COUNT(*) FROM ChatConversations
WHERE CommunityId IS NOT NULL GROUP BY CommunityId HAVING COUNT(*) > 1;
```

Có kết quả thì phải gộp các dòng đó trước, nếu không migration sẽ dừng.

### Thông báo và liên kết tới bài viết

Mỗi thông báo giờ lưu loại (`Type`), bài viết (`PostId`) và bình luận (`CommentId`) đã sinh ra nó. Nhờ khóa ngoại này:

- Bấm vào thông báo mở đúng bài và cuộn tới đúng bình luận.
- Xóa bài hoặc bình luận thì thông báo liên quan mất theo, không còn link chết.
- Kafka gửi lại một sự kiện thì không sinh thông báo trùng.

| Lỗi | Cách sửa |
|---|---|
| Tự bình luận bài của mình cũng nhận thông báo | Bỏ qua khi người gây ra và người nhận là một |
| Bài nháp vẫn được báo cho người theo dõi | Chỉ báo bài `Published` |
| Giờ hiện lệch 7 tiếng | Gửi kèm múi giờ UTC |
| Mở bảng thông báo là mọi thứ thành đã đọc | Chỉ đánh dấu khi bấm vào hoặc chọn "Đọc tất cả" |
| "Xóa hết" chỉ xóa trên màn hình | Xóa trên server |
| Người dùng sau trên cùng máy đọc được thông báo cũ | Không lưu vào `localStorage` nữa |
| Bình luận trả lời được gắn vào bài khác | Bình luận cha phải tồn tại và thuộc đúng bài |

**Keyword:** CancellationToken ownership, SignalR HubConnectionContext abort, EF Core migration foreign key index

## 13. Chạy trên Ubuntu bằng Docker

| Thành phần | Image nền |
|---|---|
| Backend | `dotnet/sdk` và `dotnet/aspnet` bản `8.0-noble` (Ubuntu 24.04) |
| Frontend | `ubuntu:24.04` cùng Node 22 |
| LiveKit | `livekit/livekit-server:v1.14.1` |

### Các bước

1. Cài Docker Engine và plugin Compose. Các container hạ tầng có giới hạn bộ nhớ cộng lại khoảng 8–9 GB, nên máy cần nhiều RAM hơn mức đó.

2. Thêm vào `SocialBackEnd/.env.prod`:

   ```bash
   LIVEKIT_API_KEY=socialtech
   LIVEKIT_API_SECRET=<chuỗi tạo bằng: openssl rand -hex 32>
   LIVEKIT_URL=ws://localhost:7880
   LIVEKIT_NODE_IP=127.0.0.1
   ```

   `Minio_Location` phải là đường dẫn Linux, ví dụ `./minio-data`. Backend chạy bằng user `app` nên file cần đọc được: `chmod 644 .env.prod`.

3. Chạy:

   ```bash
   cd SocialBackEndW
   bash run.sh
   ```

4. Lần đầu và sau mỗi lần có migration mới, cập nhật MySQL từ máy có .NET SDK. Phần chat và thông báo có ba migration: `AddUniqueCommunityChatConversation`, `AddUserBlocksAndCommunityMute`, `LinkNotificationsToSource`. Bình luận có tệp cần `AllowAttachmentsWithoutPost`:

   ```bash
   cd SocialBackEnd && dotnet ef database update
   ```

5. Mở `http://localhost:3000`.

`run.bat` trên Windows vẫn dùng như cũ: chỉ hạ tầng chạy trong Docker, backend chạy bằng `dotnet run`. Backend và frontend nằm trong profile `app` nên không bị khởi động thêm.

### Cho máy khác truy cập

| Biến | Ví dụ | Dùng để |
|---|---|---|
| `FRONTEND_ORIGIN` | `https://social.example.com` | CORS |
| `PUBLIC_API_BASE_URL` | `https://api.example.com` | Địa chỉ API, đóng vào FE lúc build |
| `LIVEKIT_URL` | `wss://call.example.com` | Trình duyệt kết nối LiveKit |
| `LIVEKIT_WEBHOOK_URL` | `http://10.0.0.5:5019/api/calls/livekit-webhook` | LiveKit báo ai rời cuộc gọi; chỉ cần khi backend không ở cùng máy với Docker |
| `LIVEKIT_NODE_IP` | IP của server | Nơi trình duyệt gửi hình và tiếng |
| `Minio_ENDPOINT` | `https://files.example.com` | Link ảnh phải mở được từ trình duyệt |

Cần HTTPS (Caddy hoặc Nginx đứng trước) để dùng được micro và camera. Mở firewall cho `7881/tcp` và `7882/udp`.

### Vì sao cấu hình như vậy

- **Backend dùng `network_mode: host`**: `localhost` trong `appsettings.json` vẫn đúng, và link ảnh do MinIO ký dùng chung một địa chỉ cho cả backend lẫn trình duyệt. Chữ ký bao gồm tên host, nên ký bằng `minio:9000` thì trình duyệt không mở được. Đổi lại, container không được cô lập mạng.
- **`.env.prod` được mount lúc chạy**, không nằm trong image, để đẩy image lên registry không làm lộ mật khẩu.
- **LiveKit dùng một cổng UDP** thay vì dải 10.000 cổng: firewall đơn giản, và Docker không phải mở từng cổng.
- **`npm ci` chạy trong image**: `lightningcss`, `@next/swc`, `sharp` có bản riêng cho từng hệ điều hành, không chép `node_modules` từ Windows sang được.
- **Cassandra có volume `cassandra-data`**: trước đây xóa container là mất lịch sử chat.

> **Nếu đang có dữ liệu chat trong container `cassandra1` cũ**, lần `up` đầu tiên sẽ dùng volume mới còn trống. Chép dữ liệu ra trước:
>
> ```bash
> docker exec cassandra1 nodetool flush
> docker cp cassandra1:/var/lib/cassandra ./cassandra-backup
> ```

**Keyword:** multi-stage build, Docker host networking, compose profiles, vm.max_map_count, presigned URL host signature, UDP mux

## 14. Kiểm tra

```bash
cd SocialBackEndW && dotnet test SocialBackEnd.Tests
```

125 test chạy handler và truy vấn SQL thật trên SQLite trong bộ nhớ, gồm: quyền, gửi trùng, sửa, xóa, trả lời, biểu cảm, ảnh giả, chưa đọc, luật cuộc gọi, Kafka treo, token LiveKit, chặn, giới hạn tốc độ, thông báo, online và đã xem. Các test cần Redis thật (online, cuộc gọi, giới hạn tốc độ) và bị bỏ qua nếu thiếu biến `SOCIALTECH_TEST_REDIS` (ví dụ `127.0.0.1:6390`). Tương tự, `SOCIALTECH_TEST_CASSANDRA` (`127.0.0.1:9042`), `SOCIALTECH_TEST_CLAMAV` (`localhost:3310`), `SOCIALTECH_TEST_KAFKA` (`localhost:9092`) và `SOCIALTECH_TEST_MYSQL` bật các test chạy với server thật.

| Phần | Đã kiểm tra bằng | Chưa kiểm tra |
|---|---|---|
| Nghiệp vụ backend | 125 test tự động | |
| Online, đã xem trên hai server | Hai tiến trình backend, Redis 7.0.11 thật, có tắt đột ngột một server | Redis Cluster, nhiều nghìn kết nối |
| Giao diện, realtime | 42 kịch bản trên Edge, tối đa 3 người dùng cùng lúc; 15 lần rời trang khi đang gọi | Firefox, Safari |
| Gọi thoại, video | LiveKit 1.14.1 thật, camera mô phỏng, 2 và 3 người, webhook khi tab sập và khi đổi tab | 20 người, mạng khác nhau, TURN |
| Tìm kiếm | Elasticsearch 7.17.5 thật (một node), 100.000 tin | Cụm 3 node trong compose |
| Lệnh Cassandra | 3 test và một kịch bản gửi, sửa, xóa với server thật | Biểu cảm, đếm tin chưa đọc |
| Kafka | Kịch bản quét virus với server thật | Cụm nhiều node |
| Quét virus | ClamAV thật, tệp mẫu EICAR trong bài viết, bình luận, ảnh đại diện; ảnh sạch trong chat | Ảnh chat nhiễm virus chỉ có test với máy quét giả |
| MinIO | Dùng bản thay thế tương thích S3 | MinIO thật |
| Docker | `docker compose config`, tên image, `npm ci` cho Linux (chạy thử) | Chưa build image, chưa chạy trên Ubuntu |
| Migration | Chạy toàn bộ trên MySQL trống | Database đang có dữ liệu |

### Checklist khi có đủ dịch vụ

- [ ] Gửi, sửa, xóa, thả biểu cảm rồi tải lại trang: dữ liệu còn nguyên.
- [ ] Gửi ảnh, mở được ở máy người nhận.
- [ ] `docker stop socialtech-kafka`, gửi tin: người nhận vẫn thấy ngay, inbox vẫn cập nhật.
- [ ] Tìm `chao` ra tin có chữ `chào`.
- [ ] Gọi video giữa hai máy khác nhau.
- [ ] Rời nhóm khi người khác đang gửi: không nhận thêm tin.
- [ ] Bật mức Debug và xem log `SendMessageCommand took ... ms` để có độ trễ thật.

**Keyword:** test pyramid, test double, end-to-end testing, fake media stream

## 15. Giới hạn và bước tiếp theo

| Giới hạn | Khi nào cần xử lý | Cách làm |
|---|---|---|
| Mọi cuộc gọi nằm chung một key Redis | Hàng trăm cuộc gọi cùng lúc | Tách mỗi cuộc gọi một key. Khi chạy từ 2 backend, load balancer cần sticky session cho SignalR |
| Redis ngừng thì không gửi được tin và mất realtime | Khi cần độ sẵn sàng cao | Redis Sentinel hoặc Cluster |
| Không có cảnh báo khi `socialtech.dead-letter` có tin (gửi lại bằng `POST api/DeadLetter/replay`) | Khi vận hành thật | Cảnh báo theo số tin trong topic |
| Backend khởi động lại thì mất trạng thái cuộc gọi đang diễn ra | Khi triển khai thường xuyên | Như trên |
| Người bị xóa khỏi nhóm giữa cuộc gọi vẫn ở trong phòng tới khi tắt máy | Khi cần kiểm duyệt chặt | Gọi API `RemoveParticipant` của LiveKit |
| Không có TURN | Khi người dùng ở mạng công ty chặn UDP và cổng 7881 | Bật TURN/TLS của LiveKit ở cổng 443 |
| Chép tối đa 10.000 tin vào chỉ mục cho mỗi hội thoại cũ | Khi hội thoại dài hơn | Job reindex riêng |
| Nhảy tới tin cũ nạp mọi trang ở giữa, tối đa 2.000 tin | Khi lịch sử rất dài | API tải "cửa sổ" quanh một tin |
| FE vẽ mọi tin đã tải | Khi cuộn hàng nghìn tin bị giật | List virtualization |
| Chưa có: gửi file, tin thoại, chia sẻ màn hình, thông báo đẩy khi đóng trang | Khi có nhu cầu | |

### Nguồn tham khảo

- [Giới hạn của Microsoft Teams](https://learn.microsoft.com/en-us/microsoftteams/limits-specifications-teams) và [gọi từ chat trong Teams](https://support.microsoft.com/en-us/office/start-a-call-from-a-chat-in-microsoft-teams-f5138c9d-df4c-43d8-9cf6-53400c1a7798)
- [LiveKit: token và quyền](https://docs.livekit.io/frontends/reference/tokens-grants/), [cổng mạng và firewall](https://docs.livekit.io/transport/self-hosting/ports-firewall/)
- [Giới hạn của WebRTC P2P mesh](https://bloggeek.me/webrtc-p2p-mesh/)
