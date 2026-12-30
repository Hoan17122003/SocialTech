'use client';

import { Fragment, useLayoutEffect, useRef, useState } from 'react';
import { getDateTimestamp } from '@/common/utils/format-date';
import { IconButton } from '@/features/chat/components/chat-icon';
import type { MessageActions } from '@/features/chat/components/message-item';
import { MessageItem } from '@/features/chat/components/message-item';
import type { ChatMessage } from '@/features/chat/contracts';
import { MESSAGE_KIND } from '@/features/chat/contracts';

const GROUP_GAP_MS = 5 * 60 * 1000;
const NEAR_EDGE_PX = 120;
const dayFormat = new Intl.DateTimeFormat('vi-VN', { weekday: 'long', day: '2-digit', month: '2-digit', year: 'numeric' });

function dayOf(message: ChatMessage) {
    return new Date(message.sentAtUtc).toDateString();
}

type MessageListProps = {
    messages: ChatMessage[];
    currentUserId: string | null;
    highlightedId: string | null;
    showSender: boolean;
    hasOlder: boolean;
    footer: string | null;
    actions: MessageActions;
    onLoadOlder: () => Promise<unknown>;
    onAtBottomChange: (isAtBottom: boolean) => void;
};

/** Scrollable history: follows new messages at the bottom and keeps its place when older ones load. */
// shortcut: renders every loaded message; add list virtualization if people load thousands in one sitting.
export function MessageList({
    messages,
    currentUserId,
    highlightedId,
    showSender,
    hasOlder,
    footer,
    actions,
    onLoadOlder,
    onAtBottomChange,
}: MessageListProps) {
    const listRef = useRef<HTMLDivElement>(null);
    const positionRef = useRef({ firstId: '', lastId: '', height: 0, isAtBottom: true });
    const isLoadingRef = useRef(false);
    const [isAtBottom, setIsAtBottom] = useState(true);

    useLayoutEffect(() => {
        const list = listRef.current;
        if (!list) return;
        const previous = positionRef.current;
        const firstId = messages[0]?.messageId ?? '';
        const last = messages.at(-1);
        const lastId = last?.messageId ?? '';

        if (previous.firstId && firstId !== previous.firstId && lastId === previous.lastId) {
            // Older messages were added above: shift by their height so the reader's view does not move.
            list.scrollTop += list.scrollHeight - previous.height;
        } else if (previous.isAtBottom || (lastId !== previous.lastId && last?.status)) {
            list.scrollTop = list.scrollHeight;
        }
        positionRef.current = { ...previous, firstId, lastId, height: list.scrollHeight };
    }, [messages, footer]);

    useLayoutEffect(() => {
        if (!highlightedId) return;
        listRef.current
            ?.querySelector(`[data-message-id="${CSS.escape(highlightedId)}"]`)
            ?.scrollIntoView({ block: 'center' });
    }, [highlightedId]);

    async function handleScroll() {
        const list = listRef.current;
        if (!list) return;
        const atBottom = list.scrollHeight - list.scrollTop - list.clientHeight < NEAR_EDGE_PX;
        positionRef.current.isAtBottom = atBottom;
        setIsAtBottom(atBottom);
        onAtBottomChange(atBottom);

        if (list.scrollTop > NEAR_EDGE_PX || !hasOlder || isLoadingRef.current) return;
        isLoadingRef.current = true;
        try {
            await onLoadOlder();
        } finally {
            isLoadingRef.current = false;
        }
    }

    return (
        <div className="relative min-h-0 flex-1">
            <div
                ref={listRef}
                onScroll={() => void handleScroll()}
                role="log"
                aria-label="Tin nhắn"
                // The browser's own anchoring would fight the manual shift above.
                className="h-full overflow-y-auto px-3 pb-3 pt-10 [overflow-anchor:none]"
            >
                {hasOlder && <p className="pb-2 text-center text-xs text-[var(--muted)]">Đang tải tin cũ hơn...</p>}
                {messages.length === 0 && (
                    <p className="py-16 text-center text-sm text-[var(--muted)]">Hãy gửi lời chào đầu tiên 👋</p>
                )}
                {messages.map((message, index) => {
                    const previous = messages[index - 1];
                    const isNewDay = !previous || dayOf(previous) !== dayOf(message);
                    const isFirstOfGroup =
                        isNewDay ||
                        previous.senderId !== message.senderId ||
                        previous.kind === MESSAGE_KIND.call ||
                        getDateTimestamp(message.sentAtUtc) - getDateTimestamp(previous.sentAtUtc) > GROUP_GAP_MS;
                    return (
                        // The client id keeps the row mounted when the stored message replaces the temporary one.
                        <Fragment key={message.clientMessageId ?? message.messageId}>
                            {isNewDay && (
                                <p className="my-4 text-center text-xs font-semibold text-[var(--muted)]">
                                    {dayFormat.format(new Date(message.sentAtUtc))}
                                </p>
                            )}
                            <MessageItem
                                message={message}
                                currentUserId={currentUserId}
                                isFirstOfGroup={isFirstOfGroup}
                                isHighlighted={message.messageId === highlightedId}
                                showSender={showSender}
                                actions={actions}
                            />
                        </Fragment>
                    );
                })}
                {/* Always present so screen readers announce typing and seen changes. */}
                <p aria-live="polite" className="min-h-5 px-2 pt-1 text-right text-xs text-[var(--muted)]">
                    {footer}
                </p>
            </div>
            {!isAtBottom && (
                <IconButton
                    icon="down"
                    label="Xuống tin mới nhất"
                    onClick={() => listRef.current?.scrollTo({ top: listRef.current.scrollHeight, behavior: 'smooth' })}
                    className="absolute bottom-3 left-1/2 -translate-x-1/2 border border-[var(--line)] bg-[var(--background-soft)] shadow-lg"
                />
            )}
        </div>
    );
}
