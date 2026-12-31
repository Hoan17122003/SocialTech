import type { ApiResponse } from '@/common/types/api';
import { httpClient } from '@/shared/api/http-client';

/** One article, or one comment. */
export type ContentTarget = { articleId: number } | { commentId: number };

export type ModerationAction = 'Keep' | 'Remove' | 'Restore' | 'Lock';

export type ModerationItem = {
    articleId: number;
    commentId: number | null;
    title: string;
    content: string;
    status: string;
    updatedAtUtc: string | null;
    moderationNote: string | null;
    authorPublicId: string;
    authorName: string;
    attachments: string[];
    reports: { kind: 'Report' | 'Appeal'; reason: string; details: string | null; reporterName: string; createdAtUtc: string }[];
};

export const moderationApi = {
    report(target: ContentTarget, reason: string, details: string) {
        return httpClient.post<ApiResponse<boolean>>('/api/Moderation/report', { ...target, reason, details });
    },
    appeal(target: ContentTarget, reason: string) {
        return httpClient.post<ApiResponse<boolean>>('/api/Moderation/appeal', { ...target, reason });
    },
    getQueue() {
        return httpClient.get<ApiResponse<ModerationItem[]>>('/api/Moderation/queue');
    },
    decide(item: ModerationItem, action: ModerationAction, note: string) {
        return httpClient.post<ApiResponse<boolean>>('/api/Moderation/decide', {
            ...(item.commentId ? { commentId: item.commentId } : { articleId: item.articleId }),
            action,
            note,
            seenUpdatedAtUtc: item.updatedAtUtc,
        });
    },
};
