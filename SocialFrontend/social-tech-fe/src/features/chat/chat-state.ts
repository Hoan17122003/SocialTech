import { getDateTimestamp } from '@/common/utils/format-date';
import type { ChatMessage, Conversation } from '@/features/chat/contracts';

/** Unconfirmed messages stay last: this device's clock may differ from the server's. */
function sortKey(message: ChatMessage) {
    return message.status ? Number.MAX_SAFE_INTEGER : getDateTimestamp(message.sentAtUtc);
}

function sortMessages(messages: ChatMessage[]) {
    return messages.sort((left, right) => sortKey(left) - sortKey(right));
}

/**
 * Adds a stored message, replacing the temporary copy with the same client id.
 * The hub event and the send result both report it, so the second report changes nothing.
 */
export function addMessage(messages: ChatMessage[], incoming: ChatMessage) {
    if (messages.some((x) => x.messageId === incoming.messageId)) return messages;
    const others = incoming.clientMessageId
        ? messages.filter((x) => !(x.status && x.clientMessageId === incoming.clientMessageId))
        : messages;
    return sortMessages([...others, incoming]);
}

/** Applies an edit or removal, including the previews quoting that message. Reactions have their own event. */
export function applyChange(messages: ChatMessage[], changed: ChatMessage) {
    return messages.map((message) => {
        if (message.messageId === changed.messageId) {
            return { ...changed, reactions: changed.isDeleted ? [] : message.reactions };
        }
        if (message.replyTo?.messageId === changed.messageId) {
            const preview = changed.isDeleted ? 'Tin nhắn đã bị xóa' : changed.content || message.replyTo.preview;
            return { ...message, replyTo: { ...message.replyTo, preview } };
        }
        return message;
    });
}

export function applyReaction(messages: ChatMessage[], messageId: string, userId: string, emoji: string | null) {
    return messages.map((message) => {
        if (message.messageId !== messageId) return message;
        const others = message.reactions.filter((x) => x.userId !== userId);
        return { ...message, reactions: emoji ? [...others, { userId, emoji }] : others };
    });
}

/**
 * Uses a freshly loaded newest page. Older loaded pages are dropped because messages may be missing
 * between them and this page after a disconnect; unsent and just-arrived messages are kept.
 */
export function replaceWithLatest(current: ChatMessage[], page: ChatMessage[]) {
    const newest = getDateTimestamp(page.at(-1)?.sentAtUtc);
    return current
        .filter((x) => x.status || getDateTimestamp(x.sentAtUtc) > newest)
        .reduce(addMessage, sortMessages([...page]));
}

export function prependOlder(current: ChatMessage[], page: ChatMessage[]) {
    const known = new Set(current.map((x) => x.messageId));
    return sortMessages([...page.filter((x) => !known.has(x.messageId)), ...current]);
}

function preview(message: ChatMessage) {
    if (message.isDeleted) return 'Tin nhắn đã bị xóa';
    return message.content || '[Hình ảnh]';
}

/** Adds a loaded page; its rows replace copies that were loaded on their own and sat out of order. */
export function appendConversations(inbox: Conversation[], page: Conversation[]) {
    const incoming = new Set(page.map((x) => x.conversationKey));
    return [...inbox.filter((x) => !incoming.has(x.conversationKey)), ...page];
}

/** Moves the conversation to the top and counts the message as unread unless the user wrote it. */
export function bumpInbox(inbox: Conversation[], message: ChatMessage, currentUserId: string | null) {
    const conversation = inbox.find((x) => x.conversationKey === message.conversationKey);
    if (!conversation) return inbox;
    const isMine = message.senderId === currentUserId;
    return [
        {
            ...conversation,
            lastMessagePreview: preview(message),
            lastMessageAtUtc: message.sentAtUtc,
            lastMessageSenderUserId: Number(message.senderId),
            unreadCount: isMine ? conversation.unreadCount : conversation.unreadCount + 1,
        },
        ...inbox.filter((x) => x !== conversation),
    ];
}

/** Another tab or device of this user has read the conversation up to the given time. */
export function applyOwnRead(inbox: Conversation[], conversationKey: string, readAtUtc: string) {
    return inbox.map((x) =>
        x.conversationKey === conversationKey && getDateTimestamp(x.lastMessageAtUtc) <= getDateTimestamp(readAtUtc)
            ? { ...x, unreadCount: 0 }
            : x,
    );
}

/** Refreshes the preview only when the changed message is the newest one. */
export function updateInboxPreview(inbox: Conversation[], message: ChatMessage) {
    return inbox.map((x) =>
        x.conversationKey === message.conversationKey &&
        getDateTimestamp(x.lastMessageAtUtc) === getDateTimestamp(message.sentAtUtc)
            ? { ...x, lastMessagePreview: preview(message) }
            : x,
    );
}
