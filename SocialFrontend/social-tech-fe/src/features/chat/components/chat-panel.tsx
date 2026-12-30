'use client';

import type { ReactNode } from 'react';
import Link from 'next/link';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { cn } from '@/common/utils/cn';
import { formatRelativeTime, getDateTimestamp } from '@/common/utils/format-date';
import { chatApi, getChatError } from '@/features/chat/chat-api';
import { ChatAvatar } from '@/features/chat/components/chat-avatar';
import { ConversationInfoDialog } from '@/features/chat/components/chat-dialogs';
import { IconButton } from '@/features/chat/components/chat-icon';
import { MessageComposer } from '@/features/chat/components/message-composer';
import type { MessageActions } from '@/features/chat/components/message-item';
import { MessageList } from '@/features/chat/components/message-list';
import { MessageSearch } from '@/features/chat/components/message-search';
import type { ChatMessage, Conversation } from '@/features/chat/contracts';
import { CONVERSATION_KIND, MAX_CALL_MEMBERS } from '@/features/chat/contracts';
import { useCall } from '@/providers/call-provider';
import { useChat } from '@/providers/chat-provider';

const HIGHLIGHT_MS = 2500;
const MAX_JUMP_PAGES = 40;

type ChatPanelProps = {
    conversation: Conversation;
    // Controls that depend on where the panel is shown: back, minimize, close.
    leading?: ReactNode;
    trailing?: ReactNode;
    isCompact?: boolean;
};

