import type { ApiResponse } from '@/common/types/api';
import type {
    ChatAttachment,
    ChatCandidate,
    ChatMember,
    ChatMessage,
    ChatMessageRef,
    ChatSearchResult,
    Conversation,
    SendMessageRequest,
} from '@/features/chat/contracts';
import { httpClient } from '@/shared/api/http-client';

// Chat has its own inline loading states, so it never triggers the full-screen spinner.
const quiet = { showGlobalLoading: false };

/** Unwraps the API envelope; a success response without data is treated as an error. */
async function data<T>(request: Promise<ApiResponse<T>>): Promise<T> {
    const response = await request;
    if (response?.data == null) throw new Error(response?.message || 'Máy chủ không trả về dữ liệu.');
    return response.data;
}

function toRef({ messageId, sentAtUtc }: ChatMessageRef): ChatMessageRef {
    return { messageId, sentAtUtc };
}

export const chatApi = {
    getInbox: (page: number, limit: number) =>
        data(httpClient.get<ApiResponse<Conversation[]>>(`/api/Chat/inbox?Page=${page}&Limit=${limit}`, quiet)),

    getConversation: (conversationKey: string) =>
        data(httpClient.get<ApiResponse<Conversation>>(`/api/Chat/conversations/${conversationKey}`, quiet)),

    setMuted: (conversationKey: string, isMuted: boolean) =>
        httpClient.put(`/api/Chat/conversations/${conversationKey}/mute`, { isMuted }, quiet),

    setBlocked: (targetPublicId: string, isBlocked: boolean) =>
        isBlocked
            ? httpClient.put(`/api/Chat/blocks/${targetPublicId}`, {}, quiet)
            : httpClient.delete(`/api/Chat/blocks/${targetPublicId}`, quiet),

    /** Keepalive lets the request finish after the page that sent it is gone. */
    exitCall: (callId: string) =>
        httpClient.post(`/api/Chat/calls/${callId}/exit`, {}, { ...quiet, keepalive: true }),

    getMessages(conversationKey: string, take: number, beforeUtc?: string) {
        const params = new URLSearchParams({ conversationKey, take: String(take) });
        if (beforeUtc) params.set('beforeUtc', beforeUtc);
        return data(httpClient.get<ApiResponse<ChatMessage[]>>(`/api/Chat/messages?${params}`, quiet));
    },

    search(conversationKey: string, query: string, signal: AbortSignal) {
        const params = new URLSearchParams({ conversationKey, query, take: '100' });
        return data(
            httpClient.get<ApiResponse<ChatSearchResult>>(`/api/Chat/messages/search?${params}`, { ...quiet, signal }),
        );
    },

    sendMessage: (request: SendMessageRequest) =>
        data(httpClient.post<ApiResponse<ChatMessage>>('/api/Chat/messages', request, quiet)),

    editMessage: (message: ChatMessage, newContent: string) =>
        data(
            httpClient.put<ApiResponse<ChatMessage>>(
                '/api/Chat/messages',
                { conversationKey: message.conversationKey, message: toRef(message), newContent },
                quiet,
            ),
        ),

    deleteMessage: (message: ChatMessage) =>
        data(
            httpClient.post<ApiResponse<ChatMessage>>(
                '/api/Chat/messages/delete',
                { conversationKey: message.conversationKey, message: toRef(message) },
                quiet,
            ),
        ),

    setReaction: (message: ChatMessage, emoji: string | null) =>
        httpClient.put(
            '/api/Chat/messages/reaction',
            { conversationKey: message.conversationKey, message: toRef(message), emoji },
            quiet,
        ),

    uploadImages(files: File[]) {
        const form = new FormData();
        files.forEach((file) => form.append('files', file));
        return data(httpClient.post<ApiResponse<ChatAttachment[]>>('/api/Chat/images', form, quiet));
    },

    openDirect: (targetPublicId: string) =>
        data(httpClient.post<ApiResponse<string>>('/api/Chat/direct', { targetPublicId }, quiet)),

    createGroup: (participantPublicIds: string[], title: string) =>
        data(
            httpClient.post<ApiResponse<string>>(
                '/api/Chat/groups',
                { participantPublicIds, title: title.trim() || null },
                quiet,
            ),
        ),

    renameGroup: (conversationKey: string, title: string) =>
        httpClient.put(`/api/Chat/groups/${conversationKey}/title`, { title }, quiet),

    addGroupMembers: (conversationKey: string, participantPublicIds: string[]) =>
        httpClient.post(`/api/Chat/groups/${conversationKey}/members`, { participantPublicIds }, quiet),

    removeGroupMember: (conversationKey: string, userId: number) =>
        httpClient.delete(`/api/Chat/groups/${conversationKey}/members/${userId}`, quiet),

    getMembers: (conversationKey: string) =>
        data(httpClient.get<ApiResponse<ChatMember[]>>(`/api/Chat/conversations/${conversationKey}/members`, quiet)),

    setNickName: (conversationKey: string, userIdTarget: number, nickName: string) =>
        httpClient.post('/api/Chat/nickname', { conversationKey, userIdTarget, nickName }, quiet),

    searchCandidates: (query: string) =>
        data(
            httpClient.get<ApiResponse<ChatCandidate[]>>(
                `/api/Chat/candidates?query=${encodeURIComponent(query)}`,
                quiet,
            ),
        ),
};

/** Turns REST and SignalR failures into the sentence the backend wrote for the user. */
export function getChatError(error: unknown) {
    if (!(error instanceof Error)) return 'Đã có lỗi xảy ra. Vui lòng thử lại.';
    return error.message.split('HubException: ').at(-1) || 'Đã có lỗi xảy ra. Vui lòng thử lại.';
}
