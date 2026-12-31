'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { useDebouncedValue } from '@/shared/hooks/use-debounced-value';
import { Button } from '@/shared/ui/button';
import { Input } from '@/shared/ui/field';
import { SectionShell } from '@/shared/ui/section-shell';
import { communitiesApi, type Community } from '../communities-api';
import { CommunityDialog } from './community-dialog';

const PAGE_SIZE = 20;

/** All communities, with a search and a form for a new one. */
export function CommunityList() {
    const router = useRouter();
    const [text, setText] = useState('');
    const searchText = useDebouncedValue(text.trim(), 300);
    const [isCreating, setIsCreating] = useState(false);

    return (
        <SectionShell
            eyebrow=""
            title="Cộng đồng"
            description="Tham gia để đăng bài và trò chuyện cùng mọi người trong cộng đồng."
        >
            <div className="flex flex-wrap gap-3">
                <Input
                    type="search"
                    aria-label="Tìm cộng đồng"
                    placeholder="Tìm cộng đồng…"
                    maxLength={100}
                    value={text}
                    onChange={(event) => setText(event.target.value)}
                    className="min-w-0 flex-1"
                />
                <Button type="button" onClick={() => setIsCreating(true)}>
                    Tạo cộng đồng
                </Button>
            </div>
            <Results key={searchText} text={searchText} />
            {isCreating && (
                <CommunityDialog
                    onClose={() => setIsCreating(false)}
                    onSave={async (input) => {
                        const { data } = await communitiesApi.create(input);
                        router.push(`${APP_ROUTES.communities}/${data}`);
                    }}
                />
            )}
        </SectionShell>
    );
}

function Results({ text }: { text: string }) {
    const [communities, setCommunities] = useState<Community[] | null>(null);
    // An object, so that asking for the same page again after a failure loads it.
    const [page, setPage] = useState({ number: 1 });
    const [hasMore, setHasMore] = useState(false);
    const [hasError, setHasError] = useState(false);

    useEffect(() => {
        let isMounted = true;
        communitiesApi
            .list({ page: page.number, limit: PAGE_SIZE, text: text || undefined })
            .then(({ data }) => {
                if (!isMounted) return;
                const items = data ?? [];
                setCommunities((current) => [
                    ...(current ?? []),
                    ...items.filter((x) => !current?.some((y) => y.id === x.id)),
                ]);
                setHasMore(items.length === PAGE_SIZE);
                setHasError(false);
            })
            .catch((cause) => {
                console.error('Failed to load communities:', cause);
                if (isMounted) setHasError(true);
            });
        return () => {
            isMounted = false;
        };
    }, [page, text]);

    return (
        <div className="mt-6 space-y-3">
            {communities?.map((community) => (
                <Link
                    key={community.id}
                    href={`${APP_ROUTES.communities}/${community.id}`}
                    className="block rounded-2xl border border-[var(--line)] bg-[var(--background-soft)] p-5 transition hover:border-[var(--accent)]"
                >
                    <p className="flex flex-wrap items-baseline justify-between gap-2">
                        <span className="min-w-0 break-words font-bold">{community.name}</span>
                        <span className="text-xs text-[var(--muted)]">
                            {community.isPrivate && 'Kín · '}
                            {community.memberCount} thành viên
                            {community.isMember && ' · Đã tham gia'}
                            {community.isPending && ' · Đang chờ duyệt'}
                        </span>
                    </p>
                    {community.description && (
                        <p className="mt-2 line-clamp-2 text-sm text-[var(--muted)]">{community.description}</p>
                    )}
                </Link>
            ))}
            {communities?.length === 0 && (
                <p className="py-6 text-center text-sm text-[var(--muted)]">
                    {text ? 'Không tìm thấy cộng đồng nào.' : 'Chưa có cộng đồng nào.'}
                </p>
            )}
            {hasError && (
                <p role="alert" className="text-center text-sm text-rose-500">
                    Không tải được cộng đồng.{' '}
                    <button
                        type="button"
                        className="cursor-pointer font-bold underline"
                        onClick={() => setPage({ ...page })}
                    >
                        Thử lại
                    </button>
                </p>
            )}
            {hasMore && !hasError && (
                <Button
                    type="button"
                    variant="secondary"
                    className="mx-auto flex px-5 py-2"
                    onClick={() => setPage({ number: page.number + 1 })}
                >
                    Xem thêm
                </Button>
            )}
        </div>
    );
}