/** One complete conversation: header, search, history and composer. Used by the page and the floating box. */
export function ChatPanel({ conversation, leading, trailing, isCompact }: ChatPanelProps) {
    const chat = useChat();
    const { active, startCall } = useCall();
    const { currentUserId, loadConversation, loadOlder, markRead, watchConversation } = chat;
    const { sendMessage, retryMessage, discardMessage, notifyTyping } = chat;
    const key = conversation.conversationKey;
    const title = conversation.title || 'Cuộc trò chuyện';
    const messages = chat.messages[key];
    const members = useMemo(() => chat.members[key] ?? [], [chat.members, key]);
    const isCommunity = conversation.kind === CONVERSATION_KIND.community;
    const isDirect = conversation.kind === CONVERSATION_KIND.direct;

    const [isSearchOpen, setIsSearchOpen] = useState(false);
    const [isInfoOpen, setIsInfoOpen] = useState(false);
    const [replyTo, setReplyTo] = useState<ChatMessage | null>(null);
    const [editing, setEditing] = useState<ChatMessage | null>(null);
    const [highlightedId, setHighlightedId] = useState<string | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [isAtBottom, setIsAtBottom] = useState(true);
    const messagesRef = useRef(messages);

    useEffect(() => {
        messagesRef.current = messages;
    }, [messages]);

    const load = useCallback(
        () =>
            loadConversation(key).then(
                () => setError(null),
                (reason) => setError(getChatError(reason)),
            ),
        [key, loadConversation],
    );

    useEffect(() => {
        const stopWatching = watchConversation(key);
        if (!messagesRef.current) void load();
        return stopWatching;
    }, [key, load, watchConversation]);

    // "Seen" means the newest message was on screen while the user was looking: the list is at its end
    // and the window has the focus. A visible window behind another one does not count.
    const hasUnread = conversation.unreadCount > 0;
    const newestAt = messages?.findLast((x) => !x.status)?.sentAtUtc;
    useEffect(() => {
        if (!hasUnread || !isAtBottom || !newestAt) return;
        const markIfLooking = () => {
            if (document.visibilityState === 'visible' && document.hasFocus()) markRead(key, newestAt);
        };
        markIfLooking();
        window.addEventListener('focus', markIfLooking);
        document.addEventListener('visibilitychange', markIfLooking);
        return () => {
            window.removeEventListener('focus', markIfLooking);
            document.removeEventListener('visibilitychange', markIfLooking);
        };
    }, [hasUnread, isAtBottom, key, markRead, newestAt]);

    const jump = useCallback(
        async (target: { messageId: string; sentAtUtc: string }) => {
            const sentAt = getDateTimestamp(target.sentAtUtc);
            let isLoaded = messagesRef.current?.some((x) => x.messageId === target.messageId) ?? false;
            try {
                // shortcut: loads every page down to the match, up to 2,000 messages; load a window around it if needed.
                for (let page = 0; !isLoaded && page < MAX_JUMP_PAGES; page++) {
                    const older = await loadOlder(key);
                    isLoaded = older.some((x) => x.messageId === target.messageId);
                    if (older.length < 2 || getDateTimestamp(older[0].sentAtUtc) < sentAt) break;
                }
            } catch (reason) {
                setError(getChatError(reason));
                return;
            }
            if (!isLoaded) {
                setError('Tin nhắn này quá cũ để mở từ đây.');
                return;
            }
            setError(null);
            // Clearing first makes a second jump to the same message scroll again.
            setHighlightedId(null);
            requestAnimationFrame(() => setHighlightedId(target.messageId));
            setTimeout(
                () => setHighlightedId((current) => (current === target.messageId ? null : current)),
                HIGHLIGHT_MS,
            );
        },
        [key, loadOlder],
    );

    const actions = useMemo<MessageActions>(() => {
        // The hub event updates the list for everyone, including this user, so results are not applied here.
        const run = (request: Promise<unknown>) =>
            void request.then(
                () => setError(null),
                (reason) => setError(getChatError(reason)),
            );
        return {
            reply: (message) => {
                setEditing(null);
                setReplyTo(message);
            },
            edit: (message) => {
                setReplyTo(null);
                setEditing(message);
            },
            remove: (message) => {
                if (window.confirm('Xóa tin nhắn này với mọi người?')) run(chatApi.deleteMessage(message));
            },
            react: (message, emoji) => run(chatApi.setReaction(message, emoji)),
            retry: retryMessage,
            discard: discardMessage,
            jump: (target) => void jump(target),
        };
    }, [discardMessage, jump, retryMessage]);

    const typingNames = Object.values(chat.typing[key] ?? {}).map((x) => x.name);
    const lastMessage = messages?.at(-1);
    let footer: string | null = null;
    if (typingNames.length > 0) {
        footer = `${typingNames.slice(0, 3).join(', ')} đang nhập...`;
    } else if (lastMessage?.senderId === currentUserId && !lastMessage?.status) {
        const seenBy = members.filter(
            (x) =>
                String(x.userId) !== currentUserId &&
                getDateTimestamp(x.lastReadAtUtc) >= getDateTimestamp(lastMessage?.sentAtUtc),
        );
        if (seenBy.length === 0) {
            // Communities have no member list here, so nobody's reading is known.
            footer = isCommunity ? null : '✓ Đã gửi';
        } else {
            const names = seenBy.slice(0, 3).map((x) => x.nickName || x.displayName);
            const rest = seenBy.length > 3 ? ` và ${seenBy.length - 3} người khác` : '';
            footer = isDirect
                ? '✓✓ Đã xem'
                : `✓✓ ${names.join(', ')}${rest} đã xem`;
        }
    }

    // The narrow floating box has three more buttons and still has to show the name.
    const buttonClass = isCompact ? 'h-7 w-7' : '';
    const iconClass = isCompact ? 'h-4 w-4' : 'h-4.5 w-4.5';
    const isTooLargeToCall = conversation.memberCount > MAX_CALL_MEMBERS;
    const isCallDisabled = isTooLargeToCall || conversation.isBlocked || active !== null;
    const callLabel = (name: string) =>
        isTooLargeToCall ? `Chỉ gọi được trong nhóm tối đa ${MAX_CALL_MEMBERS} người` : name;

    return (
        <section
            aria-label={`Trò chuyện với ${title}`}
            // Focusable, so Ctrl+F works after clicking anywhere in the panel and not only in the text box.
            tabIndex={-1}
            onKeyDown={(event) => {
                if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'f') {
                    event.preventDefault();
                    setIsSearchOpen(true);
                }
            }}
            className="flex h-full min-h-0 flex-col outline-none"
        >
            <header
                className={cn('flex items-center border-b border-[var(--line)] px-2 py-2', !isCompact && 'gap-1')}
            >
                {leading}
                <ChatAvatar
                    name={title}
                    src={conversation.avatarUrl}
                    isOnline={conversation.isOnline}
                    className="mx-1.5 h-9 w-9"
                />
                <div className="min-w-0 flex-1">
                    <h2 className="truncate text-sm font-bold">
                        {conversation.publicTargetUserID ? (
                            <Link href={`/profile/${conversation.publicTargetUserID}`} className="hover:underline">
                                {title}
                            </Link>
                        ) : (
                            title
                        )}
                    </h2>
                    <p className="truncate text-xs text-[var(--muted)]">
                        {!chat.isConnected
                            ? 'Đang kết nối lại...'
                            : isDirect
                              ? conversation.isOnline
                                  ? 'Đang hoạt động'
                                  : conversation.lastSeenAtUtc
                                    ? `Hoạt động ${formatRelativeTime(conversation.lastSeenAtUtc).toLowerCase()}`
                                    : 'Ngoại tuyến'
                              : `${isCommunity ? 'Cộng đồng' : 'Nhóm'} · ${conversation.memberCount} thành viên`}
                    </p>
                </div>
                {!isCommunity && (
                    <>
                        <IconButton
                            icon="phone"
                            label={callLabel('Gọi thoại')}
                            disabled={isCallDisabled}
                            onClick={() => void startCall(key, title, false)}
                            className={buttonClass}
                            iconClassName={iconClass}
                        />
                        <IconButton
                            icon="video"
                            label={callLabel('Gọi video')}
                            disabled={isCallDisabled}
                            onClick={() => void startCall(key, title, true)}
                            className={buttonClass}
                            iconClassName={iconClass}
                        />
                    </>
                )}
                <IconButton
                    icon="search"
                    label="Tìm tin nhắn (Ctrl+F)"
                    onClick={() => setIsSearchOpen(!isSearchOpen)}
                    className={buttonClass}
                    iconClassName={iconClass}
                />
                <IconButton
                    icon="info"
                    label="Thông tin"
                    onClick={() => setIsInfoOpen(true)}
                    className={buttonClass}
                    iconClassName={iconClass}
                />
                {trailing}
            </header>

            {isSearchOpen && (
                <MessageSearch
                    conversationKey={key}
                    onJump={(target) => void jump(target)}
                    onClose={() => setIsSearchOpen(false)}
                />
            )}
            {error && (
                <p role="alert" className="flex items-center gap-2 bg-[var(--danger)]/10 px-4 py-2 text-xs">
                    <span className="flex-1">{error}</span>
                    {!messages && (
                        <button
                            type="button"
                            className="cursor-pointer font-semibold underline"
                            onClick={() => void load()}
                        >
                            Thử lại
                        </button>
                    )}
                    <IconButton
                        icon="close"
                        label="Ẩn lỗi"
                        onClick={() => setError(null)}
                        className="h-6 w-6"
                        iconClassName="h-3.5 w-3.5"
                    />
                </p>
            )}

            {messages ? (
                <MessageList
                    messages={messages}
                    currentUserId={currentUserId}
                    highlightedId={highlightedId}
                    showSender={!isDirect}
                    hasOlder={chat.hasOlder[key] ?? false}
                    footer={footer}
                    actions={actions}
                    onAtBottomChange={setIsAtBottom}
                    onLoadOlder={() => loadOlder(key).catch((reason) => setError(getChatError(reason)))}
                />
            ) : (
                <div className="flex-1 animate-pulse p-6 text-center text-sm text-[var(--muted)]">
                    {!error && 'Đang tải tin nhắn...'}
                </div>
            )}

            {conversation.isBlocked && (
                <p className="border-t border-[var(--line)] px-4 py-4 text-center text-sm text-[var(--muted)]">
                    Bạn đã chặn người này. Bỏ chặn trong phần Thông tin để nhắn tin và gọi.
                </p>
            )}
            {messages && !conversation.isBlocked && (
                <MessageComposer
                    key={editing?.messageId ?? 'new'}
                    draftKey={`${currentUserId}:${key}`}
                    replyTo={replyTo}
                    editing={editing}
                    onCancel={() => {
                        setReplyTo(null);
                        setEditing(null);
                    }}
                    onSend={(draft) => {
                        sendMessage(key, draft);
                        setReplyTo(null);
                    }}
                    onSaveEdit={async (message, content) => {
                        await chatApi.editMessage(message, content);
                        setEditing(null);
                    }}
                    // Communities have no typing indicator, so do not spend a call on it.
                    onTyping={() => {
                        if (!isCommunity) notifyTyping(key);
                    }}
                />
            )}
            {isInfoOpen && (
                <ConversationInfoDialog
                    conversation={conversation}
                    members={members}
                    onClose={() => setIsInfoOpen(false)}
                />
            )}
        </section>
    );
}
