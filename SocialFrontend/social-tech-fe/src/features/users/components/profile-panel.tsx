'use client';

import { useEffect, useState } from 'react';
import { createPortal } from 'react-dom';
import { ApiError } from '@/common/types/api';
import { usersApi } from '@/features/users/users-api';
import type { UserProfile } from '@/features/users/contracts';
import { Button } from '@/shared/ui/button';
import { Card } from '@/shared/ui/card';
import { EmptyState } from '@/shared/ui/empty-state';
import { Input, Textarea } from '@/shared/ui/field';
import { FormMessage } from '@/shared/ui/form-message';
import { SectionShell } from '@/shared/ui/section-shell';
import { AvatarImage } from '@/shared/ui/avatar-image';
import { useAuth } from '@/providers/auth-provider';
import { useTheme } from '@/providers/theme-provider';
import { APP_ROLES } from '@/shared/security/security.config';
import { FollowRequests } from './follow-requests';
import { Followers } from './followers';
import { ProfilePosts } from './profile-posts';

const PASSWORD_RULE = 'Ít nhất 12 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.';

export function ProfilePanel({ userId }: { userId?: string }) {
    const { theme, toggleTheme } = useTheme();
    const { hasRole } = useAuth();
    const [acceptedCount, setAcceptedCount] = useState(0);
    const [profile, setProfile] = useState<UserProfile | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [status, setStatus] = useState<string | null>(null);
    const [displayName, setDisplayName] = useState('');
    const [bio, setBio] = useState('');
    const [currentPassword, setCurrentPassword] = useState('');
    const [password, setPassword] = useState('');
    const [isFollowSaving, setIsFollowSaving] = useState(false);
    const [followError, setFollowError] = useState<string | null>(null);
    const [avatar, setAvatar] = useState<File | undefined>(undefined);
    const [isPrivate, setIsPrivate] = useState(false);
    const [isSubmitting, setIsSubmitting] = useState(false);

    // Modal settings states
    const [isSettingsOpen, setIsSettingsOpen] = useState(false);
    const [settingsTab, setSettingsTab] = useState<'profile' | 'security'>('profile');
    const [isClientMounted, setIsClientMounted] = useState(false);

    useEffect(() => {
        setIsClientMounted(true);
    }, []);

    // Khóa cuộn trang khi modal settings đang mở
    useEffect(() => {
        if (isSettingsOpen) {
            const originalOverflow = document.body.style.overflow;
            document.body.style.overflow = 'hidden';
            return () => {
                document.body.style.overflow = originalOverflow;
            };
        }
    }, [isSettingsOpen]);

    // Hỗ trợ đóng modal bằng phím Escape
    useEffect(() => {
        if (!isSettingsOpen) return;
        const handleKeyDown = (event: KeyboardEvent) => {
            if (event.key === 'Escape' && !isSubmitting) {
                setIsSettingsOpen(false);
            }
        };
        window.addEventListener('keydown', handleKeyDown);
        return () => window.removeEventListener('keydown', handleKeyDown);
    }, [isSettingsOpen, isSubmitting]);

    useEffect(() => {
        let isMounted = true;

        async function loadProfile() {
            try {
                const response = await usersApi.getProfile(userId);

                if (!isMounted || !response.data) {
                    return;
                }

                setProfile(response.data);
                setDisplayName(response.data.displayName);
                setBio(response.data.bio);
                setIsPrivate(response.data.isPrivateAccount);
            } catch (cause) {
                if (isMounted) {
                    setError(cause instanceof ApiError ? cause.message : 'Không thể tải hồ sơ người dùng.');
                }
            }
        }

        void loadProfile();

        return () => {
            isMounted = false;
        };
    }, [userId]);

    async function handleUpdate(event: React.FormEvent<HTMLFormElement>) {
        event.preventDefault();
        setError(null);
        setStatus(null);
        setIsSubmitting(true);

        try {
            if (password) {
                await usersApi.changePassword({ currentPassword, newPassword: password });
                // Cleared at once: if saving the profile fails, the next try must not send the old password again.
                setCurrentPassword('');
                setPassword('');
            }
            await usersApi.updateProfile({
                displayName,
                bio,
                profileImageUrl: avatar,
                isPrivateAccount: isPrivate,
            });
            setStatus(
                avatar
                    ? 'Đã lưu. Ảnh đại diện mới sẽ hiện sau khi kiểm tra virus xong.'
                    : password
                      ? 'Đã đổi mật khẩu. Các thiết bị khác phải đăng nhập lại.'
                      : 'Cập nhật thông tin tài khoản thành công.',
            );

            // Refresh local profile data representation
            setProfile((prev) =>
                prev
                    ? {
                          ...prev,
                          displayName,
                          bio,
                          isPrivateAccount: isPrivate,
                      }
                    : null,
            );

            // Automatically close modal after short delay
            setTimeout(() => {
                setIsSettingsOpen(false);
                setStatus(null);
            }, 1000);
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không thể cập nhật hồ sơ cá nhân.');
        } finally {
            setIsSubmitting(false);
        }
    }

    async function handleFollow() {
        if (!profile || !userId) return;
        const wasFollowing = profile.isFollowing;
        setFollowError(null);
        setIsFollowSaving(true);
        try {
            const { data: state } = await (wasFollowing || profile.isFollowRequested
                ? usersApi.unfollow(userId)
                : usersApi.follow(userId));
            const isFollowing = state === 'Following';
            setProfile(
                (current) =>
                    current && {
                        ...current,
                        isFollowing,
                        isFollowRequested: state === 'Requested',
                        followersCount: current.followersCount + Number(isFollowing) - Number(wasFollowing),
                    },
            );
        } catch (cause) {
            setFollowError(cause instanceof ApiError ? cause.message : 'Không thể cập nhật theo dõi. Vui lòng thử lại.');
        } finally {
            setIsFollowSaving(false);
        }
    }

    if (error && !profile) {
        return <EmptyState title="Không tải được hồ sơ" description={error} />;
    }

    if (!profile) {
        return (
            <div className="flex min-h-[400px] items-center justify-center">
                <div className="text-center space-y-4">
                    <svg
                        className="animate-spin h-10 w-10 text-[var(--accent)] mx-auto"
                        fill="none"
                        viewBox="0 0 24 24"
                    >
                        <circle className="opacity-25" cx="12" cy="12" r="10" stroke="currentColor" strokeWidth="4" />
                        <path
                            className="opacity-75"
                            fill="currentColor"
                            d="M4 12a8 8 0 018-8V0C5.373 0 0 5.373 0 12h4zm2 5.291A7.962 7.962 0 014 12H0c0 3.042 1.135 5.824 3 7.938l3-2.647z"
                        />
                    </svg>
                    <p className="text-sm font-semibold text-[var(--muted)]">Đang tải thông tin hồ sơ...</p>
                </div>
            </div>
        );
    }

    // Get initials for custom avatar fallback
    const initials = profile.displayName
        ? profile.displayName
              .split(' ')
              .map((n) => n[0])
              .slice(0, 2)
              .join('')
              .toUpperCase()
        : 'ST';

    return (
        <div className="max-w-3xl mx-auto w-full animate-fade-in-up relative">
            <SectionShell
                eyebrow="User Profile"
                title="Hồ sơ cá nhân"
                description={
                    profile.isPermissionEdit
                        ? 'Tổng quan hoạt động và các cấu hình quản trị tài khoản của bạn.'
                        : 'Trang thông tin cá nhân và danh sách hoạt động xuất bản của thành viên.'
                }
            >
                <div className="grid gap-6 mt-4">
                    {/* Premium Profile Intro Card */}
                    <div className="rounded-[2rem] border border-[var(--line)] bg-[var(--surface)] p-6 shadow-[var(--shadow)] relative overflow-hidden flex flex-col sm:flex-row items-center gap-6">
                        <div className="absolute -top-12 -left-12 w-28 h-28 rounded-full bg-emerald-500/5 blur-2xl pointer-events-none" />

                        {/* Settings Button - Only visible for profile owner (authorization check) */}
                        {profile.isPermissionEdit && (
                            <button
                                type="button"
                                onClick={() => {
                                    setIsSettingsOpen(true);
                                    setStatus(null);
                                    setError(null);
                                }}
                                className="absolute top-6 right-6 p-2.5 rounded-xl border border-[var(--line)] bg-[var(--background-soft)] hover:bg-[var(--surface)] text-[var(--muted)] hover:text-[var(--accent)] hover:border-[var(--accent)]/30 transition-all duration-300 cursor-pointer shadow-sm active:scale-95"
                                aria-label="Cấu hình tài khoản"
                            >
                                <svg
                                    className="h-5 w-5 animate-spin-hover"
                                    fill="none"
                                    viewBox="0 0 24 24"
                                    stroke="currentColor"
                                    strokeWidth="2"
                                >
                                    <path
                                        strokeLinecap="round"
                                        strokeLinejoin="round"
                                        d="M10.325 4.317c.426-1.756 2.924-1.756 3.35 0a1.724 1.724 0 002.573 1.066c1.543-.94 3.31.826 2.37 2.37a1.724 1.724 0 001.065 2.572c1.756.426 1.756 2.924 0 3.35a1.724 1.724 0 00-1.066 2.573c.94 1.543-.826 3.31-2.37 2.37a1.724 1.724 0 00-2.572 1.065c-.426 1.756-2.924 1.756-3.35 0a1.724 1.724 0 00-2.573-1.066c-1.543.94-3.31-.826-2.37-2.37a1.724 1.724 0 00-1.065-2.572c-1.756-.426-1.756-2.924 0-3.35a1.724 1.724 0 001.066-2.573c-.94-1.543.826-3.31 2.37-2.37.996.608 2.296.07 2.572-1.065z"
                                    />
                                    <path
                                        strokeLinecap="round"
                                        strokeLinejoin="round"
                                        d="M15 12a3 3 0 11-6 0 3 3 0 016 0z"
                                    />
                                </svg>
                            </button>
                        )}

                        {/* Avatar container */}
                        <div className="relative h-24 w-24 rounded-full p-1 bg-gradient-to-tr from-[var(--accent)] to-[#4facfe] shadow-lg flex-shrink-0 animate-pulse-slow">
                            <AvatarImage
                                src={profile.profileImageUrl}
                                alt={profile.displayName}
                                fallback={initials}
                                sizes="96px"
                                loading="eager"
                                className="rounded-full bg-[var(--surface)]"
                                fallbackClassName="text-2xl font-extrabold bg-gradient-to-r from-[var(--accent)] to-[#4facfe] bg-clip-text text-transparent"
                            />
                        </div>

                        {/* Details */}
                        <div className="text-center sm:text-left space-y-1.5 min-w-0 pr-8">
                            <div className="flex items-center justify-center sm:justify-start gap-2 flex-wrap">
                                <h3 className="text-2xl font-bold text-[var(--foreground)] tracking-tight truncate">
                                    {profile.displayName}
                                </h3>
                                {profile.isPermissionEdit && (
                                    <span className="px-2.5 py-0.5 text-[9px] font-mono font-semibold text-emerald-500 bg-emerald-500/10 border border-emerald-500/15 rounded-full">
                                        Chủ tài khoản
                                    </span>
                                )}
                                {profile.isPrivateAccount && (
                                    <span className="px-2.5 py-0.5 text-[9px] font-mono font-semibold text-indigo-500 bg-indigo-500/10 border border-indigo-500/15 rounded-full">
                                        Riêng tư
                                    </span>
                                )}
                            </div>
                            <p className="text-sm leading-6 text-[var(--muted)] line-clamp-3">
                                {profile.bio || 'Người dùng này chưa cập nhật tiểu sử cá nhân.'}
                            </p>
                            {!profile.isPermissionEdit && (
                                <div className="space-y-1.5 pt-2">
                                    <Button
                                        type="button"
                                        variant={profile.isFollowing || profile.isFollowRequested ? 'secondary' : 'primary'}
                                        aria-pressed={profile.isFollowing}
                                        disabled={isFollowSaving}
                                        onClick={() => void handleFollow()}
                                        className="px-5 py-2"
                                    >
                                        {profile.isFollowing
                                            ? 'Bỏ theo dõi'
                                            : profile.isFollowRequested
                                              ? 'Hủy yêu cầu theo dõi'
                                              : profile.isFollower
                                                ? 'Theo dõi lại'
                                                : 'Theo dõi'}
                                    </Button>
                                    <p className="text-xs text-[var(--muted)]">
                                        {profile.isFollowing && profile.isFollower
                                            ? 'Hai bạn đang theo dõi nhau và có thể nhắn tin.'
                                            : 'Hai người cần theo dõi nhau để nhắn tin.'}
                                    </p>
                                    {followError && <FormMessage type="error" message={followError} />}
                                    {userId && hasRole(APP_ROLES.admin) && <ModeratorRole publicId={userId} />}
                                </div>
                            )}
                        </div>
                    </div>

                    {/* Stats Grid */}
                    <div className="grid gap-4 grid-cols-3">
                        <StatCard
                            label="Followers"
                            value={profile.followersCount}
                            icon={
                                <svg
                                    className="h-4 w-4 text-indigo-500"
                                    fill="none"
                                    viewBox="0 0 24 24"
                                    stroke="currentColor"
                                    strokeWidth="2"
                                >
                                    <path
                                        strokeLinecap="round"
                                        strokeLinejoin="round"
                                        d="M17 20h5v-2a3 3 0 00-5.356-1.857M17 20H7m10 0v-2c0-.656-.126-1.283-.356-1.857M7 20H2v-2a3 3 0 015.356-1.857M7 20v-2c0-.656.126-1.283.356-1.857m0 0a5.002 5.002 0 019.288 0M15 7a3 3 0 11-6 0 3 3 0 016 0zm6 3a2 2 0 11-4 0 2 2 0 014 0zM7 10a2 2 0 11-4 0 2 2 0 014 0z"
                                    />
                                </svg>
                            }
                        />
                        <StatCard
                            label="Following"
                            value={profile.followingsCount}
                            icon={
                                <svg
                                    className="h-4 w-4 text-cyan-500"
                                    fill="none"
                                    viewBox="0 0 24 24"
                                    stroke="currentColor"
                                    strokeWidth="2"
                                >
                                    <path
                                        strokeLinecap="round"
                                        strokeLinejoin="round"
                                        d="M18 9l3 3m0 0l-3 3m3-3H8m-5 1a6 6 0 0112 0v1H3v-1z"
                                    />
                                </svg>
                            }
                        />
                        <StatCard
                            label="Số bài viết đã đăng"
                            value={profile.postCounts ?? profile.recentPosts.length}
                            icon={
                                <svg
                                    className="h-4 w-4 text-emerald-500"
                                    fill="none"
                                    viewBox="0 0 24 24"
                                    stroke="currentColor"
                                    strokeWidth="2"
                                >
                                    <path
                                        strokeLinecap="round"
                                        strokeLinejoin="round"
                                        d="M15.232 5.232l3.536 3.536m-2.036-5.036a2.5 2.5 0 113.536 3.536L6.5 21.036H3v-3.572L16.732 3.732z"
                                    />
                                </svg>
                            }
                        />
                    </div>

                    {profile.isPermissionEdit && (
                        <>
                            <FollowRequests
                                onAccepted={() => {
                                    setProfile((current) => current && { ...current, followersCount: current.followersCount + 1 });
                                    setAcceptedCount((x) => x + 1);
                                }}
                            />
                            <Followers
                                key={acceptedCount}
                                onRemoved={() =>
                                    setProfile((current) => current && { ...current, followersCount: current.followersCount - 1 })
                                }
                            />
                        </>
                    )}

                    {/* Recent Posts Panel */}
                    <div className="rounded-[2rem] border border-[var(--line)] bg-[var(--surface)] p-6 shadow-[var(--shadow)]">
                        <div className="flex items-center gap-2 mb-5">
                            <svg
                                className="h-5 w-5 text-[var(--accent)]"
                                fill="none"
                                viewBox="0 0 24 24"
                                stroke="currentColor"
                                strokeWidth="2"
                            >
                                <path
                                    strokeLinecap="round"
                                    strokeLinejoin="round"
                                    d="M19 20H5a2 2 0 01-2-2V6a2 2 0 012-2h10a2 2 0 012 2v1m2 13a2 2 0 01-2-2V7m2 13a2 2 0 002-2V9a2 2 0 00-2-2h-2m-4-3H9M7 16h6M7 8h6v4H7V8z"
                                />
                            </svg>
                            <h3 className="text-md font-bold uppercase tracking-[0.16em] text-[var(--foreground)]">
                                Bài viết gần đây
                            </h3>
                        </div>

                        {userId && (profile.isPermissionEdit || !profile.isPrivateAccount || profile.isFollowing) ? (
                            <ProfilePosts key={userId} authorPublicId={userId} isOwner={profile.isPermissionEdit} />
                        ) : (
                            <p className="py-6 text-center text-sm text-[var(--muted)]">
                                Tài khoản này ở chế độ riêng tư. Hãy gửi yêu cầu theo dõi để xem bài viết.
                            </p>
                        )}
                    </div>
                </div>
            </SectionShell>

            {/* Popup Settings Modal (Gear Icon Click) */}
            {isClientMounted && isSettingsOpen && profile.isPermissionEdit && createPortal(
                <div
                    className="fixed inset-0 z-[100] flex items-center justify-center bg-black/60 backdrop-blur-sm p-4 animate-fade-in"
                    onClick={() => {
                        if (!isSubmitting) setIsSettingsOpen(false);
                    }}
                >
                    <div
                        className="w-full max-w-lg max-h-[90vh] overflow-y-auto rounded-[2.5rem] border border-[var(--line)] bg-[var(--surface)] p-6 md:p-8 shadow-2xl relative animate-fade-in-up"
                        onClick={(event) => event.stopPropagation()}
                    >
                        <div className="absolute -top-12 -left-12 w-28 h-28 rounded-full bg-[var(--accent)]/5 blur-2xl pointer-events-none" />

                        {/* Modal Header */}
                        <div className="flex items-start justify-between gap-4 border-b border-[var(--line)] pb-4 mb-6 relative z-10">
                            <div>
                                <span className="font-mono text-[9px] uppercase tracking-[0.28em] text-[var(--muted)]">
                                    Account Control Panel
                                </span>
                                <h2 className="text-2xl font-extrabold text-[var(--foreground)] tracking-tight">
                                    Cấu hình tài khoản
                                </h2>
                            </div>
                            <button
                                type="button"
                                onClick={() => setIsSettingsOpen(false)}
                                disabled={isSubmitting}
                                className="h-8 w-8 rounded-full border border-[var(--line)] hover:bg-[var(--bg-hover)] text-sm flex items-center justify-center text-[var(--muted)] hover:text-[var(--foreground)] transition-all cursor-pointer disabled:opacity-50"
                                aria-label="Đóng popup cấu hình"
                            >
                                <svg
                                    className="h-4.5 w-4.5"
                                    fill="none"
                                    viewBox="0 0 24 24"
                                    stroke="currentColor"
                                    strokeWidth="2"
                                >
                                    <path strokeLinecap="round" strokeLinejoin="round" d="M6 18L18 6M6 6l12 12" />
                                </svg>
                            </button>
                        </div>

                        {/* Tabs Nav */}
                        <div className="flex items-center gap-2 border-b border-[var(--line)] pb-3 mb-5 relative z-10">
                            <button
                                type="button"
                                onClick={() => setSettingsTab('profile')}
                                className={`flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold transition-all cursor-pointer ${
                                    settingsTab === 'profile'
                                        ? 'bg-[var(--accent)]/10 text-[var(--accent)] border border-[var(--accent)]/20 shadow-sm'
                                        : 'text-[var(--muted)] hover:text-[var(--foreground)]'
                                }`}
                            >
                                <svg
                                    className="h-4 w-4"
                                    fill="none"
                                    viewBox="0 0 24 24"
                                    stroke="currentColor"
                                    strokeWidth="2"
                                >
                                    <path
                                        strokeLinecap="round"
                                        strokeLinejoin="round"
                                        d="M16 7a4 4 0 11-8 0 4 4 0 018 0zM12 14a7 7 0 00-7 7h14a7 7 0 00-7-7z"
                                    />
                                </svg>
                                Cá nhân hóa (Profile)
                            </button>

                            <button
                                type="button"
                                onClick={() => setSettingsTab('security')}
                                className={`flex items-center gap-1.5 px-4 py-2 rounded-xl text-xs font-bold transition-all cursor-pointer ${
                                    settingsTab === 'security'
                                        ? 'bg-[var(--accent)]/10 text-[var(--accent)] border border-[var(--accent)]/20 shadow-sm'
                                        : 'text-[var(--muted)] hover:text-[var(--foreground)]'
                                }`}
                            >
                                <svg
                                    className="h-4 w-4"
                                    fill="none"
                                    viewBox="0 0 24 24"
                                    stroke="currentColor"
                                    strokeWidth="2"
                                >
                                    <path
                                        strokeLinecap="round"
                                        strokeLinejoin="round"
                                        d="M12 15v2m-6 4h12a2 2 0 002-2v-6a2 2 0 00-2-2H6a2 2 0 00-2 2v6a2 2 0 002 2zm10-10V7a4 4 0 00-8 0v4h8z"
                                    />
                                </svg>
                                Bảo mật & Hệ thống
                            </button>
                        </div>

                        {/* Form Body */}
                        <form onSubmit={handleUpdate} className="space-y-5 relative z-10">
                            {settingsTab === 'profile' ? (
                                <div className="space-y-4 animate-fade-in">
                                    {/* Display name */}
                                    <div className="space-y-1.5">
                                        <label className="text-xs font-semibold text-[var(--foreground)] opacity-85">
                                            Tên hiển thị (Display Name)
                                        </label>
                                        <div className="relative">
                                            <div className="pointer-events-none absolute inset-y-0 left-0 flex items-center pl-4 text-[var(--muted)]">
                                                <svg
                                                    className="h-4.5 w-4.5"
                                                    fill="none"
                                                    viewBox="0 0 24 24"
                                                    stroke="currentColor"
                                                    strokeWidth="2"
                                                >
                                                    <path
                                                        strokeLinecap="round"
                                                        strokeLinejoin="round"
                                                        d="M10 6H5a2 2 0 00-2 2v9a2 2 0 002 2h14a2 2 0 002-2V9a2 2 0 00-2-2h-5m-4 0V5a2 2 0 114 0v1m-4 0a2 2 0 104 0m-5 8a2 2 0 100-4 2 2 0 000 4zm0 0c1.333 0 2.667-.3 4-1"
                                                    />
                                                </svg>
                                            </div>
                                            <Input
                                                className="pl-11"
                                                value={displayName}
                                                onChange={(event) => setDisplayName(event.target.value)}
                                                placeholder="Nguyễn Văn A"
                                            />
                                        </div>
                                    </div>

                                    {/* Bio */}
                                    <div className="space-y-1.5">
                                        <label className="text-xs font-semibold text-[var(--foreground)] opacity-85">
                                            Tiểu sử (Bio)
                                        </label>
                                        <Textarea
                                            value={bio}
                                            onChange={(event) => setBio(event.target.value)}
                                            placeholder="Giới thiệu bản thân..."
                                        />
                                    </div>

                                    {/* File Avatar */}
                                    <div className="space-y-1.5">
                                        <label className="text-xs font-semibold text-[var(--foreground)] opacity-85">
                                            Ảnh đại diện mới
                                        </label>
                                        <Input
                                            type="file"
                                            accept="image/*"
                                            onChange={(event) => setAvatar(event.target.files?.[0])}
                                            className="cursor-pointer"
                                        />
                                    </div>
                                </div>
                            ) : (
                                <div className="space-y-4 animate-fade-in">
                                    {/* Change Password option */}
                                    <div className="space-y-1.5">
                                        <label
                                            htmlFor="current-password"
                                            className="text-xs font-semibold text-[var(--foreground)] opacity-85"
                                        >
                                            Mật khẩu hiện tại
                                        </label>
                                        <Input
                                            id="current-password"
                                            type="password"
                                            autoComplete="current-password"
                                            required={Boolean(password)}
                                            value={currentPassword}
                                            onChange={(event) => setCurrentPassword(event.target.value)}
                                        />
                                    </div>
                                    <div className="space-y-1.5">
                                        <label
                                            htmlFor="new-password"
                                            className="text-xs font-semibold text-[var(--foreground)] opacity-85"
                                        >
                                            Mật khẩu mới (Bỏ trống nếu không đổi)
                                        </label>
                                        <div className="relative">
                                            <div className="pointer-events-none absolute inset-y-0 left-0 flex items-center pl-4 text-[var(--muted)]">
                                                <svg
                                                    className="h-4.5 w-4.5"
                                                    fill="none"
                                                    viewBox="0 0 24 24"
                                                    stroke="currentColor"
                                                    strokeWidth="2"
                                                >
                                                    <path
                                                        strokeLinecap="round"
                                                        strokeLinejoin="round"
                                                        d="M12 15v2m-6 4h12a2 2 0 002-2v-6a2 2 0 00-2-2H6a2 2 0 00-2 2v6a2 2 0 002 2zm10-10V7a4 4 0 00-8 0v4h8z"
                                                    />
                                                </svg>
                                            </div>
                                            <Input
                                                id="new-password"
                                                type="password"
                                                autoComplete="new-password"
                                                pattern="(?=.*[A-Z])(?=.*[a-z])(?=.*\d)(?=.*[\W_]).{12,}"
                                                title={PASSWORD_RULE}
                                                className="pl-11"
                                                value={password}
                                                onChange={(event) => setPassword(event.target.value)}
                                                placeholder="••••••••••••"
                                            />
                                        </div>
                                        <p className="text-xs text-[var(--muted)]">{PASSWORD_RULE}</p>
                                    </div>

                                    {/* Private Account toggle */}
                                    <div className="flex items-center justify-between p-4 rounded-2xl border border-[var(--line)] bg-[var(--background-soft)]">
                                        <div className="space-y-0.5">
                                            <p className="text-sm font-bold text-[var(--foreground)]">
                                                Chế độ riêng tư
                                            </p>
                                            <p className="text-xs text-[var(--muted)]">
                                                Chỉ người theo dõi được bạn duyệt mới xem được bài viết.
                                            </p>
                                        </div>
                                        <input
                                            type="checkbox"
                                            checked={isPrivate}
                                            onChange={(event) => setIsPrivate(event.target.checked)}
                                            className="h-5 w-5 rounded border-[var(--line)] text-[var(--accent)] focus:ring-[var(--accent)] cursor-pointer"
                                        />
                                    </div>

                                    {/* Quickly Change Theme preferences */}
                                    <div className="flex items-center justify-between p-4 rounded-2xl border border-[var(--line)] bg-[var(--background-soft)]">
                                        <div className="space-y-0.5">
                                            <p className="text-sm font-bold text-[var(--foreground)]">
                                                Chế độ giao diện
                                            </p>
                                            <p className="text-xs text-[var(--muted)]">
                                                Chọn giao diện Tối (Dark) hoặc Sáng (Light).
                                            </p>
                                        </div>
                                        <button
                                            type="button"
                                            onClick={toggleTheme}
                                            className="px-4 py-2 text-xs font-bold rounded-xl border border-[var(--line)] bg-[var(--surface)] hover:border-[var(--accent)] text-[var(--foreground)] transition-all cursor-pointer"
                                        >
                                            Chuyển sang {theme === 'light' ? 'Tối (Dark)' : 'Sáng (Light)'}
                                        </button>
                                    </div>
                                </div>
                            )}

                            {/* Message alerts */}
                            {error ? <FormMessage type="error" message={error} /> : null}
                            {status ? <FormMessage type="success" message={status} /> : null}

                            {/* Modal actions */}
                            <div className="flex justify-end gap-3 pt-4 border-t border-[var(--line)]">
                                <Button
                                    type="button"
                                    variant="ghost"
                                    onClick={() => setIsSettingsOpen(false)}
                                    disabled={isSubmitting}
                                >
                                    Hủy
                                </Button>
                                <Button
                                    type="submit"
                                    className="bg-gradient-to-r from-[var(--accent)] to-[#4facfe] hover:from-[var(--accent-strong)] hover:to-[#00f2fe] text-white px-5 rounded-full"
                                    disabled={isSubmitting}
                                >
                                    {isSubmitting ? 'Đang lưu...' : 'Lưu thay đổi'}
                                </Button>
                            </div>
                        </form>
                    </div>
                </div>,
                document.body,
            )}
        </div>
    );
}

