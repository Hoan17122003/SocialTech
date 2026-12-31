import type { ApiResponse } from '@/common/types/api';
import { toQueryString } from '@/common/utils/query-string';
import type { UserSummary } from '@/features/users/contracts';
import { httpClient } from '@/shared/api/http-client';

export type Community = {
    id: number;
    name: string;
    description: string | null;
    memberCount: number;
    isMember: boolean;
    /** Cannot leave before handing it over. */
    isOwner: boolean;
    /** The owner or a moderator: decides about members. */
    canManage: boolean;
    /** Only members read the articles. */
    isPrivate: boolean;
    /** Asked to join, no answer yet. */
    isPending: boolean;
};

export type CommunityInput = Pick<Community, 'name' | 'isPrivate'> & { description: string; rules: string[] };
export type CommunityMember = UserSummary & { isModerator: boolean };
export type MemberStatus = 'PendingApproval' | 'Active' | 'Banned';
export type MemberDecision = 'accept' | 'decline' | 'ban' | 'unban' | 'promote' | 'demote' | 'makeowner';

export const communitiesApi = {
    /** The user's own come first. */
    list(params: { page: number; limit: number; text?: string; joined?: boolean }) {
        return httpClient.get<ApiResponse<Community[]>>(`/api/Community${toQueryString(params)}`, {
            showGlobalLoading: false,
        });
    },
    get(id: number) {
        return httpClient.get<ApiResponse<Community>>(`/api/Community/${id}`);
    },
    getRules(id: number) {
        return httpClient.get<ApiResponse<string[]>>(`/api/Community/${id}/rules`, { showGlobalLoading: false });
    },
    create(input: CommunityInput) {
        return httpClient.post<ApiResponse<number>>('/api/Community', input);
    },
    update(id: number, input: CommunityInput) {
        return httpClient.put(`/api/Community/${id}`, input);
    },
    remove(id: number) {
        return httpClient.delete(`/api/Community/${id}`);
    },
    /** For managers only. */
    getMembers(id: number, params: { status: MemberStatus; page: number; limit: number }) {
        return httpClient.get<ApiResponse<CommunityMember[]>>(`/api/Community/${id}/members${toQueryString(params)}`, {
            showGlobalLoading: false,
        });
    },
    decide(id: number, publicId: string, decision: MemberDecision) {
        return httpClient.post(`/api/Community/${id}/members/${publicId}/${decision}`);
    },
    /** For managers only. The article stays with its author. */
    removeArticle(id: number, articleId: number) {
        return httpClient.delete(`/api/Community/${id}/articles/${articleId}`);
    },
    setMember(id: number, isMember: boolean) {
        const path = `/api/Community/${id}/membership`;
        return isMember ? httpClient.put(path) : httpClient.delete(path);
    },
};
