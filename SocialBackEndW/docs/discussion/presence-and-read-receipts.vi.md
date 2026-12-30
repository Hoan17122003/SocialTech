# Online/offline và "đã xem": học từ con số không

Tài liệu cho người mới. Bạn chỉ cần biết C# cơ bản; Redis và SignalR được giải thích khi gặp tới. Đọc xong, bạn sẽ trả lời được:

- Vì sao "người này có đang online không?" là câu hỏi khó hơn vẻ ngoài của nó.
- Hệ thống biết một người offline bằng cách nào khi chính người đó không thể báo.
- "Đã xem" được lưu ra sao mà không cần ghi một dòng cho mỗi tin nhắn.
- Khi Redis hoặc một server chết thì chuyện gì xảy ra.

Bức tranh chung của chat nằm ở [chat-and-call-system.vi.md](chat-and-call-system.vi.md).

## Mục lục

1. [Bài toán](#1-bài-toán)
2. [Kiến thức nền](#2-kiến-thức-nền)
3. [Ý tưởng chính: hợp đồng thuê có hạn](#3-ý-tưởng-chính-hợp-đồng-thuê-có-hạn)
4. [Dữ liệu trong Redis](#4-dữ-liệu-trong-redis)
5. [Từng luồng online/offline](#5-từng-luồng-onlineoffline)
6. [Phân tích sâu ba script Lua](#6-phân-tích-sâu-ba-script-lua)
7. [Mất bao lâu để thấy offline](#7-mất-bao-lâu-để-thấy-offline)
8. [Nhiều server: Redis backplane](#8-nhiều-server-redis-backplane)
9. ["Đã xem"](#9-đã-xem)
10. [Khi có sự cố](#10-khi-có-sự-cố)
11. [Các hướng khác và lý do không chọn](#11-các-hướng-khác-và-lý-do-không-chọn)
12. [Giới hạn hiện tại](#12-giới-hạn-hiện-tại)
13. [Tự thực hành](#13-tự-thực-hành)
14. [Từ khóa và nguồn đọc thêm](#14-từ-khóa-và-nguồn-đọc-thêm)

## 1. Bài toán

Cách nghĩ đầu tiên thường là: mở trang thì ghi `online = true`, đóng trang thì ghi `false`. Cách này hỏng trong thực tế:

| Tình huống | Điều gì sai |
|---|---|
| Mở hai tab, đóng một tab | Bị ghi offline dù tab kia còn mở |
| Tải lại trang (F5) | Bạn bè thấy offline rồi online liên tục |
| Rút dây mạng, hết pin | Không ai gửi lệnh ghi `false` |
| Server bị tắt đột ngột | Mọi người trên server đó online mãi mãi |
| Chạy hai server | Server 1 không biết ai đang nối vào server 2 |

Điểm chung: **offline là sự vắng mặt của tín hiệu**, mà sự vắng mặt thì không tự báo được. Phải có ai đó để ý và rút ra kết luận sau một khoảng chờ.

Bản cũ đếm kết nối trong bộ nhớ của một server. Nó xử lý được hai tab, nhưng không dùng được khi có server thứ hai.

## 2. Kiến thức nền

**SignalR** giữ một đường nối hai chiều giữa trình duyệt và server. Mỗi tab có một `ConnectionId` riêng. Server gọi `OnConnectedAsync` khi tab nối vào và `OnDisconnectedAsync` khi đường nối kết thúc. Nếu server bị tắt đột ngột, hàm thứ hai **không được gọi**.

**Redis** là kho dữ liệu nằm trong bộ nhớ, mọi server cùng truy cập được. Ở đây cần ba thứ:

- **Sorted set**: tập hợp mà mỗi phần tử có một điểm số, luôn được sắp theo điểm. Hỏi "phần tử nào có điểm nhỏ hơn X" rất nhanh.
- **TTL**: đặt hạn cho một key, hết hạn thì Redis tự xóa.
- **Script Lua**: nhiều lệnh chạy liền một mạch, không lệnh nào của người khác chen vào giữa.

## 3. Ý tưởng chính: hợp đồng thuê có hạn

Thay vì ghi "đang online", ta ghi "**được tính là online tới 10:00:30**". Còn sống thì gia hạn. Ngừng gia hạn thì tự hết hạn. Trong hệ phân tán, cách này gọi là **lease**.

Giống giữ bàn ở quán cà phê: quán giữ bàn 30 phút và bạn gọi điện để gia hạn. Nếu bạn quên, bàn tự trống; quán không cần bạn báo hủy.

| Thông số | Giá trị | Ý nghĩa |
|---|---|---|
| Lease | 30 giây | Một kết nối được tính trong bao lâu nếu không ai gia hạn |
| Gia hạn | mỗi 10 giây | Hỏng hai lần liên tiếp vẫn chưa hết hạn |
| Grace | 10 giây | Thời gian chờ sau khi đóng tab, để F5 không làm nhấp nháy |
| Quét | mỗi 5 giây | Tìm người đã hết hạn và báo cho bạn bè |

Vòng đời của một người dùng:

```mermaid
flowchart LR
    F([Offline]) -->|"Tab đầu tiên nối vào<br/>BÁO online"| O([Online])
    O -->|"Tab cuối cùng đóng<br/>không báo"| C(["Chờ quay lại<br/>(vẫn hiện online)"])
    C -->|"Quay lại trong 10 giây<br/>không báo"| O
    C -->|"Hết 10 giây<br/>BÁO offline"| F
    O -->|"Server chết, hết lease 30 giây<br/>BÁO offline"| F
```

Khi đang online, việc gia hạn và mở hay đóng thêm tab không đổi trạng thái. Bạn bè chỉ nhận tin ở các mũi tên có chữ **BÁO**. Người dùng F5 mười lần thì bạn bè không nhận gì cả.

## 4. Dữ liệu trong Redis

| Key | Kiểu | Nội dung | Trả lời câu hỏi |
|---|---|---|---|
| `{chat-presence}:connections:{userId}` | Sorted set | `ConnectionId` → giờ hết lease | Người này còn tab nào sống? |
| `{chat-presence}:online` | Sorted set | `userId` → giờ bị tính là offline | Ai đang online? Ai vừa hết hạn? |
| `{chat-presence}:seen:{userId}` | String, TTL 30 ngày | Dấu hiệu sống gần nhất | "Hoạt động 5 phút trước" |

Ví dụ An mở hai tab, Bình vừa đóng tab cuối lúc 10:00:12 (giờ được viết cho dễ đọc, thực tế là mili giây):

```text
{chat-presence}:connections:1   conn-A → 10:00:30    conn-B → 10:00:34
{chat-presence}:online          1 → 10:00:34         2 → 10:00:22
{chat-presence}:seen:2          10:00:12
```

**Vì sao cần cả `online` lẫn `connections`?** Chỉ có `connections` thì muốn tìm người hết hạn phải duyệt key của mọi người. `online` gom tất cả vào một tập đã sắp theo giờ hết hạn, nên bộ quét chỉ lấy đúng phần đầu.

**Vì sao có dấu `{ }` trong tên?** Redis Cluster chia key ra nhiều máy, còn một script chỉ chạy được khi các key ở cùng một nơi. Phần trong ngoặc nhọn (hash tag) buộc chúng nằm chung.

## 5. Từng luồng online/offline

Các file liên quan:

| File | Vai trò |
|---|---|
| [IChatPresence.cs](../../SocialBackEnd/Application/Ports/Outbound/Chat/IChatPresence.cs) | Interface: nghiệp vụ chỉ biết tới đây |
| [RedisChatPresence.cs](../../SocialBackEnd/Infrastructure/chat/RedisChatPresence.cs) | Ba script và cách đọc trạng thái |
| [ChatPresenceWorker.cs](../../SocialBackEnd/Infrastructure/chat/ChatPresenceWorker.cs) | Gia hạn và quét theo nhịp |
| [ChatHub.cs](../../SocialBackEnd/Infrastructure/chat/ChatHub.cs) | Nhận sự kiện nối và ngắt |
| [ChatAdapter.cs](../../SocialBackEnd/Application/Services/ChatAdapter.cs) | `NotifyPresenceAsync`: quyết định báo cho ai |

### 5.1 Vào trang

```mermaid
sequenceDiagram
    autonumber
    participant A as Trình duyệt An
    participant H as ChatHub
    participant R as Redis
    participant S as ChatAdapter
    participant B as Trình duyệt Bình
    A->>H: Nối SignalR
    H->>R: HoldScript(An, connectionId, 30 giây)
    R-->>H: 1 = An chưa có trong online
    H->>S: NotifyPresenceAsync(An)
    S->>S: Lấy bạn chat 1-1, bỏ người đã chặn nhau
    S->>R: Đọc trạng thái mới nhất của An
    S->>B: chat.presence.changed (isOnline = true)
    Note over A,B: Tab thứ hai của An: Redis trả 0, không báo ai
```

### 5.2 Đóng tab và F5

```mermaid
sequenceDiagram
    autonumber
    participant A as Trình duyệt An
    participant H as ChatHub
    participant R as Redis
    participant W as ChatPresenceWorker
    participant B as Trình duyệt Bình
    A->>H: Đóng tab cuối cùng
    H->>R: ReleaseScript: xóa kết nối, hạn online = bây giờ + 10 giây
    Note over H,B: Chưa báo ai
    alt F5: nối lại sau 2 giây
        A->>H: Nối SignalR
        H->>R: HoldScript: hạn online = bây giờ + 30 giây
        R-->>H: 0 = An vẫn đang trong online
        Note over B: Không thấy gì thay đổi
    else Rời đi thật
        W->>R: TakeOfflineScript (mỗi 5 giây)
        R-->>W: An đã quá hạn, đã lấy ra khỏi online
        W->>B: chat.presence.changed (isOnline = false, lastSeenAtUtc)
    end
```

### 5.3 Server chết

```mermaid
sequenceDiagram
    autonumber
    participant S2 as Server 2 (An đang nối)
    participant R as Redis
    participant S1 as Server 1
    participant B as Bình (nối vào server 1)
    loop Mỗi 10 giây
        S2->>R: Gia hạn lease cho An
    end
    Note over S2: Bị tắt đột ngột, OnDisconnectedAsync không chạy
    Note over R: Không ai gia hạn, lease của An trôi về 0
    S1->>R: Quét mỗi 5 giây
    R-->>S1: An đã quá hạn
    S1->>B: An offline
```

Server nào cũng quét **toàn bộ** danh sách, không chỉ người của mình. Nhờ vậy người của server chết được dọn bởi server còn sống. Nếu trình duyệt của An kịp nối lại vào server khác trước khi hết hạn thì Bình không thấy gì.

### 5.4 Một nhịp của worker

```mermaid
flowchart TD
    T([Mỗi 5 giây]) --> Q{Nhịp chẵn?}
    Q -->|Có, tức mỗi 10 giây| R[Gia hạn mọi kết nối của server này]
    R --> N{Có người không nằm trong online?}
    N -->|Có: Redis từng mất dữ liệu hoặc lease đã hết| U[Báo họ online trở lại]
    N -->|Không| S
    U --> S[Quét: lấy tối đa 200 người đã hết hạn]
    Q -->|Không| S
    S --> G{Có ai không?}
    G -->|Có| O[Đọc lại trạng thái rồi báo bạn bè]
    G -->|Không| E([Chờ nhịp sau])
    O --> E
    R -.->|Redis lỗi| L[Ghi log, thử lại ở nhịp sau]
    S -.->|Redis lỗi| L
    L --> E
```

**Vì sao đọc lại trạng thái ngay trước khi báo?** Giữa lúc quét và lúc báo, người đó có thể vừa quay lại. Gửi thứ đang đúng ở thời điểm gửi an toàn hơn gửi kết luận từ trước.

### 5.5 Quyết định online hay offline

```mermaid
flowchart TD
    A[Cần hiện trạng thái của X] --> B{Hai bên có chặn nhau?}
    B -->|Có| H[Hiện ngoại tuyến, không kèm giờ]
    B -->|Không| C{Đọc được Redis?}
    C -->|Không| H
    C -->|Có| D{X có trong online?}
    D -->|Có| E[Đang hoạt động]
    D -->|Không| F{Có key seen?}
    F -->|Có| G["Hoạt động N phút trước"]
    F -->|Không| I[Ngoại tuyến]
```

Khi chặn nhau, giờ hoạt động cũng bị giấu. Nếu chỉ giấu chấm xanh mà để lại giờ thì người bị chặn vẫn theo dõi được.

## 6. Phân tích sâu ba script Lua

### Vì sao phải dùng script

Giả sử viết bằng các lệnh rời: đọc xem An còn kết nối không, thấy không còn, rồi xóa An khỏi `online`. Nếu An nối lại đúng giữa hai bước:

```mermaid
sequenceDiagram
    participant S1 as Server 1 (quét)
    participant R as Redis
    participant S2 as Server 2 (An nối lại)
    S1->>R: Hạn của An? → đã quá
    S2->>R: An nối lại, hạn mới = +30 giây
    S1->>R: Xóa An khỏi online
    Note over R: SAI: An đang nối mà bị ghi offline
```

Lỗi này gọi là **race condition**: từng bước đều đúng, sai ở chỗ người khác chen vào giữa. Redis chạy trọn một script rồi mới nhận lệnh khác, nên khoảng hở đó không tồn tại.

### HoldScript: nối vào hoặc gia hạn

1. Xóa các kết nối đã quá hạn của người này.
2. Ghi kết nối hiện tại với hạn mới.
3. Đặt TTL cho cả key, để người không bao giờ quay lại không để rác.
4. Ghi dấu hiệu sống vào `seen`.
5. Ghi người này vào `online`. `ZADD` trả về 1 nếu là phần tử **mới**, tức là vừa chuyển từ offline sang online.

Bước 5 đáng chú ý nhất: không cần hỏi "trước đó có online không?", vì chính lệnh ghi đã trả lời. Hai tab mở cùng lúc thì chỉ một tab nhận số 1, nên chỉ báo một lần.

### ReleaseScript: đóng một kết nối

1. Xóa kết nối này và các kết nối quá hạn.
2. Tìm kết nối còn hạn dài nhất.
3. Còn tab khác thì hạn online bằng hạn của tab đó. Không còn thì hạn bằng bây giờ + 10 giây.

Tham số `XX` nghĩa là "chỉ sửa nếu đã có". Thiếu nó, một lệnh ngắt kết nối tới muộn sẽ làm người đã offline sống lại thêm 10 giây.

### TakeOfflineScript: quét

Lấy người quá hạn **và** xóa họ trong cùng một script. Hai server quét cùng lúc thì mỗi người chỉ rơi vào tay một server, nên không báo trùng. Không cần bầu server trưởng.

### Dùng đồng hồ của ai?

Đồng hồ các server có thể lệch nhau vài giây. Nếu server A ghi hạn theo giờ của nó và server B so bằng giờ của mình thì sẽ có người bị offline oan. Cả ba script đều gọi `TIME` của Redis, nên chỉ có một đồng hồ.

## 7. Mất bao lâu để thấy offline

| Tình huống | Cách tính | Bạn bè thấy offline sau |
|---|---|---|
| Đóng tab bình thường | 10 giây grace + tối đa 5 giây chờ quét | 10–15 giây |
| Mất mạng | SignalR chờ tối đa khoảng 30 giây mới kết luận đứt + như trên | tối đa khoảng 45 giây |
| Server chết | Lease còn lại 20–30 giây + tối đa 5 giây chờ quét | 20–35 giây |

Đo trên máy phát triển: đóng tab từ 10,6 tới 15,2 giây trong năm lần chạy; tắt một trong hai server 31,2 và 31,3 giây. Dòng "mất mạng" suy ra từ thiết lập mặc định của SignalR, chưa đo.

Đây là đánh đổi: giảm lease thì phát hiện nhanh hơn, nhưng gia hạn dày hơn và mạng chập chờn dễ gây báo nhầm. Với một chấm xanh, chậm nửa phút là chấp nhận được.

**Chi phí gia hạn** (tính toán, chưa đo tải): mỗi kết nối tốn một script mỗi 10 giây. 10.000 kết nối là khoảng 1.000 script mỗi giây, chia thành lô 500.

## 8. Nhiều server: Redis backplane

Biết ai online mới là một nửa. Nửa còn lại: Bình nối vào server 1, An gửi tin từ server 2, làm sao tin tới được Bình?

```mermaid
flowchart LR
    A[An] <--> S2[Server 2]
    B[Bình] <--> S1[Server 1]
    S2 -->|1. Gửi cho user Bình| P((Redis pub/sub))
    P -->|2. Phát tới các server| S1
    P --> S2
    S1 -->|3. Bình đang nối ở đây| B
```

Gói `Microsoft.AspNetCore.SignalR.StackExchangeRedis` làm việc này. Code nghiệp vụ không đổi, vẫn gọi "gửi cho người dùng X".

- **Presence** trả lời "người này có online không?" và cần *lưu* trạng thái.
- **Backplane** chuyển tin giữa các server và *không lưu gì*. Tin phát lúc Redis chết là mất; trình duyệt tải lại dữ liệu khi nối lại để bù.

Khi chạy nhiều server còn cần **sticky session** ở load balancer: các request của một kết nối SignalR phải về cùng một server.

> Dùng bản **8.0.34 trở lên** của gói này. Các bản 8.0 cũ hơn có lỗ hổng từ chối dịch vụ mức cao ([GHSA-wr8v-9x5q-ggcm](https://github.com/advisories/GHSA-wr8v-9x5q-ggcm)).

## 9. "Đã xem"

### 9.1 Lưu một mốc thời gian, không lưu từng tin

Cách dễ nghĩ tới là bảng `(tin nhắn, người đọc, giờ đọc)`. Nhóm 20 người có 1.000 tin sẽ cần gần 20.000 dòng.

Nhưng người ta đọc tin theo thứ tự. Đã đọc tin lúc 10:05 thì các tin trước đó cũng đã qua. Vậy mỗi người chỉ cần **một mốc**: "đã đọc tới 10:05".

```text
Tin:        10:01   10:03   10:05   10:07   10:09
Mốc của Bình: ───────────────►│ 10:05
                              └── 2 tin sau mốc = chưa đọc
```

Một mốc trả lời được cả hai câu hỏi:

- **Số chưa đọc của Bình** = số tin của người khác sau mốc của Bình.
- **An có thấy "Đã xem" không** = mốc của Bình ≥ giờ gửi tin cuối của An.

Mốc nằm ở MySQL: `ChatConversationParticipants.LastReadAtUtc` cho 1-1 và nhóm, `CommunityMemberships.LastVisitedAtUtc` cho cộng đồng. Không để ở Redis, vì mất mốc là mọi tin cũ thành chưa đọc. Online thì mất cũng tự dựng lại được sau tối đa 10 giây.

### 9.2 Khi nào được tính là đã xem

```mermaid
flowchart TD
    A[Có tin chưa đọc] --> B{Khung chat đang mở?}
    B -->|Không| N[Giữ là chưa đọc]
    B -->|Có| C{Tab đang hiển thị?}
    C -->|Không| N
    C -->|Có| D{Cửa sổ đang được chọn?}
    D -->|Không, bị cửa sổ khác che| N
    D -->|Có| E{Danh sách đang ở cuối?}
    E -->|Không, đang đọc tin cũ| N
    E -->|Có| F["MarkRead(hội thoại, giờ của tin mới nhất đang hiện)"]
    N -.->|Quay lại tab, chọn cửa sổ, cuộn xuống| B
```

Bản cũ chỉ xét "tab đang hiển thị". Cửa sổ nằm sau Word vẫn được trình duyệt coi là hiển thị, và người đang cuộn lên đọc tin tuần trước chưa thấy tin mới. Cả hai trường hợp đó từng bị báo nhầm là đã xem.

**Vì sao gửi kèm giờ của tin?** Bản cũ gửi "đã đọc tới *bây giờ*". Nếu một tin tới đúng lúc lệnh đang trên đường, tin đó bị tính là đã đọc dù chưa hiện ra. Gửi giờ của tin mới nhất đang hiện thì tin đến sau vẫn là chưa đọc.

### 9.3 Từ lúc nhìn thấy tới lúc hiện "Đã xem"

```mermaid
sequenceDiagram
    autonumber
    participant B as Bình (tab đang xem)
    participant H as ChatHub
    participant D as MySQL
    participant B2 as Điện thoại của Bình
    participant A as An
    A->>B: Tin gửi lúc 10:05 (An thấy "✓ Đã gửi")
    B->>H: MarkRead(hội thoại, 10:05)
    H->>H: Kiểm tra quyền, giới hạn tần suất, chặn giờ tương lai
    H->>D: UPDATE ... SET mốc = 10:05 WHERE mốc < 10:05
    alt Có dòng thay đổi
        D-->>H: 1
        H->>B2: chat.read → xóa số chưa đọc
        H->>A: chat.read → "✓✓ Đã xem"
    else Mốc đã ở đó hoặc xa hơn
        D-->>H: 0
        Note over H,A: Không gửi gì
    end
```

- **Mốc chỉ tiến, không lùi.** Điều kiện `WHERE mốc < giá trị mới` nằm trong chính lệnh UPDATE. Điện thoại gửi mốc 10:05 tới muộn sau khi máy tính đã gửi 10:09 thì không làm gì cả. Đọc ra, so bằng C# rồi ghi lại sẽ gặp race condition như ở mục 6.
- **Chặn giờ tương lai.** Client gửi năm 2099 thì server dùng giờ hiện tại, nếu không mọi tin sau này đều bị coi là đã xem.
- **Báo cho chính người đọc**, để số chưa đọc ở tab và thiết bị khác cùng về 0.

### 9.4 Ý nghĩa của từng dấu

| Hiển thị | Nghĩa là |
|---|---|
| Đang gửi | Server chưa trả lời |
| `✓ Đã gửi` | Server đã lưu tin, người nhận chưa xem |
| `✓✓ Đã xem` | 1-1: mốc của người kia đã tới tin này |
| `✓✓ An, Bình đã xem` | Nhóm: tối đa 3 tên, rồi "và N người khác" |

Nhãn không kèm giờ, vì mốc là giờ **gửi** của tin chứ không phải lúc người kia mở ra xem. Muốn hiện giờ xem thì cần lưu thêm một cột riêng.

Dấu chỉ hiện dưới tin cuối cùng nếu tin đó là của bạn. Nhóm trên 20 người và cộng đồng không phát "đã xem": mỗi lượt đọc sẽ nhân lên theo số thành viên.

**Không có dấu "đã nhận".** Muốn có thì thiết bị nhận phải gửi xác nhận cho từng tin, và cần thêm một mốc `LastDeliveredAtUtc`. Thiết kế một mốc vẫn áp dụng được nếu sau này cần.

## 10. Khi có sự cố

| Sự cố | Người dùng thấy | Tự phục hồi thế nào |
|---|---|---|
| Redis chết | Chat vẫn mở, ai cũng hiện ngoại tuyến. Tin realtime và "đã xem" ngừng tới; gửi tin mới báo lỗi vì phần chống gửi trùng cũng dùng Redis | Nhịp gia hạn sau khi Redis sống lại ghi lại mọi kết nối |
| Redis mất sạch dữ liệu | Có thể mất chấm xanh tối đa 10 giây | Gia hạn thấy người "mới" nên báo online lại |
| Một server chết | Người của server đó offline sau 20–35 giây | Trình duyệt tự nối lại, qua server khác nếu có load balancer |
| Lệnh ngắt kết nối bị lỗi | Offline chậm hơn | Lease hết hạn |
| `MarkRead` bị lỗi | Số chưa đọc hiện lại khi tải inbox | Lần xem sau gửi lại |

Nguyên tắc: **presence chỉ để trang trí**. Lỗi ở đây được ghi log chứ không từ chối kết nối. Riêng cuộc gọi thì ngược lại: khi không đọc được Redis, hệ thống coi người trong cuộc gọi là *còn online*, vì cúp máy oan tệ hơn kết thúc trễ.

## 11. Các hướng khác và lý do không chọn

### Lưu trạng thái online

| Hướng | Điểm mạnh | Vì sao không chọn |
|---|---|---|
| Đếm trong bộ nhớ (bản cũ) | Đơn giản, nhanh nhất | Chỉ đúng với một server |
| Bộ đếm `INCR`/`DECR` trong Redis | Rất ít code | Server chết thì không ai trừ, bộ đếm sai mãi |
| Một key có TTL cho mỗi người | Đơn giản, tự hết hạn | Hết hạn là key biến mất trong im lặng, không ai biết để báo |
| Key có TTL + keyspace notification | Redis báo khi key hết hạn | Tin báo có thể mất và có thể tới trễ; mọi server đều nhận nên phải tự chống báo trùng |
| Cột `LastSeen` trong MySQL | Không thêm hạ tầng | Ghi liên tục vào kho dữ liệu chính cho thông tin tạm thời |
| Trình duyệt tự gửi heartbeat | Biết tab còn hoạt động thật | SignalR đã có ping; thêm một lớp nữa là tốn mạng hai lần |
| Dịch vụ ngoài (Ably, Pusher, Azure SignalR) | Không phải vận hành | Tốn phí, dữ liệu người dùng đi ra ngoài |
| **Sorted set + lease + quét (đã chọn)** | Đúng khi server chết, đúng với nhiều tab và nhiều server, báo một lần | Phức tạp hơn, phát hiện chậm vài chục giây |

Redis được chọn thay vì một công nghệ mới còn vì dự án đã có nó cho cache và chống gửi trùng.

### Lưu "đã xem"

| Hướng | Khi nào nên dùng |
|---|---|
| Một dòng cho mỗi tin và mỗi người | Cần biết chính xác ai đọc tin nào, ví dụ thông báo bắt buộc trong công ty |
| Mốc theo số thứ tự tin | Hội thoại có số thứ tự tăng dần; tránh được hai tin trùng thời điểm |
| **Mốc theo thời gian (đã chọn)** | Tin đã được sắp theo thời gian, và cột này có sẵn |

## 12. Giới hạn hiện tại

- **Cuộc gọi và giới hạn tần suất vẫn ở trong bộ nhớ** (`CallRegistry`, `ChatRateLimiter`). Presence và tin nhắn chạy được trên nhiều server, cuộc gọi thì chưa: chỉ nên mở nhiều server sau khi chuyển `CallRegistry` sang Redis.
- **Hai tin báo sát nhau có thể tới sai thứ tự.** Server 1 báo offline cùng lúc server 2 báo online thì trình duyệt có thể nhận ngược. Lần tải inbox sau sẽ sửa lại. Cách khắc phục hẳn là kèm số phiên bản vào tin báo.
- **Mỗi lần quét lấy tối đa 200 người.** Khi 10.000 người rớt cùng lúc trên một server, cần khoảng 50 nhịp (hơn 4 phút) để báo hết, nhiều server thì nhanh hơn. Phần trạng thái cũng chờ theo, vì "online" là còn nằm trong danh sách.
- **Chỉ báo cho người đã có chat 1-1.** Thành viên nhóm mà bạn chưa từng chat riêng chỉ có trạng thái lúc tải danh sách, không cập nhật trực tiếp.
- **Chưa có chế độ "ẩn trạng thái"** và "vắng mặt" (tab mở nhưng không dùng).

## 13. Tự thực hành

Xem dữ liệu thật trong khi mở và đóng tab:

```bash
redis-cli ZRANGE "{chat-presence}:online" 0 -1 WITHSCORES
redis-cli ZRANGE "{chat-presence}:connections:1" 0 -1 WITHSCORES
redis-cli TIME
```

Chạy test của phần này. Test Redis bị bỏ qua nếu thiếu biến môi trường, và nên trỏ vào một Redis riêng cho test:

```bash
SOCIALTECH_TEST_REDIS=127.0.0.1:6390 dotnet test SocialBackEnd.Tests --filter "FullyQualifiedName~Presence"
```

Thử tự trả lời trước khi xem lại tài liệu:

1. Đổi Lease thành 8 giây mà giữ nhịp gia hạn 10 giây thì sao? (mục 3)
2. Bỏ `XX` trong ReleaseScript thì ai bị hiện sai? (mục 6)
3. Vì sao `MarkRead` không gửi giờ hiện tại? (mục 9.2)
4. Có ba server, An offline. Bình nhận mấy tin báo? (mục 6)

## 14. Từ khóa và nguồn đọc thêm

**Online/offline:** presence system, lease, heartbeat, grace period, debounce, failure detection, sorted set expiry, Redis Lua atomicity, race condition, check-then-act, clock skew, Redis Cluster hash tag

**Nhiều server:** SignalR backplane, pub/sub, sticky session, scale-out, fan-out

**Đã xem:** read receipt, last-read watermark, high-water mark, monotonic update, optimistic concurrency, Page Visibility API, `document.hasFocus`

- [Redis backplane cho SignalR (Microsoft)](https://learn.microsoft.com/aspnet/core/signalr/redis-backplane)
- [Presence detection với Redis (Svix)](https://www.svix.com/resources/redis/presence-detection/)
- [Presence detection với Redis (OneUptime)](https://oneuptime.com/blog/post/2026-01-21-redis-presence-detection/view)
- [Thiết kế nền tảng presence thời gian thực (DZone)](https://dzone.com/articles/real-time-presence-platform-system-design)
- [Trạng thái trong bộ nhớ khi scale SignalR](https://levelup.gitconnected.com/scaling-out-signalr-in-memory-state-behind-a-load-balancer-926f6d995867)
- [Scale SignalR và sticky session (Heroku)](https://www.heroku.com/blog/scaling-real-time-signalr-applications-on-heroku/)
