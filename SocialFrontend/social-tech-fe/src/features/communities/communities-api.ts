import type { ApiResponse } from '@/common/types/api';
import { toQueryString } from '@/common/utils/query-string';
import { httpClient } from '@/shared/api/http-client';

export type Community = {
    id: number;
    name: string;
    description: string | null;
    memberCount: number;
    isMember: boolean;
    /** The creator cannot leave. */
    isOwner: boolean;
};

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
    create(name: string, description: string) {
        return httpClient.post<ApiResponse<number>>('/api/Community', { name, description });
    },
    setMember(id: number, isMember: boolean) {
        const path = `/api/Community/${id}/membership`;
        return isMember ? httpClient.put(path) : httpClient.delete(path);
    },
};
