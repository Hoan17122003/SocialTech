'use client';

import { useEffect, useRef, useState } from 'react';
import Link from 'next/link';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { CreateGroupDialog } from '@/features/chat/components/chat-dialogs';
import { IconButton } from '@/features/chat/components/chat-icon';
import { ConversationList } from '@/features/chat/components/conversation-list';

export function InboxPopover({ onClose }: { onClose: () => void }) {
    const [isCreating, setIsCreating] = useState(false);
    const ref = useRef<HTMLDivElement>(null);

    useEffect(() => {
        function handleMouseDown(event: MouseEvent) {
            if (!ref.current?.contains(event.target as Node)) onClose();
        }
        function handleKeyDown(event: KeyboardEvent) {
            if (event.key === 'Escape') onClose();
        }
        document.addEventListener('mousedown', handleMouseDown);
        document.addEventListener('keydown', handleKeyDown);
        return () => {
            document.removeEventListener('mousedown', handleMouseDown);
            document.removeEventListener('keydown', handleKeyDown);
        };
    }, [onClose]);

    return (
        <div
            ref={ref}
            // On phones it spans the header; next to the button it would run off the left edge.
            className="absolute inset-x-4 top-16 z-50 flex max-h-[min(36rem,calc(100dvh-6rem))] flex-col sm:inset-x-auto sm:right-0 sm:top-14 sm:w-96 rounded-3xl border border-[var(--line)] bg-[var(--background-soft)] p-4 shadow-2xl"
        >
            <div className="mb-3 flex items-center gap-1">
                <h2 className="flex-1 text-lg font-bold">Tin nhắn</h2>
                <IconButton icon="group" label="Tạo nhóm chat" onClick={() => setIsCreating(true)} />
                <Link
                    href={APP_ROUTES.chat}
                    onClick={onClose}
                    className="rounded-full px-3 py-1.5 text-xs font-semibold text-[var(--accent)] hover:bg-[var(--bg-hover)]"
                >
                    Mở trang chat
                </Link>
            </div>
            <ConversationList onOpened={onClose} className="flex-1" />
            {isCreating && <CreateGroupDialog onClose={() => setIsCreating(false)} />}
        </div>
    );
}
