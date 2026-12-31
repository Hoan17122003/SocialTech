'use client';

import { useState } from 'react';
import { ContentDialog } from '@/features/moderation/components/content-dialog';
import { EditCommentDialog } from './edit-comment-dialog';
import type { ArticleComment } from './use-article-comments';

type Props = {
    comment: ArticleComment;
    isLocked: boolean;
    onReply: () => void;
    onResubmit: (id: ArticleComment['id'], body: string) => Promise<void>;
};

/** The line under a comment: its state for the author, and what the reader can do with it. */
export function CommentActions({ comment, isLocked, onReply, onResubmit }: Props) {
    const [dialog, setDialog] = useState<'report' | 'appeal' | 'edit' | null>(null);
    const [isAppealed, setIsAppealed] = useState(false);
    const buttonClass = 'cursor-pointer hover:text-[var(--accent)]';

    if (comment.isPending) {
        return <p className="mt-2 text-[11px] font-semibold text-amber-500">Đang kiểm duyệt · chỉ bạn thấy</p>;
    }

    return (
        <div className="mt-2 text-[11px] font-semibold text-[var(--muted)]">
            {comment.isRemoved ? (
                <p className="text-amber-500">
                    Đã bị gỡ · chỉ bạn thấy{comment.moderationNote && `. Lý do: ${comment.moderationNote}`}{' '}
                    {comment.canResubmit && !isLocked && (
                        <button type="button" className="mr-3 cursor-pointer underline" onClick={() => setDialog('edit')}>
                            Sửa và gửi lại
                        </button>
                    )}
                    {isAppealed
                        ? 'Đã gửi khiếu nại.'
                        : comment.canAppeal && (
                              <button type="button" className="cursor-pointer underline" onClick={() => setDialog('appeal')}>
                                  Khiếu nại
                              </button>
                          )}
                </p>
            ) : (
                <p className="flex gap-4">
                    {!isLocked && (
                        <button type="button" className={buttonClass} onClick={onReply}>
                            Trả lời
                        </button>
                    )}
                    {!comment.isOwn && (
                        <button type="button" className={buttonClass} onClick={() => setDialog('report')}>
                            Báo cáo
                        </button>
                    )}
                </p>
            )}
            {dialog === 'edit' && (
                <EditCommentDialog
                    content={comment.content}
                    onClose={() => setDialog(null)}
                    onSubmit={(body) => onResubmit(comment.id, body)}
                />
            )}
            {dialog && dialog !== 'edit' && (
                <ContentDialog
                    kind={dialog}
                    target={{ commentId: Number(comment.id) }}
                    onClose={() => setDialog(null)}
                    onSent={() => setIsAppealed(dialog === 'appeal')}
                />
            )}
        </div>
    );
}
