export const CONVERSATION_KIND = { direct: 1, community: 2, group: 3 } as const;
export const MESSAGE_KIND = { user: 1, call: 2 } as const;

// Must match AllowedReactions in the backend ChatAdapter.
export const REACTIONS = ['👍', '❤️', '😂', '😮', '😢', '😡'] as const;
export const MAX_IMAGES = 5;
export const MAX_IMAGE_BYTES = 10 * 1024 * 1024;
export const IMAGE_TYPES = ['image/jpeg', 'image/png', 'image/webp'];
export const MAX_MESSAGE_LENGTH = 4000;
export const MAX_CALL_MEMBERS = 20;

export type Conversation = {
    conversationKey: string;
    kind: number;
    communityId: number | null;
    publicTargetUserID: string | null;
    title: string | null;
    nickName: string | null;
    lastMessagePreview: string | null;
    lastMessageSenderUserId: number | null;
    lastMessageAtUtc: string | null;
    memberCount: number;
    isOwner: boolean;
    isOnline: boolean;
    lastSeenAtUtc: string | null;
    unreadCount: number;
    isMuted: boolean;
    // Blocked by the current user; the server does not report the opposite case.
    isBlocked: boolean;
    avatarUrl: string | null;
};

// Without a url the image is still being scanned for viruses, or was blocked.
export type ChatAttachment = { key: string; url: string | null; isBlocked?: boolean };
export type ChatReaction = { userId: string; emoji: string };
export type ChatReply = { messageId: string; sentAtUtc: string; senderName: string; preview: string };

export type ChatMessage = {
    messageId: string;
    conversationKey: string;
    clientMessageId: string | null;
    kind: number;
    senderId: string;
    senderPublicId: string;
    senderName: string;
    senderNickName: string | null;
    senderAvatarUrl: string | null;
    content: string;
    attachments: ChatAttachment[];
    replyTo: ChatReply | null;
    reactions: ChatReaction[];
    sentAtUtc: string;
    isEdited: boolean;
    isDeleted: boolean;
    // Exists only on this device, until the server confirms the message.
    status?: 'sending' | 'failed';
    error?: string;
};

export type ChatMember = {
    userId: number;
    publicId: string;
    displayName: string;
    nickName: string | null;
    avatarUrl: string | null;
    isOwner: boolean;
    isOnline: boolean;
    lastSeenAtUtc: string | null;
    lastReadAtUtc: string | null;
};

export type ChatMessageRef = { messageId: string; sentAtUtc: string };

export type SendMessageRequest = {
    conversationKey: string;
    content: string;
    clientMessageId: string;
    replyTo: ChatMessageRef | null;
    attachmentKeys: string[];
};

export type ChatSearchResult = {
    totalMessages: number;
    totalWords: number;
    items: { messageId: string; sentAtUtc: string; senderName: string; snippet: string }[];
};

export type ChatCandidate = { publicId: string; avatar: string; displayName: string };

export type CallJoin = {
    callId: string;
    conversationKey: string;
    isVideo: boolean;
    isDirect: boolean;
    callerUserId: number;
    serverUrl: string;
    token: string;
};

export type CallIncoming = {
    callId: string;
    conversationKey: string;
    isVideo: boolean;
    isDirect: boolean;
    conversationTitle: string | null;
    callerName: string;
};

export type CallUpdated = {
    callId: string;
    conversationKey: string;
    userId: number;
    state: 'ringing' | 'joined' | 'declined' | 'missed' | 'left';
    isEnded: boolean;
};
