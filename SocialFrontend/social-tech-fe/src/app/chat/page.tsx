import type { Metadata } from 'next';
import { Suspense } from 'react';
import { ChatPage } from '@/features/chat/components/chat-page';

export const metadata: Metadata = { title: 'Tin nhắn' };

export default function Page() {
    return (
        // useSearchParams needs a boundary for the static build.
        <Suspense>
            <ChatPage />
        </Suspense>
    );
}
