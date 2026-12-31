'use client';

import { useEffect, useState } from 'react';
import { cn } from '@/common/utils/cn';
import { formatDateTime } from '@/common/utils/format-date';
import { chatApi, getChatError } from '@/features/chat/chat-api';
import { IconButton } from '@/features/chat/components/chat-icon';
import type { ChatSearchResult } from '@/features/chat/contracts';
import { useDebouncedValue } from '@/shared/hooks/use-debounced-value';

type MessageSearchProps = {
    conversationKey: string;
    onJump: (target: { messageId: string; sentAtUtc: string }) => void;
    onClose: () => void;
};

/** The server wraps matched words in U+E000 and U+E001, which cannot appear as HTML in a message. */
function Snippet({ text }: { text: string }) {
    return text.split(/\uE000|\uE001/).map((part, index) =>
        index % 2 ? (
            <mark key={index} className="rounded bg-[var(--warning)]/40 text-inherit">
                {part}
            </mark>
        ) : (
            part
        ),
    );
}

/** Search field with match counts. Enter goes to the next match, Shift+Enter to the previous one. */
export function MessageSearch({ conversationKey, onJump, onClose }: MessageSearchProps) {
    const [query, setQuery] = useState('');
    const debounced = useDebouncedValue(query.trim(), 200);
    const [answer, setAnswer] = useState<{ query: string; result?: ChatSearchResult; error?: string } | null>(null);
    const [index, setIndex] = useState(-1);

    useEffect(() => {
        if (!debounced) return;
        const abort = new AbortController();
        chatApi.search(conversationKey, debounced, abort.signal).then(
            (result) => {
                if (abort.signal.aborted) return;
                setAnswer({ query: debounced, result });
                setIndex(-1);
            },
            (error) => {
                if (!abort.signal.aborted) setAnswer({ query: debounced, error: getChatError(error) });
            },
        );
        return () => abort.abort();
    }, [conversationKey, debounced]);

    const text = query.trim();
    const current = answer?.query === text ? answer : null;
    const items = current?.result?.items ?? [];

    function go(step: number) {
        if (items.length === 0) return;
        const next = index < 0 ? (step > 0 ? 0 : items.length - 1) : (index + step + items.length) % items.length;
        setIndex(next);
        onJump(items[next]);
    }

    let summary = 'Không phân biệt hoa thường và dấu, chấp nhận gõ sai nhẹ.';
    if (text && !current) summary = 'Đang tìm...';
    else if (current?.error) summary = current.error;
    else if (current?.result) {
        const { totalMessages, totalWords } = current.result;
        // Words are counted in the returned messages only, so more pages mean "at least".
        const more = totalMessages > items.length ? '+' : '';
        summary = totalMessages ? `${totalMessages} tin nhắn · ${totalWords}${more} từ khớp` : 'Không có kết quả.';
        if (index >= 0) summary += ` · đang xem ${index + 1}/${items.length}`;
    }

    return (
        <div role="search" className="border-b border-[var(--line)] bg-[var(--background-soft)] p-2">
            <div className="flex items-center gap-1">
                <input
                    autoFocus
                    type="text"
                    value={query}
                    maxLength={100}
                    onChange={(event) => setQuery(event.target.value)}
                    onKeyDown={(event) => {
                        if (event.nativeEvent.isComposing) return;
                        if (event.key === 'Enter') go(event.shiftKey ? -1 : 1);
                        if (event.key === 'Escape') onClose();
                    }}
                    placeholder="Tìm trong cuộc trò chuyện"
                    aria-label="Tìm trong cuộc trò chuyện"
                    className="min-w-0 flex-1 rounded-full border border-[var(--line)] bg-[var(--surface)] px-3.5 py-1.5 text-sm outline-none focus:border-[var(--accent)]"
                />
                <IconButton icon="up" label="Kết quả trước" onClick={() => go(-1)} disabled={!items.length} />
                <IconButton icon="down" label="Kết quả sau" onClick={() => go(1)} disabled={!items.length} />
                <IconButton icon="close" label="Đóng tìm kiếm" onClick={onClose} />
            </div>
            <p aria-live="polite" className="px-3 py-1 text-xs text-[var(--muted)]">
                {summary}
            </p>
            {items.length > 0 && (
                <ul className="max-h-40 overflow-y-auto">
                    {items.map((item, itemIndex) => (
                        <li key={item.messageId}>
                            <button
                                type="button"
                                onClick={() => {
                                    setIndex(itemIndex);
                                    onJump(item);
                                }}
                                className={cn(
                                    'w-full cursor-pointer rounded-xl px-3 py-1.5 text-left text-xs hover:bg-[var(--bg-hover)]',
                                    itemIndex === index && 'bg-[var(--accent)]/10',
                                )}
                            >
                                <span className="flex justify-between gap-2 text-[var(--muted)]">
                                    <span className="truncate font-semibold">{item.senderName}</span>
                                    <span className="shrink-0">{formatDateTime(item.sentAtUtc)}</span>
                                </span>
                                <span className="line-clamp-2 [overflow-wrap:anywhere]">
                                    <Snippet text={item.snippet} />
                                </span>
                            </button>
                        </li>
                    ))}
                </ul>
            )}
        </div>
    );
}
