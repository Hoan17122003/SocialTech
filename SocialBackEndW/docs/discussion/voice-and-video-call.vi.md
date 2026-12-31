# Gọi thoại và gọi video: học từ con số không

Tài liệu cho người mới, chưa cần biết WebRTC. Đọc xong, bạn sẽ trả lời được:

- Hình và tiếng đi từ máy này sang máy kia bằng đường nào, server của ta làm gì trong đó.
- Vì sao chọn SFU (LiveKit), và khi nào nên chọn cách khác.
- Một cuộc gọi bắt đầu, đổ chuông, kết thúc ra sao, kể cả khi mất mạng hay đóng tab.
- Muốn gọi nhanh hơn, rõ hơn, rẻ hơn thì chỉnh ở đâu và đổi lại mất gì.

Đọc kèm: [tổng quan chat và gọi](chat-and-call-system.vi.md), [online/offline và "đã xem"](presence-and-read-receipts.vi.md).

## Mục lục

1. [Bài toán](#1-bài-toán)
2. [Kiến thức nền về WebRTC](#2-kiến-thức-nền-về-webrtc)
3. [Chọn kiến trúc media](#3-chọn-kiến-trúc-media)
4. [Kiến trúc của hệ thống](#4-kiến-trúc-của-hệ-thống)
5. [Từng luồng của một cuộc gọi](#5-từng-luồng-của-một-cuộc-gọi)
6. [Phân tích sâu trạng thái cuộc gọi](#6-phân-tích-sâu-trạng-thái-cuộc-gọi)
7. [Bảo mật](#7-bảo-mật)
8. [Gọi thoại khác gọi video ở đâu](#8-gọi-thoại-khác-gọi-video-ở-đâu)
9. [Tối ưu đang có](#9-tối-ưu-đang-có)
10. [Tối ưu có thể làm thêm](#10-tối-ưu-có-thể-làm-thêm)
11. [Mở rộng quy mô](#11-mở-rộng-quy-mô)
12. [Các quyết định và đánh đổi](#12-các-quyết-định-và-đánh-đổi)
13. [Khi có sự cố](#13-khi-có-sự-cố)
14. [Giới hạn và tự thực hành](#14-giới-hạn-và-tự-thực-hành)
15. [Từ khóa và nguồn đọc thêm](#15-từ-khóa-và-nguồn-đọc-thêm)

## 1. Bài toán

Tin nhắn chậm một giây thì không ai để ý. Tiếng nói chậm nửa giây thì hai người nói chồng lên nhau. Gọi điện khác chat ở ba điểm:

| | Chat | Gọi điện |
|---|---|---|
| Mất một gói dữ liệu | Phải gửi lại cho đủ | Bỏ qua, gói cũ tới muộn cũng vô dụng |
| Lượng dữ liệu | Vài trăm byte mỗi tin | Hàng trăm KB **mỗi giây** với video |
| Trạng thái | Đã lưu là xong | Kéo dài, nhiều người vào ra liên tục |

Vì vậy có hai việc tách biệt:

- **Báo hiệu (signaling)**: ai gọi ai, đổ chuông, nhận, từ chối, kết thúc. Ít dữ liệu, cần đúng.
- **Media**: hình và tiếng. Rất nhiều dữ liệu, cần nhanh.

Giống tổng đài điện thoại: người trực nối máy cho bạn, nhưng không nghe và không chuyển lời hai bên.

## 2. Kiến thức nền về WebRTC

**WebRTC** là bộ công nghệ có sẵn trong trình duyệt để truyền hình và tiếng. Nó không quy định cách báo hiệu, phần đó ta tự làm.

Để hai bên nối được với nhau, lần lượt xảy ra:

```mermaid
flowchart LR
    A["1. Xin quyền<br/>micro, camera"] --> B["2. Trao đổi SDP<br/>tôi gửi được gì,<br/>codec nào"]
    B --> C["3. ICE<br/>tìm đường mạng<br/>đi được"]
    C --> D["4. DTLS<br/>bắt tay,<br/>tạo khóa mã hóa"]
    D --> E["5. SRTP<br/>hình và tiếng<br/>đã mã hóa"]
```

| Từ | Nghĩa dễ hiểu |
|---|---|
| Track | Một luồng hình hoặc một luồng tiếng |
| Codec | Cách nén. Tiếng dùng Opus, hình ở đây dùng VP8 |
| SDP | Bản mô tả "tôi có những luồng nào, nén kiểu gì" |
| NAT | Router giấu máy bạn sau một địa chỉ chung, bên ngoài không gọi thẳng vào được |
| ICE | Thử nhiều đường mạng rồi chọn đường tốt nhất |
| STUN | Server trả lời câu hỏi "nhìn từ ngoài, địa chỉ của tôi là gì?" |
| TURN | Server chuyển tiếp hộ, dùng khi mọi đường trực tiếp bị chặn |

Với LiveKit, trình duyệt chỉ cần nối ra **một** server có địa chỉ công khai, nên dễ qua NAT hơn nhiều so với hai máy ở sau hai router tự tìm nhau.

## 3. Chọn kiến trúc media

Đây là quyết định lớn nhất. Có ba kiểu:

```mermaid
flowchart TB
    subgraph P2P["P2P mesh: ai cũng gửi cho mọi người"]
        A1((A)) <--> B1((B))
        B1 <--> C1((C))
        A1 <--> C1
    end
    subgraph SFU["SFU: gửi một lần, server chuyển tiếp"]
        A2((A)) <--> S2[SFU]
        B2((B)) <--> S2
        C2((C)) <--> S2
    end
    subgraph MCU["MCU: server trộn thành một hình"]
        A3((A)) <--> S3[MCU giải mã, trộn, nén lại]
        B3((B)) <--> S3
        C3((C)) <--> S3
    end
```

### Tính thử bằng số

Lấy các mức mặc định của `livekit-client` 2.26.3: 720p tối đa 1,7 Mbps, 360p 0,45 Mbps, 180p 0,16 Mbps. Các con số dưới là **tính trên giấy**, không phải đo.

Băng thông **tải lên** của mỗi người, vốn là thứ yếu nhất ở mạng gia đình và 4G:

| Số người | P2P, 720p | SFU, gửi cả ba mức |
|---|---|---|
| 2 | 1,7 Mbps | 2,3 Mbps |
| 4 | 5,1 Mbps | 2,3 Mbps |
| 10 | 15,3 Mbps | 2,3 Mbps |
| 20 | 32,3 Mbps | 2,3 Mbps |

P2P còn phải **nén** riêng cho từng người nhận, nên máy nóng và quạt kêu trước cả khi hết băng thông. Với SFU, tải lên không phụ thuộc số người. Đổi lại, với 1-1 thì SFU tốn hơn và phải có server.

### So sánh

| | P2P mesh | **SFU (đã chọn)** | MCU |
|---|---|---|---|
| Server làm gì | Không đụng media | Chuyển tiếp gói tin | Giải mã, trộn, nén lại |
| Chi phí server | Gần như không | Băng thông | CPU, đắt nhất |
| Số người hợp lý | 2–4 | Hàng chục tới hàng trăm | Nhiều, tùy CPU |
| Độ trễ thêm | Không | Thấp | Cao hơn, vì nén lại |
| Chất lượng theo từng người | Khó | Có | Mọi người nhận hình đã trộn |
| Bố cục màn hình | Tự do | Tự do | Server quyết định |
| Mã hóa đầu cuối | Tự nhiên có | Làm được, thêm công | Không, server phải xem được hình |
| Ghi hình | Khó | Cần thêm dịch vụ | Dễ |

### Các hướng khác từng cân nhắc

| Hướng | Vì sao không chọn |
|---|---|
| P2P cho 1-1, SFU cho nhóm | Tiết kiệm băng thông server và 1-1 trễ ít hơn. Nhưng phải bảo trì hai bộ code, và 1-1 vẫn cần TURN cho mạng khó |
| Tự viết SFU bằng mediasoup hoặc Pion | Toàn quyền điều khiển, nhưng mất nhiều tháng để làm lại thứ đã có |
| Jitsi | Cũng là SFU tốt, hợp khi muốn nhúng nguyên một phòng họp. Ở đây cần giao diện riêng |
| Dịch vụ trả tiền (Agora, Twilio, LiveKit Cloud) | Nhanh nhất để có chất lượng toàn cầu, nhưng trả tiền theo phút và media đi qua bên thứ ba |
| Gửi hình qua SignalR hoặc WebSocket | Chạy trên TCP: mất một gói thì mọi gói sau phải chờ, tiếng bị khựng. Không tự chỉnh chất lượng theo mạng |

**Vì sao LiveKit?** Một file chạy, một container, không cần Redis khi chỉ có một node, SDK trình duyệt lo sẵn việc nối lại và chỉnh chất lượng. Nếu sau này muốn chuyển sang LiveKit Cloud thì đổi địa chỉ và khóa, code giữ nguyên.

> **Khi nào nên nghĩ lại?** Nếu gần như mọi cuộc gọi là 1-1 và tiền băng thông trở thành khoản lớn nhất, thêm P2P cho 1-1 là đáng. Hãy đo tỷ lệ đó trước.

## 4. Kiến trúc của hệ thống

```mermaid
flowchart LR
    subgraph Web["Trình duyệt"]
        P[CallProvider] --> O[CallOverlay]
        P --> K[livekit-client]
    end
    P <-->|"SignalR: StartCall, AcceptCall,<br/>call.incoming, call.updated"| H[ChatHub]
    P -->|"HTTP keepalive: rời cuộc gọi"| C[ChatController]
    H --> A[Features/Calls]
    C --> A
    T[CallTimeoutWorker<br/>mỗi 5 giây] --> A
    A --> R[(Redis:<br/>RedisCallRegistry)]
    A --> J[LiveKitTokenIssuer]
    A --> M[ChatMessageDelivery:<br/>ghi nhật ký vào chat]
    K <-->|"WebRTC: hình, tiếng"| L[LiveKit]
    L -->|"webhook: ai vào, ai rời"| V[LiveKitWebhookController] --> A
```

Backend **không gọi LiveKit lần nào**. Nó chỉ ký một token, trình duyệt cầm token tới LiveKit, LiveKit kiểm tra chữ ký bằng khóa chung. Phòng tự được tạo khi người đầu tiên vào.

Chiều ngược lại thì có: LiveKit gọi về backend qua **webhook** mỗi khi có người vào hoặc rời phòng (xem [mục 6.4](#64-ai-biết-chắc-một-người-đã-rời)).

| File | Vai trò |
|---|---|
| [CallSession.cs](../../SocialBackEnd/Domain/Entities/CallSession.cs) | Luật của một cuộc gọi: trạng thái từng người, khi nào kết thúc |
| [RedisCallRegistry.cs](../../SocialBackEnd/Infrastructure/Call/RedisCallRegistry.cs) | Giữ các cuộc gọi đang chạy, phát hiện hai thay đổi trùng nhau |
| [Features/Calls/Commands](../../SocialBackEnd/Application/Features/Calls/Commands/) | Bắt đầu, nhận, rời, hết giờ: mỗi việc một file |
| [CallPublisher.cs](../../SocialBackEnd/Application/Features/Calls/CallPublisher.cs) | Báo thay đổi, ghi nhật ký |
| [LiveKitTokenIssuer.cs](../../SocialBackEnd/Infrastructure/Call/LiveKitTokenIssuer.cs) | Ký token vào phòng |
| [LiveKitWebhookController.cs](../../SocialBackEnd/Presentation/Controllers/LiveKitWebhookController.cs), [LiveKitWebhookVerifier.cs](../../SocialBackEnd/Infrastructure/Call/LiveKitWebhookVerifier.cs) | Nhận tin từ LiveKit và kiểm tra chữ ký |
| [CallTimeoutWorker.cs](../../SocialBackEnd/Infrastructure/Call/CallTimeoutWorker.cs) | Dọn cuộc gọi không ai nhận hoặc người đã mất kết nối |
| [call-provider.tsx](../../../SocialFrontend/social-tech-fe/src/providers/call-provider.tsx) | Trạng thái phía trình duyệt, vào và rời phòng |
| [call-overlay.tsx](../../../SocialFrontend/social-tech-fe/src/features/call/components/call-overlay.tsx) | Màn hình gọi, ô từng người, nút bấm |

## 5. Từng luồng của một cuộc gọi

### 5.1 Gọi và trả lời

```mermaid
sequenceDiagram
    autonumber
    participant A as An
    participant S as Backend
    participant B as Bình
    participant L as LiveKit
    A->>S: StartCall(hội thoại, có video?)
    S->>S: Kiểm tra quyền, chặn, số người, đang bận
    S->>B: call.incoming → đổ chuông
    S-->>A: Địa chỉ LiveKit + token
    A->>A: Xin quyền micro, camera
    A->>L: Kết nối, gửi hình và tiếng
    Note over A: "Đang đổ chuông..."
    B->>S: AcceptCall(cuộc gọi)
    S->>A: call.updated (Bình: joined)
    S-->>B: Địa chỉ LiveKit + token
    B->>B: Xin quyền micro, camera
    B->>L: Kết nối, gửi hình và tiếng
    L-->>A: Có người vào phòng → bắt đầu đếm giờ
    A-->B: Hình và tiếng qua LiveKit
```

An vào phòng **trước** khi Bình trả lời. Nhờ vậy khi Bình bấm nhận thì một đầu đã sẵn sàng.

Đồng hồ trên màn hình chạy khi LiveKit báo có người vào phòng, không phải khi Bình bấm nút. Giữa hai thời điểm đó chưa ai nghe thấy ai.

### 5.2 Bấm nút gọi thì server quyết định gì

```mermaid
flowchart TD
    A([StartCall]) --> B{Quá nhanh?}
    B -->|Có| X1[Từ chối: 429]
    B -->|Không| C{Là thành viên,<br/>không bị chặn?}
    C -->|Không| X2[Từ chối]
    C -->|Có| D{Cộng đồng, hoặc<br/>trên 20 người?}
    D -->|Có| X3[Từ chối: chỉ nhắn tin được]
    D -->|Không| E{Hội thoại này<br/>đang có cuộc gọi?}
    E -->|Có| F[Vào luôn cuộc gọi đó]
    E -->|Không| G{Người gọi đang bận?}
    G -->|Có| X4[Từ chối]
    G -->|Không| H{Còn ai rảnh<br/>để đổ chuông?}
    H -->|Không| X5[Báo: đang trong cuộc gọi khác]
    H -->|Có| I[Tạo cuộc gọi, đổ chuông người rảnh]
```

Nhánh "vào luôn cuộc gọi đó" giải quyết hai chuyện:

- An và Bình bấm gọi nhau cùng lúc: người sau vào phòng của người trước, thay vì tạo hai cuộc gọi chờ nhau.
- Thành viên nhóm vào muộn: chỉ cần bấm nút gọi.

### 5.3 Rời cuộc gọi

```mermaid
sequenceDiagram
    autonumber
    participant A as An
    participant S as Backend
    participant B as Bình
    participant L as LiveKit
    alt Bấm cúp máy, tải lại trang hoặc đóng tab
        A->>L: Ngắt phòng, tắt micro và camera
        A->>S: POST /calls/{id}/exit (keepalive)
        S->>S: An: left. Gọi 1-1 → cuộc gọi kết thúc
        S->>B: call.updated (isEnded = true)
        B->>L: Ngắt phòng
        S->>S: Ghi "Cuộc gọi video · 05:12" vào chat
    else Tab sập, mất điện, mất mạng: không gửi được gì
        Note over L,B: Hình của An mất khi LiveKit thấy đứt kết nối
        L->>S: webhook participant_left (An)
        S->>S: Chờ 10 giây xem An có quay lại không → left
        S->>B: call.updated (isEnded = true)
    end
```

**Vì sao rời cuộc gọi dùng HTTP mà không dùng SignalR?** Khi trang đang đóng, trình duyệt hủy mọi việc đang chờ. Request có cờ `keepalive` là ngoại lệ: trình duyệt vẫn gửi nốt sau khi trang đã biến mất.

> **Bài học từ một lỗi thật.** Bản đầu gửi lệnh rời qua SignalR và chỉ khi bấm nút. Tải lại trang thì server không biết. Trang mới mở lại ngay nên presence vẫn là online, và cuộc gọi **không bao giờ** tự kết thúc: hai người bị coi là "đang bận" với mọi cuộc gọi khác.
>
> Thêm trình xử lý `pagehide` vẫn chưa đủ. Thư viện LiveKit tự nghe `beforeunload`, vốn chạy sớm hơn, và ngắt phòng trước, làm mất mã cuộc gọi. Phải tắt `disconnectOnPageLeave` của thư viện. Sau khi sửa, người kia thấy cuộc gọi kết thúc sau 49–112 ms trong cả 15 lần thử trên máy phát triển.

### 5.4 Vì sao xin quyền micro trước khi kết nối

Bản đầu nối LiveKit xong mới xin micro. Người đã cấp quyền từ trước thì không sao. Người gọi **lần đầu** trên `localhost` thì kẹt mãi ở "Đang kết nối...".

Nguyên nhân: khi trang chưa được phép dùng micro hoặc camera, trình duyệt giấu địa chỉ mạng nội bộ khỏi WebRTC để trang web không dò được mạng của bạn. LiveKit chạy ngay trên máy đó (`127.0.0.1`) nên không còn đường nào để tới. Xin quyền trước thì hết.

Thiếu thiết bị hoặc bị từ chối quyền thì cuộc gọi vẫn tiếp tục, người đó chỉ nghe và xem.

## 6. Phân tích sâu trạng thái cuộc gọi

### 6.1 Trạng thái của từng người

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Ringing: Được gọi
    [*] --> Joined: Là người gọi
    Ringing --> Joined: Trả lời
    Ringing --> Declined: Từ chối
    Ringing --> Missed: Sau 45 giây
    Joined --> Left: Rời, hoặc mất kết nối quá lâu
    Declined --> Joined: Bấm gọi để vào muộn
    Missed --> Joined: Bấm gọi để vào muộn
    Left --> Joined: Quay lại
```

Ba mũi tên cuối chỉ có tác dụng khi cuộc gọi nhóm còn đang diễn ra.

### 6.2 Khi nào cuộc gọi kết thúc

Không có trường "đã kết thúc". Nó được **tính ra** từ trạng thái của mọi người, nên không thể mâu thuẫn với trạng thái đó:

```mermaid
flowchart TD
    A[Có người đổi trạng thái] --> B{Không còn ai trong phòng?}
    B -->|Đúng| E([Kết thúc])
    B -->|Sai| C{Còn một người<br/>và không ai đang đổ chuông?}
    C -->|Đúng| E
    C -->|Sai| D{Gọi 1-1 và<br/>một bên đã rời?}
    D -->|Đúng| E
    D -->|Sai| F([Tiếp tục])
    E --> G[Xóa khỏi Redis,<br/>báo mọi người,<br/>ghi một dòng vào chat]
```

### 6.3 Vì sao mọi thay đổi đi qua một chỗ

Hai người cùng cúp máy ở cùng một mili giây. Nếu không kiểm soát, cả hai luồng cùng thấy "vừa kết thúc" và chat có hai dòng nhật ký. `ICallRegistry.UseAsync` đọc trạng thái, sửa, rồi chỉ ghi nếu Redis **chưa đổi** từ lúc đọc. Người ghi sau phải đọc lại và làm lại, nên đúng một luồng thấy khoảnh khắc kết thúc.

Bên trong chỉ có tính toán trên bộ nhớ. Gửi SignalR và ghi database đều nằm ngoài, vì phần bên trong có thể chạy lại: đặt chúng vào đó thì một thông báo có thể gửi hai lần.

### 6.4 Ai biết chắc một người đã rời

Có hai nguồn tin, và chúng trả lời hai câu hỏi khác nhau:

| Nguồn | Câu hỏi nó trả lời | Khi nào người đó bị đưa ra |
|---|---|---|
| Webhook của LiveKit | Người này có đang ở trong phòng? | Mất media quá 10 giây |
| Presence | Người này còn mở trang web nào không? | Offline quá 30 giây |

Presence trả lời **sai câu hỏi** khi tab đang gọi bị sập mà tab đọc báo vẫn mở: người đó vẫn online, và cuộc gọi treo mãi. Webhook sửa được, vì LiveKit mới là nơi biết ai đang trong phòng.

```mermaid
sequenceDiagram
    autonumber
    participant T as Tab đang gọi của Bình
    participant L as LiveKit
    participant S as Backend
    participant W as CallTimeoutWorker
    participant A as An
    T-xL: Tab sập
    Note over L: Không nhận được gì nữa, chờ cho chắc
    L->>S: POST livekit-webhook: participant_left, phiên PA_1
    S->>S: Kiểm tra chữ ký, ghi "mất media từ lúc này"
    alt Bình vào lại trong 10 giây
        L->>S: participant_joined, phiên PA_2
        S->>S: Xóa ghi chú
    else Không quay lại
        W->>S: Quét mỗi 5 giây: đã quá 10 giây
        S->>A: call.updated (Bình: left, isEnded = true)
    end
```

Đo với LiveKit 1.14.1 trên máy phát triển, một lần cho mỗi trường hợp: tab sập trong khi tab khác vẫn mở thì An được giải phóng sau **30,9 giây**. Phần lớn là thời gian LiveKit chờ trước khi kết luận. Không có webhook thì sau 45 giây vẫn treo.

**Vì sao phải kèm mã phiên?** Bình mở cùng cuộc gọi ở tab thứ hai thì LiveKit đóng tab đầu. Backend nhận "PA_2 vào" rồi mới tới "PA_1 rời". Nếu chỉ nhìn tên người dùng, tin thứ hai sẽ đá Bình ra khỏi cuộc gọi đang diễn ra. So mã phiên thì biết PA_1 là phiên cũ và bỏ qua.

**Vì sao vẫn giữ presence?** LiveKit thử lại vài lần nhưng không đảm bảo webhook luôn tới. Presence là lưới dự phòng, chậm hơn: có thể hơn một phút khi mất mạng.

Khi Redis hỏng và không biết ai online, hệ thống coi mọi người **còn online**: kết thúc trễ đỡ tệ hơn cúp máy oan.

### 6.5 Cấu hình webhook

Đã có sẵn trong `docker-compose.yml`. LiveKit gọi về `http://host.docker.internal:5019/api/calls/livekit-webhook`. Đổi bằng biến `LIVEKIT_WEBHOOK_URL` trong `.env.prod` khi:

- Backend chạy trên Windows còn Docker chạy trong WSL: `host.docker.internal` khi đó trỏ vào WSL, không phải Windows. Dùng địa chỉ IP của Windows nhìn từ WSL, và cho backend nghe trên địa chỉ đó thay vì chỉ `localhost`.
- Backend ở máy khác, hoặc dùng cổng khác.

Trên Ubuntu có bật `ufw`, cần cho phép container gọi vào cổng 5019 của máy chủ.

Kiểm tra: gọi thử một cuộc rồi chạy `docker logs livekit | grep webhook`. Thấy `sent webhook` là được, `failed to send webhook` là sai địa chỉ hoặc bị chặn.

## 7. Bảo mật

**Token** là một JWT được backend ký, nội dung đại ý:

```json
{ "sub": "1", "name": "An", "exp": "5 phút nữa",
  "video": { "room": "<mã cuộc gọi>", "roomJoin": true, "canPublish": true, "canSubscribe": true } }
```

| Rủi ro | Cách xử lý |
|---|---|
| Người lạ vào phòng | Token chỉ mở đúng một phòng, chỉ cấp sau khi kiểm tra quyền |
| Đoán tên phòng | Tên phòng là GUID ngẫu nhiên, và vẫn phải có token |
| Token bị lộ | Hết hạn sau 5 phút. LiveKit tự làm mới token cho người đang trong phòng nên cuộc gọi dài không bị đứt |
| Khóa bí mật bị lộ | Chỉ nằm ở backend và LiveKit, không bao giờ tới trình duyệt. Khóa ngắn hơn 32 byte thì từ chối cấp token |
| Nghe lén trên đường truyền | WebRTC luôn mã hóa bằng DTLS-SRTP |
| Giả mạo webhook để cúp máy người khác | Chữ ký phải đúng khóa bí mật và kèm mã băm SHA-256 của nội dung. Token vào phòng của người dùng cùng khóa ký nhưng không có mã băm nên bị từ chối |
| Trang web bật micro lén | Trình duyệt hỏi quyền, và chỉ cho trên HTTPS hoặc `localhost` |

**Đánh đổi cần biết:** server LiveKit thấy được media ở dạng đã giải mã, vì mã hóa chỉ đi từ máy tới server. Muốn cả server cũng không xem được thì cần mã hóa đầu cuối (SFrame). LiveKit hỗ trợ, nhưng khi đó ta phải tự lo việc phân phối khóa, và mất khả năng ghi hình hay tạo phụ đề ở server.

## 8. Gọi thoại khác gọi video ở đâu

Trong code, gần như chỉ khác **một dòng**: gọi thoại chỉ mở micro, gọi video mở thêm camera. Cùng loại phòng, cùng token, cùng luật kết thúc. Nhờ vậy người đang gọi thoại có thể bật camera giữa chừng.

Khác biệt nằm ở tải:

| | Gọi thoại | Gọi video |
|---|---|---|
| Mỗi người gửi lên | Tối đa 48 kbps, cộng phần dự phòng chống mất gói | Thêm tối đa khoảng 2,3 Mbps |
| CPU máy người dùng | Rất thấp | Cao: nén một hình, giải mã nhiều hình |
| Hỏng thì sao | Mất tiếng là cuộc gọi vô nghĩa | Mất hình vẫn nói chuyện được |

Từ dòng cuối có nguyên tắc: **khi thiếu tài nguyên, hy sinh hình trước, giữ tiếng tới cùng.**

## 9. Tối ưu đang có

### 9.1 Simulcast + adaptiveStream + dynacast

Ba thứ này làm việc cùng nhau:

```mermaid
flowchart LR
    C[Camera của An] --> E1["720p · 1,7 Mbps"]
    C --> E2["360p · 0,45 Mbps"]
    C --> E3["180p · 0,16 Mbps"]
    E1 --> S[LiveKit]
    E2 --> S
    E3 --> S
    S -->|720p| B[Bình: xem An toàn màn hình]
    S -->|180p| D[Chi: An là một ô nhỏ]
    S -.->|không gửi hình| F[Dũng: đã thu nhỏ, ô của An bị ẩn]
```

- **Simulcast** (thư viện bật sẵn): An gửi ba mức chất lượng, server chọn mức cho từng người nhận.
- **adaptiveStream** (ta bật): phía nhận tự đo ô hình to hay nhỏ, có hiện không, rồi xin đúng mức.
- **dynacast** (ta bật): không ai xem mức 720p thì An ngừng nén mức đó, tiết kiệm CPU và mạng.

Ví dụ cuộc gọi 20 người, ai cũng bật camera, mỗi ô nhỏ (tính trên giấy, chưa đo):

| | Không có adaptiveStream | Có |
|---|---|---|
| Mỗi người tải xuống | 19 × 1,7 = 32,3 Mbps | 19 × 0,16 = 3,0 Mbps |
| Server gửi ra | 646 Mbps | 61 Mbps |

### 9.2 Âm thanh

Các mặc định của thư viện, ta giữ nguyên vì hợp với giọng nói:

- **DTX**: im lặng thì gần như không gửi gì.
- **RED**: mỗi gói mang kèm bản sao của gói trước. Mất một gói vẫn nghe liền mạch, đổi lại tốn thêm chút băng thông.
- **Khử vọng, khử ồn, tự chỉnh âm lượng** của trình duyệt.

### 9.3 Phía ứng dụng

| Tối ưu | Lợi ích |
|---|---|
| Chỉ tải `livekit-client` khi bấm gọi | Người chỉ đọc tin không phải tải thư viện media |
| Thu nhỏ màn hình gọi thì ẩn ô bằng CSS, không gỡ khỏi trang | Vẫn nghe đủ tiếng, trong khi adaptiveStream dừng hình đang bị ẩn |
| Kiểm tra cấu hình LiveKit trước khi đổ chuông | Không làm máy người khác reo cho một cuộc gọi chắc chắn hỏng |
| Một cổng UDP cho mọi cuộc gọi | Firewall chỉ mở một cổng |

## 10. Tối ưu có thể làm thêm

Chưa làm. Sắp theo lợi ích so với công sức:

| # | Việc | Được gì | Đổi lại |
|---|---|---|---|
| 1 | Tải thư viện ngay khi chuông reo | Bấm nhận là nối nhanh hơn | Tải thừa nếu từ chối |
| 2 | Mở micro **song song** với việc gọi `AcceptCall` | Bớt một khoảng chờ | Đèn micro sáng dù cuộc gọi có thể đã hết |
| 3 | Dùng preset `speech` (24 kbps) cho gọi thoại | Giảm một nửa băng thông tiếng | Nhạc nghe kém hơn |
| 4 | Giới hạn camera 360p khi trên 9 người | Nhẹ máy người gửi | Phóng to một người thì mờ |
| 5 | Chỉ hiện hình 9 người đang nói, còn lại hiện ảnh đại diện | Nhẹ CPU giải mã, thường là điểm nghẽn ở nhóm đông | Phải làm phân trang |
| 6 | Bật TURN/TLS ở cổng 443 | Gọi được từ mạng công ty chặn chặt | Cần tên miền và chứng chỉ, trễ hơn |
| 7 | Codec VP9 hoặc AV1 | Cùng chất lượng, ít băng thông hơn | Tốn CPU; dynacast chỉ dừng được cả luồng, không dừng từng mức |

**Nên làm số 6 đầu tiên** nếu có người dùng ở mạng công ty: với họ đây là khác biệt giữa gọi được và không gọi được, còn các mục khác chỉ là nhanh hơn.

### Tối ưu thì phải đo gì

| Chỉ số | Cho biết |
|---|---|
| Từ lúc bấm nhận tới tiếng đầu tiên | Người dùng thấy nhanh hay chậm |
| Tỷ lệ nối thành công | Có cần TURN không |
| Mất gói, jitter, thời gian khứ hồi | Mạng tốt hay xấu |
| Số khung hình bị đứng | Trải nghiệm video |
| Băng thông ra của server | Tiền |

Trình duyệt cung cấp gần hết qua `RTCPeerConnection.getStats()`. Hệ thống **chưa thu thập** các số này. Nên có chúng trước khi làm các mục 3, 4, 5, 7, nếu không sẽ không biết đã tốt lên hay chưa.

## 11. Mở rộng quy mô

Có hai phần mở rộng độc lập:

```mermaid
flowchart TB
    subgraph Nay["Hiện tại"]
        B2[Backend 1] --> R[(Redis:<br/>trạng thái cuộc gọi)]
        B3[Backend 2] --> R
        B2 -.-> L1[1 LiveKit]
    end
    subgraph Sau["Khi LiveKit quá tải"]
        L2[LiveKit 1] --> R2[(Redis của LiveKit)]
        L3[LiveKit 2] --> R2
    end
    Nay ==> Sau
```

**Media.** LiveKit chạy nhiều node khi có Redis, nhưng **mỗi phòng nằm trọn trên một node**. Với giới hạn 20 người thì không đáng ngại. Benchmark do LiveKit công bố cho một phòng 150 người cùng gửi và nhận video 720p trên máy 16 nhân: CPU 85%, gửi ra 93 MB mỗi giây. Đó là số của nhà phát triển trên máy của họ; container ở đây chỉ được cấp 1 GB RAM và chưa đo tải.

**Báo hiệu.** Trạng thái nằm trong Redis, nên An gọi qua server 1 và Bình nhận ở server 2 vẫn được. Mới kiểm chứng bằng test, chưa chạy hai backend thật. Các hướng đã cân nhắc:

| Hướng | Nhận xét |
|---|---|
| **Đã chọn:** lưu trong Redis, chỉ ghi khi chưa ai sửa | Quy tắc vẫn viết bằng C# trong `CallSession` |
| Lưu trong Redis, sửa bằng script Lua | Không phải làm lại khi va chạm, nhưng quy tắc phải viết lại bằng Lua |
| Khóa phân tán (Redlock) quanh code hiện tại | Ít sửa code, nhưng phải xử lý khóa hết hạn giữa chừng |
| Định tuyến mọi thành viên của một hội thoại về cùng server | Không cần Redis, nhưng load balancer phải hiểu hội thoại |
| Dùng LiveKit làm nguồn sự thật duy nhất | Gọn cho phần "ai trong phòng", nhưng LiveKit không biết "đang đổ chuông" |

## 12. Các quyết định và đánh đổi

| Quyết định | Được | Mất | Đổi ý khi |
|---|---|---|---|
| SFU cho mọi cuộc gọi | Một đường code, nhóm 20 người | Tốn băng thông server cả với 1-1 | Tiền băng thông của 1-1 quá lớn |
| Tự chạy LiveKit | Không trả tiền theo phút, dữ liệu ở nhà | Tự vận hành, một địa điểm | Người dùng ở nhiều châu lục |
| Backend không gọi LiveKit, chỉ nhận webhook | Ít phụ thuộc, dễ test | Không đuổi được người khỏi phòng | Cần kiểm duyệt cuộc gọi |
| Trạng thái trong Redis, chung một key | Nhiều server, khởi động lại không mất | Redis hỏng thì không gọi được | Hàng trăm cuộc gọi cùng lúc: tách key |
| Chờ thêm 10 giây sau khi LiveKit báo mất người | Chịu được mạng chập chờn, tải lại tab | Người kia chờ khoảng nửa phút | Người dùng phàn nàn chờ lâu |
| Webhook chỉ ghi nhận, bộ quét mới kết thúc cuộc gọi | Một nơi duy nhất ra quyết định | Trễ thêm tối đa 5 giây | Cần phản ứng tức thì |
| Giới hạn 20 người | Theo cách Teams làm với nhóm chat | Nhóm lớn không gọi được | Đã đo tải |
| Đổ chuông mọi thành viên rảnh | Ai cũng biết có cuộc gọi | Nhóm 20 người reo cùng lúc | Người dùng thấy phiền |

**Cách suy nghĩ chung** khi thiết kế một chức năng như vậy:

1. Tách phần cần *đúng* (báo hiệu) khỏi phần cần *nhanh* (media).
2. Tính trên giấy trước. Bảng ở mục 3 đủ loại P2P cho nhóm 20 người mà không cần viết dòng code nào.
3. Hỏi "ai biết sự thật?" cho từng dữ kiện. Lỗi ở mục 5.3 sinh ra vì dùng presence để đoán điều mà chỉ trình duyệt và LiveKit biết. Webhook sửa đúng chỗ đó.
4. Với mỗi bước, hỏi "nếu tin này không bao giờ tới thì sao?". Mỗi trạng thái chờ đều phải có hạn.
5. Ghi lại điều kiện để đổi ý, như cột cuối ở trên.

## 13. Khi có sự cố

| Sự cố | Người dùng thấy | Hệ thống làm gì |
|---|---|---|
| LiveKit chết | "Không kết nối được máy chủ cuộc gọi"; đang gọi thì báo bị ngắt | Báo rời cuộc gọi. Chat không ảnh hưởng |
| Mạng chập chờn | "Mạng yếu, đang kết nối lại..." | LiveKit tự nối lại |
| Backend khởi động lại | Đang nói thì **vẫn nói tiếp**, vì media không qua backend | Quên cuộc gọi: cúp máy không ghi nhật ký, người kia phải tự cúp |
| Webhook không tới được backend | Không thấy gì khác | LiveKit thử lại vài lần. Không được thì presence vẫn dọn cuộc gọi, chậm hơn, và sót trường hợp còn tab khác đang mở |
| SignalR đứt nhưng media còn | Vẫn nói chuyện bình thường | Nối lại trong 30 giây sau khi bị coi là offline thì không sao |
| Redis chết | Đang nói thì vẫn nói tiếp; khó gọi mới vì thông báo realtime không tới | Coi mọi người còn online |
| Thiếu micro hoặc camera | Báo lỗi cụ thể, vẫn nghe được | |
| Trình duyệt chặn tự phát tiếng | Nút "Bấm để bật âm thanh" | |
| Mở cùng cuộc gọi ở tab thứ hai | Tab cũ báo bị ngắt, tab mới dùng tiếp | LiveKit chỉ cho mỗi người một kết nối |

## 14. Giới hạn và tự thực hành

### Giới hạn hiện tại

- Chưa đo với 20 người, với mạng thật giữa hai địa điểm, và với TURN. Đã kiểm tra tới 3 người, trên một máy, với camera mô phỏng, trên Edge.
- Người bấm nhận rồi sập trước khi nối tới LiveKit, trong khi còn tab khác đang mở: không có webhook nào nói về họ, nên người kia phải tự cúp máy.
- Người bị xóa khỏi nhóm giữa cuộc gọi vẫn ở trong phòng tới khi tự rời.
- Đóng hết trang web thì không có chuông: chưa có thông báo đẩy.
- Chưa có chia sẻ màn hình, ghi hình, chọn micro và camera.

### Thực hành

Chạy test luật cuộc gọi:

```bash
cd SocialBackEndW && dotnet test SocialBackEnd.Tests --filter "FullyQualifiedName~CallTests"
```

Xem số liệu thật: mở `edge://webrtc-internals` hoặc `chrome://webrtc-internals` trong lúc gọi video. Tìm `outbound-rtp` và xem có mấy dòng video (mỗi mức simulcast một dòng). Thu nhỏ cửa sổ ở máy bên kia và xem mức cao ngừng gửi.

Câu hỏi tự kiểm tra:

1. Nhóm 6 người dùng P2P thì mỗi người tải lên bao nhiêu? (mục 3)
2. Vì sao backend khởi động lại mà hai người vẫn nói chuyện được? (mục 4)
3. Vì sao không ghi nhật ký cuộc gọi ở bên trong khóa? (mục 6.3)
4. Bỏ `keepalive` thì lỗi nào quay lại? (mục 5.3)
5. Vì sao tin "đã rời" phải kèm mã phiên? (mục 6.4)
6. Có webhook rồi thì có bỏ được việc kiểm tra presence không? (mục 6.4, câu hỏi mở)

## 15. Từ khóa và nguồn đọc thêm

**Nền tảng:** WebRTC, SDP offer/answer, ICE candidate, STUN, TURN, NAT traversal, DTLS-SRTP, Opus, VP8, jitter buffer, mDNS ICE candidate

**Kiến trúc:** SFU, MCU, mesh, signaling vs media plane, room, track, finite state machine, derived state, critical section

**Tối ưu:** simulcast, SVC, dynacast, adaptive stream, congestion control, DTX, RED, packet loss concealment, time to first audio, getStats

**Vận hành và bảo mật:** JWT grant, SFrame, end-to-end encryption, webhook, TURN over TLS, fetch keepalive, pagehide vs beforeunload, Redlock

Kiến thức nền:

- [WebRTC connectivity (MDN)](https://developer.mozilla.org/en-US/docs/Web/API/WebRTC_API/Connectivity) và [các giao thức của WebRTC (MDN)](https://developer.mozilla.org/en-US/docs/Web/API/WebRTC_API/Protocols)
- [Báo hiệu, NAT và đánh đổi mesh/SFU/MCU (freeCodeCamp)](https://www.freecodecamp.org/news/how-webrtc-scales-signaling-nat-traversal-and-the-mesh-sfu-mcu-tradeoff/)
- [SFU là gì (BlogGeek)](https://bloggeek.me/webrtcglossary/sfu/) và [giới hạn của P2P mesh](https://bloggeek.me/webrtc-p2p-mesh/)

LiveKit:

- [Codec, simulcast, dynacast, DTX, RED](https://docs.livekit.io/transport/media/advanced/) và [giới thiệu simulcast](https://livekit.com/blog/an-introduction-to-webrtc-simulcast)
- [Token và quyền](https://docs.livekit.io/frontends/reference/tokens-grants/), [webhook](https://docs.livekit.io/intro/basics/rooms-participants-tracks/webhooks-events/), [mã hóa](https://docs.livekit.io/transport/encryption/)
- [Benchmark](https://docs.livekit.io/transport/self-hosting/benchmark/), [chạy nhiều node](https://docs.livekit.io/transport/self-hosting/distributed/), [cổng mạng](https://docs.livekit.io/transport/self-hosting/ports-firewall/)

Khác:

- [SFrame, RFC 9605](https://www.rfc-editor.org/rfc/rfc9605)
- [Giới hạn của Microsoft Teams](https://learn.microsoft.com/en-us/microsoftteams/limits-specifications-teams)
