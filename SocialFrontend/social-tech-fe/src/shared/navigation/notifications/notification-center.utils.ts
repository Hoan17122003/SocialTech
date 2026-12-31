import type { NotificationItem, SignalRNotificationPayload } from '@/shared/navigation/notifications/notification-center.types';

function mapNotificationType(value?: string | null): NotificationItem['type'] {
    switch (value?.toLowerCase()) {
        case 'success':
            return 'success';
        case 'warning':
        case 'warn':
        case 'contentrejected':
        case 'moderationdecision':
            return 'warning';
        case 'comment':
        case 'comment-reply':
        case 'articlecomment':
        case 'commentreply':
            return 'comment';
        case 'article':
        case 'news':
        case 'articlepublished':
            return 'article';
        default:
            return 'info';
    }
}

/** About a person or community, not about an article. */
const PEOPLE_TITLES: Record<string, string> = {
    NewFollower: 'Người theo dõi mới',
    FollowRequest: 'Yêu cầu theo dõi',
    FollowAccepted: 'Yêu cầu theo dõi được chấp nhận',
    CommunityRequest: 'Yêu cầu tham gia cộng đồng',
    CommunityAccepted: 'Đã vào cộng đồng',
};

function createNotificationId(value?: string | number) {
    if (value !== undefined && value !== null) {
        return String(value);
    }

    if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
        return crypto.randomUUID();
    }

    return `${Date.now()}-${Math.random()}`;
}

/** Opens the article, at the comment when there is one. Rows from before notifications had a source go to the news list. */
function getSourceHref({ postId, commentId }: SignalRNotificationPayload) {
    if (!postId) return null;
    return `/articles/${postId}${commentId ? `#comment-${commentId}` : ''}`;
}

export function toNotificationItem(payload: SignalRNotificationPayload): NotificationItem {
    const createdAt = payload.createdAtUtc ?? payload.createdAt ?? payload.sentAt ?? payload.timestamp;
    const rawMessage = (
        payload.message ??
        payload.description ??
        payload.content ??
        payload.body ??
        ''
    ).trim();

    if (payload.type && PEOPLE_TITLES[payload.type]) {
        return {
            id: createNotificationId(payload.id),
            title: PEOPLE_TITLES[payload.type],
            description: rawMessage,
            createdAt: createdAt ?? null,
            isRead: Boolean(payload.isRead),
            type: 'info',
            // Requests are answered on the own profile.
            // shortcut: the list, not the community, because notifications do not store its id; add a column when owners have many.
            href: payload.type.startsWith('Community') ? '/communities' : payload.type === 'FollowRequest' || !payload.actorPublicId ? '/profile' : `/profile/${payload.actorPublicId}`,
        };
    }

    if (payload.postId) {
        const type = mapNotificationType(payload.type);
        const title =
            payload.type === 'CommentReply'
                ? 'Phản hồi bình luận'
                : payload.type === 'ContentRejected'
                  ? 'Nội dung không được duyệt'
                  : payload.type === 'ModerationDecision'
                    ? 'Quyết định kiểm duyệt'
                  : type === 'comment'
                    ? 'Bình luận mới'
                    : 'Bài viết mới';
        return {
            id: createNotificationId(payload.id),
            title,
            description: rawMessage,
            createdAt: createdAt ?? null,
            isRead: Boolean(payload.isRead),
            type,
            href: getSourceHref(payload),
        };
    }

    // The rest reads the free text of rows stored before notifications had a type and a source.
    // Check if message is a comment reply notification: "title : ... \n body : <b>Author</b> ..."
    const titleMatch = rawMessage.match(/title\s*:\s*([^"\n\r]+)/i);
    const bodyMatch = rawMessage.match(/body\s*:\s*([\s\S]+)/i);
    if (titleMatch && bodyMatch) {
        const extractedTitle = titleMatch[1].replace(/["']/g, '').trim();
        const extractedBody = bodyMatch[1].replace(/<[^>]*>/g, '').trim();
        return {
            id: createNotificationId(payload.id),
            title: payload.title?.trim() || extractedTitle || 'Phản hồi bình luận',
            description: payload.description?.trim() || extractedBody,
            createdAt: createdAt ?? null,
            isRead: Boolean(payload.isRead),
            type: 'comment',
            href: '/news',
        };
    }

    // Check if message is a comment on article: "... đã bình luận vào bài viết của bạn: ..."
    if (/đã bình luận vào bài viết của bạn|đã bình luận/i.test(rawMessage)) {
        return {
            id: createNotificationId(payload.id),
            title: payload.title?.trim() || 'Bình luận mới',
            description: payload.description?.trim() || rawMessage,
            createdAt: createdAt ?? null,
            isRead: Boolean(payload.isRead),
            type: 'comment',
            href: '/news',
        };
    }

    // Check if message is a new article notification: "... vừa đăng bài viết mới: ..."
    if (/vừa đăng bài viết mới|vua dang bai viet moi|xuất bản bài viết/i.test(rawMessage)) {
        return {
            id: createNotificationId(payload.id),
            title: payload.title?.trim() || 'Bài viết mới',
            description: payload.description?.trim() || rawMessage,
            createdAt: createdAt ?? null,
            isRead: Boolean(payload.isRead),
            type: 'article',
            href: '/news',
        };
    }

    const type = mapNotificationType(payload.type ?? payload.category ?? payload.kind);

    return {
        id: createNotificationId(payload.id),
        title: payload.title?.trim() || (type === 'comment' ? 'Bình luận mới' : type === 'article' ? 'Bài viết mới' : 'Thông báo mới'),
        description: rawMessage,
        createdAt: createdAt ?? null,
        isRead: Boolean(payload.isRead),
        type,
        href: (type === 'article' || type === 'comment' ? '/news' : null),
    };
}
