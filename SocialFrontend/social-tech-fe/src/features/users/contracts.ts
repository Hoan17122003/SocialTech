import type { ApiResponse } from '@/common/types/api';

export type UserRecentPost = {
    postId: number;
    title: string;
    pathAttachment: string[];
    body: string;
    updatedAt: string;
};

export type UserProfile = {
    displayName: string;
    bio: string;
    profileImageUrl: string;
    isPrivateAccount: boolean;
    followersCount: number;
    followingsCount: number;
    recentPosts: UserRecentPost[];
    postCounts: number;
    isPermissionEdit: boolean;
    /** The viewer follows this person. */
    isFollowing: boolean;
    /** The viewer asked to follow this private account and has no answer yet. */
    isFollowRequested: boolean;
    /** This person follows the viewer. */
    isFollower: boolean;
};

export type UpdateUserRequest = {
    displayName?: string;
    bio?: string;
    profileImageUrl?: File;
    isPrivateAccount?: boolean;
};

export type FollowState = 'None' | 'Following' | 'Requested';

export type ChangePasswordRequest = {
    currentPassword: string;
    newPassword: string;
};

export type UserSummary = {
    publicId: string;
    displayName: string;
    avatar: string | null;
};
export type ForgotPasswordRequest = {
    email: string
}

export type ResetForgotPasswordRequest = {
    token: string;
    newPassword: string;
};

export type UserProfileResponse = ApiResponse<UserProfile>;
export type UsersResponse = ApiResponse<UserSummary[]>;