/** Two buttons and not a switch: a profile does not tell whether its owner is a moderator. */
function ModeratorRole({ publicId }: { publicId: string }) {
    const [message, setMessage] = useState<string | null>(null);

    async function save(isModerator: boolean) {
        try {
            await usersApi.setModerator(publicId, isModerator);
            setMessage(isModerator ? 'Đã cấp quyền kiểm duyệt.' : 'Đã thu quyền kiểm duyệt.');
        } catch (cause) {
            setMessage(cause instanceof ApiError ? cause.message : 'Không lưu được. Vui lòng thử lại.');
        }
    }

    return (
        <p className="flex flex-wrap gap-4 pt-1 text-xs font-bold text-[var(--accent)]">
            <button type="button" className="cursor-pointer hover:underline" onClick={() => void save(true)}>
                Cấp quyền kiểm duyệt
            </button>
            <button type="button" className="cursor-pointer hover:underline" onClick={() => void save(false)}>
                Thu quyền kiểm duyệt
            </button>
            {message && (
                <span role="status" className="text-[var(--muted)]">
                    {message}
                </span>
            )}
        </p>
    );
}

function StatCard({ label, value, icon }: { label: string; value: number | string; icon?: React.ReactNode }) {
    return (
        <div className="glow-card rounded-[1.75rem] border border-[var(--line)] bg-[var(--surface)] p-5 shadow-sm relative overflow-hidden flex flex-col justify-between min-h-[110px]">
            <div className="flex items-center justify-between gap-2">
                <span className="text-[10px] font-bold uppercase tracking-[0.18em] text-[var(--muted)]">{label}</span>
                {icon && (
                    <div className="p-1.5 rounded-lg bg-[var(--background-soft)] border border-[var(--line)]">
                        {icon}
                    </div>
                )}
            </div>
            <p className="mt-3 text-2xl font-extrabold text-[var(--foreground)] tracking-tight">{value}</p>
        </div>
    );
}
