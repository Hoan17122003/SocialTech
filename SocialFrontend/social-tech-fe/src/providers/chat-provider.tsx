'use client';

import type { ReactNode } from 'react';
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from 'react';
import type { HubConnection } from '@microsoft/signalr';
import { usePathname, useRouter } from 'next/navigation';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { getDateTimestamp } from '@/common/utils/format-date';
import { getUserIdFromToken } from '@/common/utils/get-user-id-from-token';
import { chatApi, getChatError } from '@/features/chat/chat-api';
import {
    addMessage,
    applyChange,
    applyReaction,
    bumpInbox,
    prependOlder,
    replaceWithLatest,
    updateInboxPreview,
} from '@/features/chat/chat-state';
import type { ChatMember, ChatMessage, Conversation } from '@/features/chat/contracts';
import { MESSAGE_KIND } from '@/features/chat/contracts';
import { useAuth } from '@/providers/auth-provider';
import { createChatHubConnection } from '@/shared/api/realtime-client';
import { tokenStorage } from '@/shared/api/token-storage';

const PAGE_SIZE = 50;
const MAX_OPEN_BOXES = 3;
const TYPING_VISIBLE_MS = 4000;
const TYPING_INTERVAL_MS = 3000;
const RECONNECT_DELAY_MS = 5000;

export type MessageDraft = { content: string; files: File[]; replyTo: ChatMessage | null };
type PendingMessage = MessageDraft & {
    conversationKey: string;
    clientMessageId: string;
    previewUrls: string[];
    attachmentKeys?: string[];
};

type ChatState = {
    userId: string | null;
    inbox: Conversation[];
    isInboxLoaded: boolean;
    messages: Record<string, ChatMessage[]>;
    hasOlder: Record<string, boolean>;
    members: Record<string, ChatMember[]>;
    typing: Record<string, Record<string, { name: string; until: number }>>;
    openBoxes: string[];
};

const emptyState: ChatState = {
    userId: null,
    inbox: [],
    isInboxLoaded: false,
    messages: {},
    hasOlder: {},
    members: {},
    typing: {},
    openBoxes: [],
};

type ChatContextType = Omit<ChatState, 'userId'> & {
    currentUserId: string | null;
    connection: HubConnection | null;
    isConnected: boolean;
    invoke: <T>(method: string, ...args: unknown[]) => Promise<T>;
    refreshInbox: () => Promise<void>;
    openChat: (conversationKey: string) => void;
    openDirect: (publicId: string) => Promise<void>;
    closeChat: (conversationKey: string) => void;
    watchConversation: (conversationKey: string) => () => void;
    loadConversation: (conversationKey: string) => Promise<void>;
    loadOlder: (conversationKey: string) => Promise<ChatMessage[]>;
    sendMessage: (conversationKey: string, draft: MessageDraft) => void;
    retryMessage: (clientMessageId: string) => void;
    discardMessage: (message: ChatMessage) => void;
    markRead: (conversationKey: string) => void;
    notifyTyping: (conversationKey: string) => void;
};

const ChatContext = createContext<ChatContextType | null>(null);

/** Changes one conversation's loaded messages; conversations that were never opened stay unloaded. */
function patchMessages(state: ChatState, key: string, change: (messages: ChatMessage[]) => ChatMessage[]): ChatState {
    const messages = state.messages[key];
    return messages ? { ...state, messages: { ...state.messages, [key]: change(messages) } } : state;
}

