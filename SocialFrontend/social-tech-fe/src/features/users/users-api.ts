import { objectToFormData } from '@/common/utils/object-to-form-data';
import { toQueryString } from '@/common/utils/query-string';
import { httpClient } from '@/shared/api/http-client';
import type {
    ChangePasswordRequest,
    FollowState,
    ForgotPasswordRequest,
    ResetForgotPasswordRequest,
    UpdateUserRequest,
    UserProfileResponse,
    UsersResponse,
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
        return httpClient.post<ApiResponse<FollowState>>(`/api/User/follow/${publicId}`);
    },
    /** Also takes back a request that has no answer yet. */
    unfollow(publicId: string) {
        return httpClient.post<ApiResponse<FollowState>>(`/api/User/unfollow/${publicId}`);
    },
    getFollowers(page: number, limit: number) {
        return httpClient.get<UsersResponse>(
            `/api/User/followers${toQueryString({ 'paganation.page': page, 'paganation.limit': limit })}`,
        );
    },
    removeFollower(publicId: string) {
        return httpClient.delete(`/api/User/followers/${publicId}`);
    },
    getFollowRequests() {
        return httpClient.get<UsersResponse>(`/api/User/follow-requests${toQueryString({ page: 1, limit: 50 })}`);
    },
    answerFollowRequest(publicId: string, isAccepted: boolean) {
        return httpClient.post(`/api/User/follow-requests/${publicId}/${isAccepted ? 'accept' : 'decline'}`);
    },
    search(text: string, limit: number) {
        return httpClient.get<UsersResponse>(`/api/User/search${toQueryString({ text, page: 1, limit })}`, {
            showGlobalLoading: false,
        });
    },
    verifyEmail(token: string) {
        return httpClient.post<ApiResponse<boolean>>('/api/User/verify-email', { token });
    },
    resendVerification(email: string) {
        return httpClient.post<ApiResponse<boolean>>('/api/User/resend-verification', { email });
    },
    /** For admins only. */
    setModerator(publicId: string, isModerator: boolean) {
        return httpClient.put<ApiResponse<boolean>>(`/api/User/moderator/${publicId}`, { isModerator });
    },
};
