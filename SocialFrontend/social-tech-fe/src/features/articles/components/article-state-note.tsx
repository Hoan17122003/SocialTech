'use client';

import Link from 'next/link';
import { useState } from 'react';
import { ContentDialog } from '@/features/moderation/components/content-dialog';
import { LOCKED, PENDING_REVIEW, REMOVED, type ArticleDetail } from '@/features/articles/contracts';

const NOTES: Record<string, string> = {
    Draft: 'Bản nháp · chỉ bạn thấy bài này',
    HiddenByAuthor: 'Đang ẩn · chỉ bạn thấy bài này',
    [PENDING_REVIEW]: 'Đang kiểm duyệt · chỉ bạn thấy bài này',
    [REMOVED]: 'Bài viết đã bị gỡ · chỉ bạn thấy bài này',
    [LOCKED]: 'Bài viết đã bị khóa',
};

/** Tells why others cannot see or discuss the article, and what its author can do about it. */
export function ArticleStateNote({ article }: { article: ArticleDetail }) {
    const [isAppealing, setIsAppealing] = useState(false);
    const [isAppealed, setIsAppealed] = useState(false);
    const note = article.status && NOTES[article.status];
    if (!note) return null;

    return (
        <div className="mt-3 rounded-2xl border border-amber-500/30 bg-amber-500/5 px-4 py-3 text-xs">
            <p className="font-bold text-amber-500">{note}</p>
            {article.moderationNote && <p className="mt-1 text-[var(--foreground)]">Lý do: {article.moderationNote}</p>}
            {article.status === REMOVED && article.canAppeal && (
                <p className="mt-2 flex gap-4 font-bold text-[var(--accent)]">
                    <Link href={`/article/${article.id}/update`} className="hover:underline">
                        Sửa và gửi lại
                    </Link>
                    {isAppealed ? (
                        <span className="text-[var(--muted)]">Đã gửi khiếu nại</span>
                    ) : (
                        <button type="button" className="cursor-pointer hover:underline" onClick={() => setIsAppealing(true)}>
                            Khiếu nại
                        </button>
                    )}
                </p>
            )}
            {isAppealing && (
                <ContentDialog
                    kind="appeal"
                    target={{ articleId: article.id }}
                    onClose={() => setIsAppealing(false)}
                    onSent={() => setIsAppealed(true)}
                />
            )}
        </div>
    );
}
