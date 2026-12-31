'use client';

import Image from 'next/image';
import Link from 'next/link';
import { memo } from 'react';
import { cn } from '@/common/utils/cn';
import { formatChatMessageTime, formatDateTime } from '@/common/utils/format-date';
import { ChatAvatar } from '@/features/chat/components/chat-avatar';
import { ChatIcon, IconButton } from '@/features/chat/components/chat-icon';
import type { ChatMessage } from '@/features/chat/contracts';
import { MESSAGE_KIND, REACTIONS } from '@/features/chat/contracts';

export type MessageActions = {
    reply: (message: ChatMessage) => void;
    edit: (message: ChatMessage) => void;
    remove: (message: ChatMessage) => void;
    react: (message: ChatMessage, emoji: string | null) => void;
    retry: (clientMessageId: string) => void;
    discard: (message: ChatMessage) => void;
    jump: (target: { messageId: string; sentAtUtc: string }) => void;
};

type MessageItemProps = {
    message: ChatMessage;
    currentUserId: string | null;
    isFirstOfGroup: boolean;
    isHighlighted: boolean;
    showSender: boolean;
    actions: MessageActions;
};

/** Makes http(s) links clickable. Text is rendered by React, so message content can never become HTML. */
function MessageText({ content }: { content: string }) {
    return content.split(/(https?:\/\/[^\s<>"]+)/g).map((part, index) =>
        index % 2 ? (
            <a key={index} href={part} target="_blank" rel="noopener noreferrer" className="break-all underline">
                {part}
            </a>
        ) : (
            part
        ),
    );
}

/** One message row. Memoized because typing and presence events re-render the list often. */
export const MessageItem = memo(function MessageItem({
    message,
    currentUserId,
    isFirstOfGroup,
    isHighlighted,
    showSender,
    actions,
}: MessageItemProps) {
    if (message.kind === MESSAGE_KIND.call) {
        return (
            <div className="my-3 flex justify-center" data-message-id={message.messageId}>
                <span className="flex items-center gap-2 rounded-full border border-[var(--line)] bg-[var(--surface)] px-4 py-1.5 text-xs text-[var(--muted)]">
                    <ChatIcon name="phone" className="h-3.5 w-3.5" />
                    {message.content} · {formatChatMessageTime(message.sentAtUtc)}
                </span>
            </div>
        );
    }

    const isMine = message.senderId === currentUserId;
    const canAct = !message.status && !message.isDeleted;
    const myReaction = message.reactions.find((x) => x.userId === currentUserId)?.emoji;
    const reactionCounts = REACTIONS.map((emoji) => ({
        emoji,
        count: message.reactions.filter((x) => x.emoji === emoji).length,
    })).filter((x) => x.count > 0);
    const senderName = message.senderNickName || message.senderName;

    return (
        <div
            data-message-id={message.messageId}
            className={cn(
                'group flex gap-2 rounded-xl px-1 transition-colors duration-700',
                isMine && 'flex-row-reverse',
                isFirstOfGroup ? 'mt-3' : 'mt-0.5',
                isHighlighted && 'bg-[var(--accent)]/20',
            )}
        >
            {!isMine && (
                <span className="w-8 shrink-0">
                    {isFirstOfGroup && (
                        <Link
                            href={`/profile/${message.senderPublicId}`}
                            aria-label={`Trang cá nhân của ${senderName}`}
                        >
                            <ChatAvatar name={senderName} src={message.senderAvatarUrl} className="h-8 w-8 text-xs" />
                        </Link>
                    )}
                </span>
            )}

            <div className={cn('flex min-w-0 max-w-[78%] flex-col', isMine ? 'items-end' : 'items-start')}>
                {showSender && isFirstOfGroup && !isMine && (
                    <span className="mb-0.5 px-2 text-xs font-semibold text-[var(--muted)]">{senderName}</span>
                )}
                {message.replyTo && (
                    <button
                        type="button"
                        onClick={() => message.replyTo && actions.jump(message.replyTo)}
                        className="mb-0.5 max-w-full cursor-pointer rounded-xl border-l-4 border-[var(--accent)] bg-[var(--bg-hover)] px-3 py-1.5 text-left text-xs text-[var(--muted)]"
                    >
                        <span className="block font-semibold">{message.replyTo.senderName}</span>
                        <span className="block truncate">{message.replyTo.preview}</span>
                    </button>
                )}

                <div
                    // Focusable so touch and keyboard users can reveal the actions without hovering.
                    tabIndex={canAct ? 0 : undefined}
                    title={formatDateTime(message.sentAtUtc)}
                    className={cn('relative max-w-full outline-none', message.status === 'sending' && 'opacity-60')}
                >
                    {message.attachments.length > 0 && (
                        <div className={cn('flex flex-wrap gap-1', isMine && 'justify-end')}>
                            {message.attachments.map((image) =>
                                image.url ? (
                                    <a
                                        key={image.key}
                                        href={image.url}
                                        target="_blank"
                                        rel="noopener noreferrer"
                                        // Fixed size: a loading image must not push the scroll position around.
                                        className="relative block h-40 w-40 overflow-hidden rounded-2xl border border-[var(--line)] bg-[var(--bg-hover)]"
                                    >
                                        <Image
                                            src={image.url}
                                            alt="Ảnh đính kèm"
                                            fill
                                            unoptimized
                                            sizes="160px"
                                            className="object-cover"
                                        />
                                    </a>
                                ) : (
                                    <div
                                        key={image.key}
                                        className="flex h-40 w-40 items-center justify-center rounded-2xl border border-[var(--line)] bg-[var(--bg-hover)] p-3 text-center text-xs text-[var(--muted)]"
                                    >
                                        {image.isBlocked ? 'Ảnh bị chặn vì không an toàn' : 'Đang kiểm tra ảnh…'}
                                    </div>
                                ),
                            )}
                        </div>
                    )}
                    {(message.content || message.isDeleted) && (
                        <p
                            className={cn(
                                'mt-0.5 w-fit max-w-full whitespace-pre-wrap rounded-2xl px-3.5 py-2 text-sm leading-relaxed [overflow-wrap:anywhere]',
                                message.isDeleted
                                    ? 'border border-dashed border-[var(--line)] italic text-[var(--muted)]'
                                    : isMine
                                      ? 'ml-auto bg-[var(--accent)] text-white'
                                      : 'border border-[var(--line)] bg-[var(--surface-strong)]',
                            )}
                        >
                            {message.isDeleted ? 'Tin nhắn đã bị xóa' : <MessageText content={message.content} />}
                        </p>
                    )}

                    {canAct && (
                        <div
                            className={cn(
                                'invisible absolute -top-9 z-10 flex items-center rounded-full border border-[var(--line)] bg-[var(--background-soft)] px-1 opacity-0 shadow-lg transition group-focus-within:visible group-focus-within:opacity-100 group-hover:visible group-hover:opacity-100',
                                isMine ? 'right-0' : 'left-0',
                            )}
                        >
                            {REACTIONS.map((emoji) => (
                                <button
                                    key={emoji}
                                    type="button"
                                    aria-label={`Thả ${emoji}`}
                                    aria-pressed={myReaction === emoji}
                                    onClick={() => actions.react(message, myReaction === emoji ? null : emoji)}
                                    className={cn(
                                        'h-7 w-7 cursor-pointer rounded-full text-base transition hover:scale-125',
                                        myReaction === emoji && 'bg-[var(--accent)]/20',
                                    )}
                                >
                                    {emoji}
                                </button>
                            ))}
                            <IconButton
                                icon="reply"
                                label="Trả lời"
                                onClick={() => actions.reply(message)}
                                className="h-8 w-8"
                                iconClassName="h-4 w-4"
                            />
                            {isMine && (
                                <>
                                    {message.content && (
                                        <IconButton
                                            icon="edit"
                                            label="Sửa"
                                            onClick={() => actions.edit(message)}
                                            className="h-8 w-8"
                                            iconClassName="h-4 w-4"
                                        />
                                    )}
                                    <IconButton
                                        icon="trash"
                                        label="Xóa với mọi người"
                                        onClick={() => actions.remove(message)}
                                        className="h-8 w-8 text-[var(--danger)]"
                                        iconClassName="h-4 w-4"
                                    />
                                </>
                            )}
                        </div>
                    )}
                </div>

                {reactionCounts.length > 0 && (
                    <div className="mt-0.5 flex gap-1">
                        {reactionCounts.map(({ emoji, count }) => (
                            <span
                                key={emoji}
                                className="rounded-full border border-[var(--line)] bg-[var(--background-soft)] px-1.5 text-xs"
                            >
                                {emoji} {count > 1 && count}
                            </span>
                        ))}
                    </div>
                )}

                {message.status === 'failed' ? (
                    <span role="alert" className="mt-0.5 px-2 text-xs text-[var(--danger)]">
                        {message.error}{' '}
                        <button
                            type="button"
                            className="cursor-pointer font-semibold underline"
                            onClick={() => message.clientMessageId && actions.retry(message.clientMessageId)}
                        >
                            Gửi lại
                        </button>{' '}
                        <button
                            type="button"
                            className="cursor-pointer underline"
                            onClick={() => actions.discard(message)}
                        >
                            Bỏ
                        </button>
                    </span>
                ) : (
                    (isFirstOfGroup || message.isEdited || message.status) && (
                        <span className="px-2 text-[11px] text-[var(--muted)]">
                            {message.status === 'sending' ? 'Đang gửi...' : formatChatMessageTime(message.sentAtUtc)}
                            {message.isEdited && ' · Đã sửa'}
                        </span>
                    )
                )}
            </div>
        </div>
    );
});
