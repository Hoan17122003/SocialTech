'use client';

import { usePathname } from 'next/navigation';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { FloatingChatBox } from '@/features/chat/components/floating-chat-box';
import { useChat } from '@/providers/chat-provider';

/** Shows open conversations on every page except /chat, which already is the full chat. */
export function FloatingChatContainer() {
    const { openBoxes, inbox } = useChat();
    const pathname = usePathname();
    if (pathname === APP_ROUTES.chat) return null;

    return (
        <div className="pointer-events-none fixed bottom-0 right-4 z-40 flex items-end gap-3">
            {openBoxes.map((key, index) => {
                const conversation = inbox.find((x) => x.conversationKey === key);
                return (
                    conversation && (
                        <div
                            key={key}
                            // Small screens only have room for the most recent box.
                            className={`pointer-events-auto ${index < openBoxes.length - 1 ? 'hidden lg:block' : ''}`}
                        >
                            <FloatingChatBox conversation={conversation} />
                        </div>
                    )
                );
            })}
        </div>
    );
}
