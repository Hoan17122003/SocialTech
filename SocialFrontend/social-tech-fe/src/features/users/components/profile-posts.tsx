'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { formatDateTime } from '@/common/utils/format-date';
import { articlesApi } from '@/features/articles/articles-api';
import { getPlainText } from '@/features/articles/components/news/news-composer/utils/article.utils';
import type { BasicArticle } from '@/features/articles/contracts';
import { Button } from '@/shared/ui/button';

const PAGE_SIZE = 10;

const STATUS_NAMES: Record<string, string> = {
    Draft: 'Bản nháp',
    HiddenByAuthor: 'Đang ẩn',
    PendingReview: 'Đang kiểm duyệt',
    RemovedByModerator: 'Đã bị gỡ',
    Locked: 'Đã khóa',
};

/** Articles of one person; the owner also gets the ones others cannot see. */
export function ProfilePosts({ authorPublicId, isOwner }: { authorPublicId: string; isOwner: boolean }) {
    const [articles, setArticles] = useState<BasicArticle[] | null>(null);
    const [hasMore, setHasMore] = useState(false);
    const [before, setBefore] = useState<number | undefined>(undefined);
    const [hasError, setHasError] = useState(false);
    const [attempt, setAttempt] = useState(0);

    useEffect(() => {
        let isMounted = true;
        articlesApi
            .list(isOwner ? 'Own' : 'Author', { limit: PAGE_SIZE, before, author: isOwner ? undefined : authorPublicId })
            .then(({ data }) => {
                if (!isMounted) return;
                const items = data ?? [];
                setArticles((current) => (before ? [...(current ?? []), ...items.filter((x) => !current?.some((y) => y.id === x.id))] : items));
                setHasMore(items.length === PAGE_SIZE);
                setHasError(false);
            })
            .catch((cause) => {
                console.error('Failed to load the articles of the profile:', cause);
                if (isMounted) setHasError(true);
            });
        return () => {
            isMounted = false;
        };
    }, [attempt, authorPublicId, before, isOwner]);

    return (
        <div className="grid gap-4">
            {articles?.map((article) => (
                <Link
                    key={article.id}
                    href={article.status === 'Draft' ? `/article/${article.id}/update` : `/articles/${article.id}`}
                    className="group block rounded-2xl border border-[var(--line)] bg-[var(--background-soft)] p-5 transition-all duration-300 hover:border-[var(--accent)]/30 hover:shadow-md"
                >
                    <div className="flex items-start justify-between gap-4">
                        <h4 className="font-bold text-[var(--foreground)] transition-colors group-hover:text-[var(--accent)]">
                            {article.title}
                        </h4>
                        <span className="shrink-0 rounded-full border border-[var(--line)] bg-[var(--surface)] px-2 py-0.5 text-xs text-[var(--muted)]">
                            {formatDateTime(article.createDate)}
                        </span>
                    </div>
                    {article.status && STATUS_NAMES[article.status] && (
                        <p className="mt-1 text-[11px] font-bold text-amber-500">{STATUS_NAMES[article.status]}</p>
                    )}
                    <p className="mt-2.5 line-clamp-3 text-sm leading-6 text-[var(--muted)]">{getPlainText(article.content)}</p>
                </Link>
            ))}
            {articles?.length === 0 && (
                <p className="py-6 text-center text-sm text-[var(--muted)]">Chưa có bài viết nào được đăng tải.</p>
            )}
            {hasError && (
                <p role="alert" className="text-center text-sm text-rose-500">
                    Không tải được bài viết.{' '}
                    <button type="button" className="cursor-pointer font-bold underline" onClick={() => setAttempt((x) => x + 1)}>
                        Thử lại
                    </button>
                </p>
            )}
            {hasMore && !hasError && (
                <Button type="button" variant="secondary" className="mx-auto px-5 py-2" onClick={() => setBefore(articles?.at(-1)?.id)}>
                    Xem thêm
                </Button>
            )}
        </div>
    );
}
