import { objectToFormData } from '@/common/utils/object-to-form-data';
import { toQueryString } from '@/common/utils/query-string';
import { httpClient } from '@/shared/api/http-client';
import type {
    ChangePasswordRequest,
    FollowersResponse,
    ForgotPasswordRequest,
    ResetForgotPasswordRequest,
    UpdateUserRequest,
    UserProfileResponse,
} from './contracts';
import { ApiResponse } from '@/common/types/api';

export const usersApi = {
    getProfile(publicId?: string) {
        return httpClient.post<UserProfileResponse>(`/api/User/profile/${publicId}`);
    },
    updateProfile(payload: UpdateUserRequest) {
        return httpClient.post('/api/User/profile/update', objectToFormData(payload));
    },
    forgotPassword(payload: ForgotPasswordRequest) {
        return httpClient.post<ApiResponse<boolean>>('/api/User/request-forget_password', payload);
    },
    resetForgotPassword(payload: ResetForgotPasswordRequest) {
        return httpClient.post<ApiResponse<boolean>>('/api/User/reset_password', payload);
    },
    changePassword(payload: ChangePasswordRequest) {
        return httpClient.post<ApiResponse<string>>('/api/User/change_password', payload);
    },
    follow(publicId: string) {
        return httpClient.post<ApiResponse<boolean>>(`/api/User/follow/${publicId}`);
    },
    unfollow(publicId: string) {
        return httpClient.post<ApiResponse<boolean>>(`/api/User/unfollow/${publicId}`);
    },
    getFollowers(userTargetId?: number, page = 1, limit = 10) {
        const query = toQueryString({
            userTargetId,
            'paganation.page': page,
            'paganation.limit': limit,
        });

        return httpClient.get<FollowersResponse>(`/api/User/followers${query}`);
    },
};
