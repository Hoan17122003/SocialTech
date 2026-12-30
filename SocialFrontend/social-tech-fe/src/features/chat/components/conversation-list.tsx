'use client';

import { useEffect, useRef, useState } from 'react';
import { cn } from '@/common/utils/cn';
import { formatChatListTime } from '@/common/utils/format-date';
import { chatApi, getChatError } from '@/features/chat/chat-api';
import { ChatAvatar } from '@/features/chat/components/chat-avatar';
import { ChatIcon } from '@/features/chat/components/chat-icon';
import type { ChatCandidate, Conversation } from '@/features/chat/contracts';
import { CONVERSATION_KIND } from '@/features/chat/contracts';
import { useChat } from '@/providers/chat-provider';
import { useDebouncedValue } from '@/shared/hooks/use-debounced-value';

const FILTERS = [
    { label: 'Tất cả', kind: null },
    { label: 'Cá nhân', kind: CONVERSATION_KIND.direct },
    { label: 'Nhóm', kind: CONVERSATION_KIND.group },
    { label: 'Cộng đồng', kind: CONVERSATION_KIND.community },
];

/** Loads people the user can message. The result is tagged with its query so stale answers are not shown. */
export function useCandidates(query: string) {
    const debounced = useDebouncedValue(query.trim(), 250);
    const [result, setResult] = useState<{ query: string; people: ChatCandidate[]; error?: string } | null>(null);

    useEffect(() => {
        if (!debounced) return;
        let isCurrent = true;
        chatApi.searchCandidates(debounced).then(
            (people) => isCurrent && setResult({ query: debounced, people }),
            (error) => isCurrent && setResult({ query: debounced, people: [], error: getChatError(error) }),
        );
        return () => {
            isCurrent = false;
        };
    }, [debounced]);

    return result?.query === query.trim() ? result : null;
}

type ConversationListProps = { selectedKey?: string | null; onOpened?: () => void; className?: string };

/** Search box, filters and inbox. Shared by the /chat page and the header popover. */
export function ConversationList({ selectedKey, onOpened, className }: ConversationListProps) {
    const { inbox, isInboxLoaded, hasMoreInbox, loadMoreInbox, currentUserId, openChat, openDirect } = useChat();
    const [query, setQuery] = useState('');
    const [kind, setKind] = useState<number | null>(null);
    const [error, setError] = useState<string | null>(null);
    const candidates = useCandidates(query);

    const text = query.trim().toLocaleLowerCase('vi');
    const conversations = inbox.filter(
        (x) => (kind === null || x.kind === kind) && (x.title ?? '').toLocaleLowerCase('vi').includes(text),
    );
    const listed = new Set(conversations.map((x) => x.publicTargetUserID));
    const people = candidates?.people.filter((x) => !listed.has(x.publicId)) ?? [];

    async function openPerson(publicId: string) {
        setError(null);
        try {
            await openDirect(publicId);
            onOpened?.();
        } catch (reason) {
            setError(getChatError(reason));
        }
    }

    return (
        <div className={cn('flex min-h-0 flex-col gap-3', className)}>
            <input
                type="search"
                value={query}
                onChange={(event) => setQuery(event.target.value)}
                placeholder="Tìm bạn bè hoặc cuộc trò chuyện"
                aria-label="Tìm bạn bè hoặc cuộc trò chuyện"
                className="w-full rounded-full border border-[var(--line)] bg-[var(--surface)] px-4 py-2.5 text-sm outline-none placeholder:text-[var(--muted)] focus:border-[var(--accent)]"
            />
            <div className="flex flex-wrap gap-1.5">
                {FILTERS.map((filter) => (
                    <button
                        key={filter.label}
                        type="button"
                        aria-pressed={kind === filter.kind}
                        onClick={() => setKind(filter.kind)}
                        className={cn(
                            'cursor-pointer rounded-full px-3 py-1 text-xs font-semibold transition',
                            kind === filter.kind
                                ? 'bg-[var(--accent)] text-white'
                                : 'bg-[var(--bg-hover)] text-[var(--muted)] hover:text-[var(--foreground)]',
                        )}
                    >
                        {filter.label}
                    </button>
                ))}
            </div>
            {error && (
                <p role="alert" className="px-2 text-xs text-[var(--danger)]">
                    {error}
                </p>
            )}

            <div className="min-h-0 flex-1 space-y-1 overflow-y-auto">
                {conversations.map((conversation) => (
                    <ConversationRow
                        key={conversation.conversationKey}
                        conversation={conversation}
                        isMine={String(conversation.lastMessageSenderUserId) === currentUserId}
                        isSelected={conversation.conversationKey === selectedKey}
                        onClick={() => {
                            openChat(conversation.conversationKey);
                            onOpened?.();
                        }}
                    />
                ))}

                {hasMoreInbox && (
                    // Remounting per page makes the observer fire again when a filter leaves the list short.
                    <LoadMore key={inbox.length} onLoad={loadMoreInbox} />
                )}

                {text && people.length > 0 && (
                    <p className="px-2 pt-3 text-xs font-semibold text-[var(--muted)]">Bắt đầu trò chuyện mới</p>
                )}
                {text &&
                    people.map((person) => (
                        <button
                            key={person.publicId}
                            type="button"
                            onClick={() => void openPerson(person.publicId)}
                            className="flex w-full cursor-pointer items-center gap-3 rounded-2xl p-2.5 text-left hover:bg-[var(--bg-hover)]"
                        >
                            <ChatAvatar name={person.displayName} src={person.avatar} />
                            <span className="truncate text-sm font-semibold">{person.displayName}</span>
                        </button>
                    ))}

                {conversations.length === 0 && !hasMoreInbox && (!text || (candidates && people.length === 0)) && (
                    <p className="px-4 py-10 text-center text-sm text-[var(--muted)]">
                        {!isInboxLoaded
                            ? 'Đang tải...'
                            : candidates?.error && text
                              ? candidates.error
                              : text
                                ? 'Không tìm thấy. Bạn chỉ nhắn được cho người theo dõi lẫn nhau.'
                                : 'Chưa có cuộc trò chuyện. Hãy tìm một người bạn để bắt đầu.'}
                    </p>
                )}
            </div>
        </div>
    );
}

