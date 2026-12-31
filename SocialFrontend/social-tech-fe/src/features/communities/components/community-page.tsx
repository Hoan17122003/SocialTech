'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { ApiError } from '@/common/types/api';
import { NewComposer } from '@/features/articles/components/news/news-composer';
import { Button } from '@/shared/ui/button';
import { Card } from '@/shared/ui/card';
import { EmptyState } from '@/shared/ui/empty-state';
import { FormMessage } from '@/shared/ui/form-message';
import { communitiesApi, type Community } from '../communities-api';
import { CommunityDialog } from './community-dialog';
import { CommunityMembers } from './community-members';

/** One community: what it is about, joining and leaving, its articles, and for managers its members. */
export function CommunityPage({ communityId }: { communityId: number }) {
    const [community, setCommunity] = useState<Community | null>(null);
    const [rules, setRules] = useState<string[]>([]);
    const [error, setError] = useState<string | null>(null);
    const [isSaving, setIsSaving] = useState(false);
    const [isEditing, setIsEditing] = useState(false);
    const [version, setVersion] = useState(0);
    const router = useRouter();

    useEffect(() => {
        let isMounted = true;
        // Together, because the edit form would delete rules that are not loaded yet.
        Promise.all([communitiesApi.get(communityId), communitiesApi.getRules(communityId)])
            .then(([{ data }, loaded]) => {
                if (!isMounted) return;
                setCommunity(data);
                setRules(loaded.data ?? []);
            })
            .catch((cause) => {
                if (isMounted) setError(cause instanceof ApiError ? cause.message : 'Không tải được cộng đồng.');
            });
        return () => {
            isMounted = false;
        };
    }, [communityId, version]);

    if (!community) return error ? <EmptyState title="Không tải được cộng đồng" description={error} /> : null;

    async function toggleMembership(current: Community) {
        const wantsToJoin = !current.isMember && !current.isPending;
        setError(null);
        setIsSaving(true);
        try {
            await communitiesApi.setMember(communityId, wantsToJoin);
            setVersion((x) => x + 1);
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không lưu được. Vui lòng thử lại.');
        } finally {
            setIsSaving(false);
        }
    }

    async function remove(current: Community) {
        const consequence = current.isPrivate
            ? 'Các bài viết trong đó sẽ bị ẩn, chỉ tác giả còn thấy.'
            : 'Các bài viết trong đó vẫn còn trên trang của tác giả.';
        if (!window.confirm(`Xóa hẳn cộng đồng "${current.name}" cùng phòng chat? ${consequence}`)) return;
        setError(null);
        setIsSaving(true);
        try {
            await communitiesApi.remove(communityId);
            router.push(APP_ROUTES.communities);
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không xóa được. Vui lòng thử lại.');
            setIsSaving(false);
        }
    }

    const canRead = community.isMember || !community.isPrivate;

    return (
        <>
            <Card className="space-y-4">
                <div>
                    <h1 className="break-words text-3xl font-semibold">{community.name}</h1>
                    <p className="mt-1 text-sm text-[var(--muted)]">
                        {community.isPrivate ? 'Cộng đồng kín' : 'Công khai'} · {community.memberCount} thành viên
                    </p>
                </div>
                {community.description && (
                    <p className="whitespace-pre-wrap break-words text-sm leading-7">{community.description}</p>
                )}
                {rules.length > 0 && (
                    <div className="text-sm">
                        <h2 className="font-bold">Nội quy</h2>
                        <ol className="mt-2 list-decimal space-y-1 break-words pl-5">
                            {rules.map((rule, index) => (
                                <li key={index}>{rule}</li>
                            ))}
                        </ol>
                    </div>
                )}
                <div className="flex flex-wrap items-center gap-3">
                    {community.isMember && (
                        <Link
                            href={`${APP_ROUTES.createArticle}?community=${communityId}`}
                            className="rounded-full bg-[var(--accent)] px-5 py-3 text-sm font-semibold text-white transition hover:bg-[var(--accent-strong)]"
                        >
                            Đăng bài
                        </Link>
                    )}
                    {community.isOwner ? (
                        <>
                            <Button type="button" variant="secondary" disabled={isSaving} onClick={() => setIsEditing(true)}>
                                Sửa cộng đồng
                            </Button>
                            <Button
                                type="button"
                                variant="secondary"
                                disabled={isSaving}
                                onClick={() => void remove(community)}
                            >
                                Xóa cộng đồng
                            </Button>
                        </>
                    ) : (
                        <Button
                            type="button"
                            variant={community.isMember || community.isPending ? 'secondary' : 'primary'}
                            disabled={isSaving}
                            onClick={() => void toggleMembership(community)}
                        >
                            {community.isMember
                                ? 'Rời cộng đồng'
                                : community.isPending
                                  ? 'Hủy yêu cầu tham gia'
                                  : community.isPrivate
                                    ? 'Xin tham gia'
                                    : 'Tham gia'}
                        </Button>
                    )}
                </div>
                {error && <FormMessage type="error" message={error} />}
            </Card>
            {isEditing && (
                <CommunityDialog
                    community={community}
                    rules={rules}
                    onClose={() => setIsEditing(false)}
                    onSave={async (input) => {
                        await communitiesApi.update(communityId, input);
                        setIsEditing(false);
                        setVersion((x) => x + 1);
                    }}
                />
            )}
            {community.canManage && (
                <CommunityMembers
                    communityId={communityId}
                    isOwner={community.isOwner}
                    onChanged={() => setVersion((x) => x + 1)}
                />
            )}
            {canRead ? (
                <NewComposer communityId={communityId} canManageCommunity={community.canManage} />
            ) : (
                <EmptyState
                    title="Đây là cộng đồng kín"
                    description={
                        community.isPending
                            ? 'Yêu cầu của bạn đang chờ người quản lý duyệt.'
                            : 'Chỉ thành viên đọc được bài viết. Hãy xin tham gia để xem.'
                    }
                />
            )}
        </>
    );
}
