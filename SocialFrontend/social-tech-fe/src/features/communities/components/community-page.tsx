'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { ApiError } from '@/common/types/api';
import { NewComposer } from '@/features/articles/components/news/news-composer';
import { Button } from '@/shared/ui/button';
import { Card } from '@/shared/ui/card';
import { EmptyState } from '@/shared/ui/empty-state';
import { FormMessage } from '@/shared/ui/form-message';
import { communitiesApi, type Community } from '../communities-api';

/** One community: what it is about, joining and leaving, and its articles. */
export function CommunityPage({ communityId }: { communityId: number }) {
    const [community, setCommunity] = useState<Community | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [isSaving, setIsSaving] = useState(false);

    useEffect(() => {
        let isMounted = true;
        communitiesApi
            .get(communityId)
            .then(({ data }) => {
                if (isMounted) setCommunity(data);
            })
            .catch((cause) => {
                if (isMounted) setError(cause instanceof ApiError ? cause.message : 'Không tải được cộng đồng.');
            });
        return () => {
            isMounted = false;
        };
    }, [communityId]);

    if (!community) return error ? <EmptyState title="Không tải được cộng đồng" description={error} /> : null;

    async function toggleMembership(current: Community) {
        const isMember = !current.isMember;
        setError(null);
        setIsSaving(true);
        try {
            await communitiesApi.setMember(communityId, isMember);
            setCommunity({ ...current, isMember, memberCount: current.memberCount + (isMember ? 1 : -1) });
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không lưu được. Vui lòng thử lại.');
        } finally {
            setIsSaving(false);
        }
    }

    return (
        <>
            <Card className="space-y-4">
                <div>
                    <h1 className="break-words text-3xl font-semibold">{community.name}</h1>
                    <p className="mt-1 text-sm text-[var(--muted)]">{community.memberCount} thành viên</p>
                </div>
                {community.description && (
                    <p className="whitespace-pre-wrap break-words text-sm leading-7">{community.description}</p>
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
                        <span className="text-sm text-[var(--muted)]">Bạn là người tạo cộng đồng này</span>
                    ) : (
                        <Button
                            type="button"
                            variant={community.isMember ? 'secondary' : 'primary'}
                            disabled={isSaving}
                            onClick={() => void toggleMembership(community)}
                        >
                            {community.isMember ? 'Rời cộng đồng' : 'Tham gia'}
                        </Button>
                    )}
                </div>
                {error && <FormMessage type="error" message={error} />}
            </Card>
            <NewComposer communityId={communityId} />
        </>
    );
}