/** Loads the next page when it scrolls into view. After an error it waits for a click instead of looping. */
function LoadMore({ onLoad }: { onLoad: () => Promise<void> }) {
    const ref = useRef<HTMLButtonElement>(null);
    const [status, setStatus] = useState<'idle' | 'loading' | 'failed'>('idle');

    function load() {
        setStatus('loading');
        onLoad().then(
            () => setStatus('idle'),
            () => setStatus('failed'),
        );
    }

    useEffect(() => {
        const button = ref.current;
        if (!button || status !== 'idle') return;
        const observer = new IntersectionObserver(([entry]) => entry.isIntersecting && load());
        observer.observe(button);
        return () => observer.disconnect();
    });

    return (
        <button
            ref={ref}
            type="button"
            disabled={status === 'loading'}
            onClick={load}
            className="w-full cursor-pointer p-3 text-center text-xs font-semibold text-[var(--muted)] hover:text-[var(--foreground)]"
        >
            {status === 'loading' ? 'Đang tải...' : status === 'failed' ? 'Không tải được. Thử lại' : 'Xem thêm'}
        </button>
    );
}

type ConversationRowProps = { conversation: Conversation; isMine: boolean; isSelected: boolean; onClick: () => void };

function ConversationRow({ conversation, isMine, isSelected, onClick }: ConversationRowProps) {
    const title = conversation.title || 'Cuộc trò chuyện';
    const unread = conversation.unreadCount;
    return (
        <button
            type="button"
            aria-current={isSelected}
            onClick={onClick}
            className={cn(
                'flex w-full cursor-pointer items-center gap-3 rounded-2xl p-2.5 text-left transition',
                isSelected ? 'bg-[var(--accent)]/10' : 'hover:bg-[var(--bg-hover)]',
            )}
        >
            <ChatAvatar name={title} src={conversation.avatarUrl} isOnline={conversation.isOnline} />
            <span className="min-w-0 flex-1">
                <span className="flex items-baseline justify-between gap-2">
                    <span className="truncate text-sm font-semibold">{title}</span>
                    {conversation.isMuted && (
                        <span role="img" aria-label="Đã tắt thông báo" className="mr-auto self-center">
                            <ChatIcon name="bellOff" className="h-3.5 w-3.5 text-[var(--muted)]" />
                        </span>
                    )}
                    <span className="shrink-0 text-[11px] text-[var(--muted)]">
                        {formatChatListTime(conversation.lastMessageAtUtc)}
                    </span>
                </span>
                <span className="mt-0.5 flex items-center justify-between gap-2">
                    <span
                        className={cn(
                            'truncate text-xs',
                            unread ? 'font-semibold text-[var(--foreground)]' : 'text-[var(--muted)]',
                        )}
                    >
                        {conversation.lastMessagePreview
                            ? `${isMine ? 'Bạn: ' : ''}${conversation.lastMessagePreview}`
                            : 'Chưa có tin nhắn'}
                    </span>
                    {unread > 0 && (
                        <span
                            aria-label={`${unread} tin chưa đọc`}
                            className={cn(
                                'min-w-5 shrink-0 rounded-full px-1.5 py-0.5 text-center text-[11px] font-bold',
                                conversation.isMuted
                                    ? 'bg-[var(--bg-hover)] text-[var(--muted)]'
                                    : 'bg-[var(--accent)] text-white',
                            )}
                        >
                            {unread > 99 ? '99+' : unread}
                        </span>
                    )}
                </span>
            </span>
        </button>
    );
}
