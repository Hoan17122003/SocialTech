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
    /** This person follows the viewer. */
    isFollower: boolean;
};

export type UpdateUserRequest = {
    displayName?: string;
    bio?: string;
    profileImageUrl?: File;
};

export type ChangePasswordRequest = {
    currentPassword: string;
    newPassword: string;
};

export type FollowerUser = {
    userId: number;
    displayName: string;
    profileImageUrl: string;
};
export type ForgotPasswordRequest = {
    email: string
}

export type ResetForgotPasswordRequest = {
    token: string;
    newPassword: string;
};

export type UserProfileResponse = ApiResponse<UserProfile>;
export type FollowersResponse = ApiResponse<FollowerUser[]>;