/** Owns the hub connection and all chat data shared by the page, the floating boxes and the header. */
export function ChatProvider({ children }: { children: ReactNode }) {
    const { accessToken, isHydrated } = useAuth();
    const router = useRouter();
    const pathname = usePathname();
    const currentUserId = useMemo(() => getUserIdFromToken(accessToken), [accessToken]);

    const [state, setState] = useState<ChatState>(emptyState);
    const [connection, setConnection] = useState<HubConnection | null>(null);
    const [isConnected, setIsConnected] = useState(false);
    const connectionRef = useRef<HubConnection | null>(null);
    const stateRef = useRef(state);
    const pendingRef = useRef(new Map<string, PendingMessage>());
    const watchedRef = useRef(new Map<string, number>());
    const inboxRequestRef = useRef(0);
    const lastTypingRef = useRef(0);

    // Another account on the same tab must not see the previous account's messages.
    if (state.userId !== currentUserId) setState({ ...emptyState, userId: currentUserId });

    useEffect(() => {
        stateRef.current = state;
    }, [state]);

    const refreshInbox = useCallback(async () => {
        const request = ++inboxRequestRef.current;
        try {
            const inbox = await chatApi.getInbox();
            // A slower, older response must not overwrite a newer one.
            if (request !== inboxRequestRef.current) return;
            setState((current) => ({
                ...current,
                inbox,
                isInboxLoaded: true,
                openBoxes: current.openBoxes.filter((key) => inbox.some((x) => x.conversationKey === key)),
            }));
        } catch (error) {
            console.warn('Chat inbox could not be loaded.', error);
            setState((current) => ({ ...current, isInboxLoaded: true }));
        }
    }, []);

    const loadConversation = useCallback(async (key: string) => {
        const [page, members] = await Promise.all([chatApi.getMessages(key, PAGE_SIZE), chatApi.getMembers(key)]);
        setState((current) => ({
            ...current,
            messages: { ...current.messages, [key]: replaceWithLatest(current.messages[key] ?? [], page) },
            hasOlder: { ...current.hasOlder, [key]: page.length === PAGE_SIZE },
            members: { ...current.members, [key]: members },
        }));
    }, []);

    /** After a disconnect the cache may have holes: reload what is on screen and forget the rest. */
    const resync = useCallback(() => {
        void refreshInbox();
        setState((current) => ({
            ...current,
            messages: Object.fromEntries(
                Object.entries(current.messages).filter(
                    ([key, messages]) => watchedRef.current.has(key) || messages.some((x) => x.status),
                ),
            ),
        }));
        watchedRef.current.forEach((_, key) => {
            loadConversation(key).catch((error) => console.warn('Chat history could not be reloaded.', error));
        });
    }, [loadConversation, refreshInbox]);

    const watchConversation = useCallback((key: string) => {
        const watched = watchedRef.current;
        watched.set(key, (watched.get(key) ?? 0) + 1);
        return () => {
            const left = (watched.get(key) ?? 1) - 1;
            if (left > 0) watched.set(key, left);
            else watched.delete(key);
        };
    }, []);

    /** Forgets a pending message once the server has it, and frees its local image previews. */
    const settlePending = useCallback((clientMessageId: string | null) => {
        const pending = clientMessageId ? pendingRef.current.get(clientMessageId) : undefined;
        if (!pending) return;
        pendingRef.current.delete(pending.clientMessageId);
        pending.previewUrls.forEach((url) => URL.revokeObjectURL(url));
    }, []);

    useEffect(() => {
        if (!isHydrated || !accessToken) return;

        const hub = createChatHubConnection();
        const pending = pendingRef.current;
        let isDisposed = false;
        let retryTimer: ReturnType<typeof setTimeout> | undefined;

        hub.on('chat.message.created', (message: ChatMessage) => {
            const key = message.conversationKey;
            if (message.senderId === currentUserId) settlePending(message.clientMessageId);
            if (!stateRef.current.inbox.some((x) => x.conversationKey === key)) void refreshInbox();
            setState((current) => {
                // A message arriving while the first page is still loading would otherwise be lost.
                const isLoading = !current.messages[key] && watchedRef.current.has(key);
                const base = isLoading ? { ...current, messages: { ...current.messages, [key]: [] } } : current;
                const next = patchMessages(base, key, (messages) => addMessage(messages, message));
                const typing = { ...next.typing[key] };
                delete typing[message.senderId];
                return {
                    ...next,
                    typing: { ...next.typing, [key]: typing },
                    inbox: bumpInbox(next.inbox, message, currentUserId),
                };
            });
        });
        hub.on('chat.message.updated', (message: ChatMessage) =>
            setState((current) => ({
                ...patchMessages(current, message.conversationKey, (messages) => applyChange(messages, message)),
                inbox: updateInboxPreview(current.inbox, message),
            })),
        );
        hub.on(
            'chat.reaction.changed',
            (event: { conversationKey: string; messageId: string; userId: string; emoji: string | null }) =>
                setState((current) =>
                    patchMessages(current, event.conversationKey, (messages) =>
                        applyReaction(messages, event.messageId, event.userId, event.emoji),
                    ),
                ),
        );
        hub.on('chat.conversation.changed', ({ conversationKey }: { conversationKey: string }) => {
            void refreshInbox();
            if (!stateRef.current.members[conversationKey]) return;
            chatApi
                .getMembers(conversationKey)
                .then((members) =>
                    setState((current) => ({ ...current, members: { ...current.members, [conversationKey]: members } })),
                )
                // Expected when this user was just removed; refreshInbox closes the conversation.
                .catch(() => undefined);
        });
        hub.on(
            'chat.nickname.updated',
            (event: { conversationKey: string; userId: number; nickName: string | null }) => {
                void refreshInbox();
                setState((current) => {
                    const next = patchMessages(current, event.conversationKey, (messages) =>
                        messages.map((x) =>
                            x.senderId === String(event.userId) ? { ...x, senderNickName: event.nickName } : x,
                        ),
                    );
                    const members = next.members[event.conversationKey]?.map((x) =>
                        x.userId === event.userId ? { ...x, nickName: event.nickName } : x,
                    );
                    return members
                        ? { ...next, members: { ...next.members, [event.conversationKey]: members } }
                        : next;
                });
            },
        );
        hub.on('chat.read', (event: { conversationKey: string; userId: number; readAtUtc: string }) =>
            setState((current) => {
                const members = current.members[event.conversationKey]?.map((x) =>
                    x.userId === event.userId ? { ...x, lastReadAtUtc: event.readAtUtc } : x,
                );
                return members
                    ? { ...current, members: { ...current.members, [event.conversationKey]: members } }
                    : current;
            }),
        );
        hub.on('chat.typing', (event: { conversationKey: string; userId: number; displayName: string }) => {
            const { conversationKey: key, userId } = event;
            const until = Date.now() + TYPING_VISIBLE_MS;
            setState((current) => ({
                ...current,
                typing: {
                    ...current.typing,
                    [key]: { ...current.typing[key], [userId]: { name: event.displayName, until } },
                },
            }));
            setTimeout(
                () =>
                    setState((current) => {
                        // A newer typing event has its own timer.
                        if (current.typing[key]?.[userId]?.until !== until) return current;
                        const typing = { ...current.typing[key] };
                        delete typing[userId];
                        return { ...current, typing: { ...current.typing, [key]: typing } };
                    }),
                TYPING_VISIBLE_MS,
            );
        });
        hub.on('chat.presence.changed', ({ publicId, isOnline }: { publicId: string; isOnline: boolean }) =>
            setState((current) => ({
                ...current,
                inbox: current.inbox.map((x) => (x.publicTargetUserID === publicId ? { ...x, isOnline } : x)),
                members: Object.fromEntries(
                    Object.entries(current.members).map(([key, members]) => [
                        key,
                        members.map((x) => (x.publicId === publicId ? { ...x, isOnline } : x)),
                    ]),
                ),
            })),
        );

        const start = async () => {
            if (isDisposed || !tokenStorage.get()) return;
            try {
                await hub.start();
            } catch {
                if (isDisposed) return;
                // The REST call renews an expired access token, which the next attempt then uses.
                await refreshInbox();
                retryTimer = setTimeout(start, RECONNECT_DELAY_MS);
                return;
            }
            if (isDisposed) return;
            connectionRef.current = hub;
            setConnection(hub);
            setIsConnected(true);
            resync();
        };
        hub.onreconnecting(() => setIsConnected(false));
        hub.onreconnected(() => {
            setIsConnected(true);
            resync();
        });
        hub.onclose(() => {
            if (isDisposed) return;
            setIsConnected(false);
            retryTimer = setTimeout(start, RECONNECT_DELAY_MS);
        });
        void start();

        return () => {
            isDisposed = true;
            clearTimeout(retryTimer);
            connectionRef.current = null;
            setConnection(null);
            setIsConnected(false);
            pending.clear();
            void hub.stop();
        };
    }, [accessToken, currentUserId, isHydrated, refreshInbox, resync, settlePending]);

    const invoke = useCallback(async <T,>(method: string, ...args: unknown[]) => {
        const hub = connectionRef.current;
        if (hub?.state !== 'Connected') throw new Error('Mất kết nối tới máy chủ. Vui lòng thử lại.');
        return hub.invoke<T>(method, ...args);
    }, []);

    const loadOlder = useCallback(async (key: string) => {
        const oldest = stateRef.current.messages[key]?.find((x) => !x.status);
        if (!oldest) return [];
        // One millisecond later, so messages sharing the oldest timestamp are not skipped.
        const before = new Date(getDateTimestamp(oldest.sentAtUtc) + 1).toISOString();
        const page = await chatApi.getMessages(key, PAGE_SIZE, before);
        setState((current) => ({
            ...patchMessages(current, key, (messages) => prependOlder(messages, page)),
            hasOlder: { ...current.hasOlder, [key]: page.length === PAGE_SIZE },
        }));
        return page;
    }, []);

    /** Uploads images once, then sends. Repeating it with the same client id never creates a second message. */
    const deliver = useCallback(
        async (clientMessageId: string) => {
            const pending = pendingRef.current.get(clientMessageId);
            if (!pending) return;
            const key = pending.conversationKey;
            const setStatus = (status: ChatMessage['status'], error?: string) =>
                setState((current) =>
                    patchMessages(current, key, (messages) =>
                        messages.map((x) =>
                            x.status && x.clientMessageId === clientMessageId ? { ...x, status, error } : x,
                        ),
                    ),
                );

            setStatus('sending');
            try {
                pending.attachmentKeys ??= pending.files.length
                    ? (await chatApi.uploadImages(pending.files)).map((x) => x.key)
                    : [];
                const request = {
                    conversationKey: key,
                    content: pending.content,
                    clientMessageId,
                    replyTo: pending.replyTo && {
                        messageId: pending.replyTo.messageId,
                        sentAtUtc: pending.replyTo.sentAtUtc,
                    },
                    attachmentKeys: pending.attachmentKeys,
                };
                const saved =
                    connectionRef.current?.state === 'Connected'
                        ? await invoke<ChatMessage>('SendMessage', request)
                        : await chatApi.sendMessage(request);
                settlePending(clientMessageId);
                setState((current) => patchMessages(current, key, (messages) => addMessage(messages, saved)));
            } catch (error) {
                // The created event may have confirmed the message before the call failed.
                if (pendingRef.current.has(clientMessageId)) setStatus('failed', getChatError(error));
            }
        },
        [invoke, settlePending],
    );

    const sendMessage = useCallback(
        (key: string, draft: MessageDraft) => {
            // crypto.randomUUID is missing on plain-http pages; this id only has to be unique per user.
            const clientMessageId = `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
            const previewUrls = draft.files.map((file) => URL.createObjectURL(file));
            pendingRef.current.set(clientMessageId, { ...draft, conversationKey: key, clientMessageId, previewUrls });

            const { replyTo } = draft;
            const optimistic: ChatMessage = {
                messageId: clientMessageId,
                conversationKey: key,
                clientMessageId,
                kind: MESSAGE_KIND.user,
                senderId: currentUserId ?? '',
                senderPublicId: '',
                senderName: '',
                senderNickName: null,
                senderAvatarUrl: null,
                content: draft.content,
                attachments: previewUrls.map((url) => ({ key: url, url })),
                replyTo: replyTo && {
                    messageId: replyTo.messageId,
                    sentAtUtc: replyTo.sentAtUtc,
                    senderName: replyTo.senderNickName ?? replyTo.senderName,
                    preview: replyTo.content || '[Hình ảnh]',
                },
                reactions: [],
                sentAtUtc: new Date().toISOString(),
                isEdited: false,
                isDeleted: false,
                status: 'sending',
            };
            setState((current) => patchMessages(current, key, (messages) => [...messages, optimistic]));
            lastTypingRef.current = 0;
            void deliver(clientMessageId);
        },
        [currentUserId, deliver],
    );

    const retryMessage = useCallback((clientMessageId: string) => void deliver(clientMessageId), [deliver]);

    const discardMessage = useCallback(
        (message: ChatMessage) => {
            settlePending(message.clientMessageId);
            setState((current) =>
                patchMessages(current, message.conversationKey, (messages) =>
                    messages.filter((x) => x.messageId !== message.messageId),
                ),
            );
        },
        [settlePending],
    );

    const markRead = useCallback(
        (key: string) => {
            setState((current) => ({
                ...current,
                inbox: current.inbox.map((x) => (x.conversationKey === key ? { ...x, unreadCount: 0 } : x)),
            }));
            // On failure the next inbox refresh restores the server's count.
            invoke('MarkRead', key).catch(() => undefined);
        },
        [invoke],
    );

    /** Called on every keystroke; at most one event is sent per interval. */
    const notifyTyping = useCallback(
        (key: string) => {
            if (Date.now() - lastTypingRef.current < TYPING_INTERVAL_MS) return;
            lastTypingRef.current = Date.now();
            invoke('Typing', key).catch(() => undefined);
        },
        [invoke],
    );

    const openChat = useCallback(
        (key: string) => {
            if (pathname === APP_ROUTES.chat) {
                router.replace(`${APP_ROUTES.chat}?c=${key}`);
                return;
            }
            setState((current) => ({
                ...current,
                openBoxes: [...current.openBoxes.filter((x) => x !== key), key].slice(-MAX_OPEN_BOXES),
            }));
        },
        [pathname, router],
    );

    const openDirect = useCallback(
        async (publicId: string) => {
            const key = await chatApi.openDirect(publicId);
            await refreshInbox();
            openChat(key);
        },
        [openChat, refreshInbox],
    );

    const closeChat = useCallback(
        (key: string) =>
            setState((current) => ({ ...current, openBoxes: current.openBoxes.filter((x) => x !== key) })),
        [],
    );

    const value = useMemo<ChatContextType>(
        () => ({
            ...state,
            currentUserId,
            connection,
            isConnected,
            invoke,
            refreshInbox,
            openChat,
            openDirect,
            closeChat,
            watchConversation,
            loadConversation,
            loadOlder,
            sendMessage,
            retryMessage,
            discardMessage,
            markRead,
            notifyTyping,
        }),
        [
            state,
            currentUserId,
            connection,
            isConnected,
            invoke,
            refreshInbox,
            openChat,
            openDirect,
            closeChat,
            watchConversation,
            loadConversation,
            loadOlder,
            sendMessage,
            retryMessage,
            discardMessage,
            markRead,
            notifyTyping,
        ],
    );

    return <ChatContext.Provider value={value}>{children}</ChatContext.Provider>;
}

export function useChat() {
    const context = useContext(ChatContext);
    if (!context) throw new Error('useChat must be used inside ChatProvider');
    return context;
}
