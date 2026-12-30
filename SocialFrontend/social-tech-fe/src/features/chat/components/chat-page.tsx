'use client';

import { useEffect, useState } from 'react';
import { useRouter, useSearchParams } from 'next/navigation';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { cn } from '@/common/utils/cn';
import { CreateGroupDialog } from '@/features/chat/components/chat-dialogs';
import { ChatIcon, IconButton } from '@/features/chat/components/chat-icon';
import { ChatPanel } from '@/features/chat/components/chat-panel';
import { ConversationList } from '@/features/chat/components/conversation-list';
import { useChat } from '@/providers/chat-provider';

/** Two panes on wide screens; on phones the list and the conversation replace each other. */
export function ChatPage() {
    const { inbox, isInboxLoaded, ensureConversation } = useChat();
    const router = useRouter();
    // The open conversation lives in the URL, so reload, back and shared links keep working.
    const selectedKey = useSearchParams().get('c');
    const selected = inbox.find((x) => x.conversationKey === selectedKey);
    const [isCreating, setIsCreating] = useState(false);
    const [missingKey, setMissingKey] = useState<string | null>(null);

    // The link may point to a conversation that is older than the loaded part of the list.
    const isMissing = isInboxLoaded && selectedKey !== null && !selected;
    useEffect(() => {
        if (isMissing) ensureConversation(selectedKey).catch(() => setMissingKey(selectedKey));
    }, [ensureConversation, isMissing, selectedKey]);

    return (
        <main className="mx-auto flex h-[calc(100dvh-4rem)] max-w-7xl gap-4 p-3 lg:p-5">
            <aside
                className={cn(
                    'w-full flex-col rounded-3xl border border-[var(--line)] bg-[var(--surface-strong)] p-4 md:flex md:w-80 lg:w-96',
                    selected ? 'hidden' : 'flex',
                )}
            >
                <div className="mb-3 flex items-center justify-between">
                    <h1 className="text-xl font-bold">Tin nhắn</h1>
                    <IconButton icon="group" label="Tạo nhóm chat" onClick={() => setIsCreating(true)} />
                </div>
                <ConversationList selectedKey={selectedKey} className="flex-1" />
            </aside>

            <div
                className={cn(
                    'min-w-0 flex-1 overflow-hidden rounded-3xl border border-[var(--line)] bg-[var(--surface-strong)] md:block',
                    !selected && 'hidden',
                )}
            >
                {selected ? (
                    <ChatPanel
                        // A new instance per conversation resets reply, edit, search and scroll state.
                        key={selected.conversationKey}
                        conversation={selected}
                        leading={
                            <IconButton
                                icon="back"
                                label="Về danh sách"
                                onClick={() => router.push(APP_ROUTES.chat)}
                                className="md:hidden"
                            />
                        }
                    />
                ) : (
                    <div className="flex h-full flex-col items-center justify-center gap-3 text-[var(--muted)]">
                        <ChatIcon name="chat" className="h-12 w-12 opacity-50" />
                        <p className="text-sm">
                            {selectedKey
                                ? selectedKey === missingKey
                                    ? 'Không mở được cuộc trò chuyện này. Có thể bạn không còn ở trong đó.'
                                    : 'Đang tải...'
                                : 'Chọn một cuộc trò chuyện để bắt đầu.'}
                        </p>
                    </div>
                )}
            </div>
            {isCreating && <CreateGroupDialog onClose={() => setIsCreating(false)} />}
        </main>
    );
}
