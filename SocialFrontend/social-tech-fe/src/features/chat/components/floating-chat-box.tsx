'use client';

import { useState } from 'react';
import { useRouter } from 'next/navigation';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { ChatAvatar } from '@/features/chat/components/chat-avatar';
import { IconButton } from '@/features/chat/components/chat-icon';
import { ChatPanel } from '@/features/chat/components/chat-panel';
import type { Conversation } from '@/features/chat/contracts';
import { useChat } from '@/providers/chat-provider';

export function FloatingChatBox({ conversation }: { conversation: Conversation }) {
    const { closeChat } = useChat();
    const router = useRouter();
    const [isMinimized, setIsMinimized] = useState(false);
    const title = conversation.title || 'Cuộc trò chuyện';

    if (isMinimized) {
        return (
            <button
                type="button"
                onClick={() => setIsMinimized(false)}
                aria-label={`Mở lại ${title}, ${conversation.unreadCount} tin chưa đọc`}
                className="relative mb-4 cursor-pointer rounded-full shadow-xl transition hover:scale-105"
            >
                <ChatAvatar
                    name={title}
                    src={conversation.avatarUrl}
                    isOnline={conversation.isOnline}
                    className="h-13 w-13"
                />
                {conversation.unreadCount > 0 && (
                    <span className="absolute -right-1 -top-1 min-w-5 rounded-full bg-[var(--danger)] px-1.5 py-0.5 text-[11px] font-bold text-white">
                        {conversation.unreadCount > 99 ? '99+' : conversation.unreadCount}
                    </span>
                )}
            </button>
        );
    }

    return (
        <div className="h-[min(33rem,calc(100dvh-5rem))] w-[min(25rem,calc(100vw-2rem))] overflow-hidden rounded-t-3xl border border-[var(--line)] bg-[var(--background-soft)] shadow-2xl">
            <ChatPanel
                conversation={conversation}
                isCompact
                trailing={
                    <>
                        <IconButton
                            icon="expand"
                            label="Mở trang chat"
                            onClick={() => router.push(`${APP_ROUTES.chat}?c=${conversation.conversationKey}`)}
                            className="h-7 w-7"
                            iconClassName="h-4 w-4"
                        />
                        <IconButton
                            icon="minus"
                            label="Thu nhỏ"
                            onClick={() => setIsMinimized(true)}
                            className="h-7 w-7"
                            iconClassName="h-4 w-4"
                        />
                        <IconButton
                            icon="close"
                            label="Đóng"
                            onClick={() => closeChat(conversation.conversationKey)}
                            className="h-7 w-7"
                            iconClassName="h-4 w-4"
                        />
                    </>
                }
            />
        </div>
    );
}
