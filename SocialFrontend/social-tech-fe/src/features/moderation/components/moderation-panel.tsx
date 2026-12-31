'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { ApiError } from '@/common/types/api';
import { formatDateTime } from '@/common/utils/format-date';
import { LOCKED, PENDING_REVIEW, REMOVED } from '@/features/articles/contracts';
import { moderationApi, type ModerationAction, type ModerationItem } from '@/features/moderation/moderation-api';
import { Button } from '@/shared/ui/button';
import { EmptyState } from '@/shared/ui/empty-state';
import { Input } from '@/shared/ui/field';
import { FormMessage } from '@/shared/ui/form-message';
import { SectionShell } from '@/shared/ui/section-shell';

const STATUS_NAMES: Record<string, string> = {
    Published: 'Đang hiển thị',
    HiddenByAuthor: 'Tác giả đang ẩn',
    [LOCKED]: 'Đã khóa',
    [PENDING_REVIEW]: 'Đang chờ kiểm tra tự động',
    [REMOVED]: 'Đã bị gỡ',
};

/** The decisions the server accepts in this state. */
function getActions(status: string): [ModerationAction, string][] {
    if (status === REMOVED) return [['Restore', 'Khôi phục'], ['Keep', 'Giữ quyết định gỡ']];
    const actions: [ModerationAction, string][] = [['Keep', 'Không vi phạm'], ['Remove', 'Gỡ']];
    if (status === 'Published') actions.push(['Lock', 'Khóa']);
    if (status === LOCKED) actions.push(['Restore', 'Mở khóa']);
    if (status === PENDING_REVIEW) actions.push(['Restore', 'Duyệt ngay']);
    return actions;
}

export function ModerationPanel() {
    const [items, setItems] = useState<ModerationItem[] | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [attempt, setAttempt] = useState(0);

    useEffect(() => {
        let isMounted = true;
        moderationApi
            .getQueue()
            .then((response) => {
                if (!isMounted) return;
                setItems(response.data ?? []);
                setError(null);
            })
            .catch((cause) => {
                if (isMounted) setError(cause instanceof ApiError ? cause.message : 'Không tải được hàng đợi.');
            });
        return () => {
            isMounted = false;
        };
    }, [attempt]);

    const reload = () => setAttempt((x) => x + 1);

    return (
        <SectionShell
            eyebrow="Moderation"
            title="Kiểm duyệt nội dung"
            description="Báo cáo của người đọc và khiếu nại của tác giả, cũ nhất ở trên. Nội dung của chính bạn không hiện ở đây."
        >
            <div className="mb-4 flex justify-end">
                <Button type="button" variant="secondary" className="px-4 py-2" onClick={reload}>
                    Tải lại
                </Button>
            </div>
            {error && <FormMessage type="error" message={error} />}
            {items?.length === 0 && <EmptyState title="Không còn gì chờ xử lý" description="Báo cáo và khiếu nại mới sẽ hiện ở đây." />}
            <div className="space-y-5">
                {items?.map((item) => (
                    <ModerationCard
                        // A newer version is a different thing to decide about.
                        key={`${item.articleId}-${item.commentId}-${item.updatedAtUtc}`}
                        item={item}
                        onDecided={reload}
                    />
                ))}
            </div>
        </SectionShell>
    );
}

function ModerationCard({ item, onDecided }: { item: ModerationItem; onDecided: () => void }) {
    const [note, setNote] = useState('');
    const [isSaving, setIsSaving] = useState(false);
    const [error, setError] = useState<string | null>(null);

    async function decide(action: ModerationAction) {
        setError(null);
        setIsSaving(true);
        try {
            await moderationApi.decide(item, action, note.trim());
            onDecided();
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không lưu được quyết định. Vui lòng thử lại.');
        } finally {
            setIsSaving(false);
        }
    }

    return (
        <article className="space-y-3 rounded-3xl border border-[var(--line)] bg-[var(--surface)] p-5 text-sm">
            <header className="flex flex-wrap items-center justify-between gap-2 text-xs text-[var(--muted)]">
                <span>
                    {item.commentId ? 'Bình luận' : 'Bài viết'} của{' '}
                    <Link href={`/profile/${item.authorPublicId}`} className="font-bold text-[var(--foreground)] hover:underline">
                        {item.authorName}
                    </Link>
                </span>
                <span className="font-bold">{STATUS_NAMES[item.status] ?? item.status}</span>
            </header>
            <h3 className="font-bold">{item.commentId ? `Trong bài: ${item.title}` : item.title}</h3>
            <p className="max-h-60 overflow-y-auto whitespace-pre-wrap rounded-2xl bg-[var(--background-soft)] p-3">{item.content}</p>
            {item.attachments.length > 0 && (
                <p className="flex flex-wrap gap-3 text-xs">
                    {item.attachments.map((attachment, index) => (
                        <a key={attachment} href={attachment} target="_blank" rel="noreferrer" className="text-[var(--accent)] hover:underline">
                            📎 Tệp {index + 1}
                        </a>
                    ))}
                </p>
            )}
            {item.moderationNote && <p className="text-xs text-amber-500">Lý do đã gỡ: {item.moderationNote}</p>}
            <ul className="space-y-1 border-l-2 border-[var(--line)] pl-3 text-xs">
                {item.reports.map((report, index) => (
                    <li key={index}>
                        <b>{report.kind === 'Appeal' ? 'Khiếu nại' : report.reason}</b>
                        {report.details && `: ${report.details}`}{' '}
                        <span className="text-[var(--muted)]">
                            ({report.reporterName}, {formatDateTime(report.createdAtUtc)})
                        </span>
                    </li>
                ))}
            </ul>
            <Input
                aria-label="Lý do gửi cho tác giả"
                placeholder="Lý do gửi cho tác giả (không bắt buộc)"
                maxLength={500}
                value={note}
                onChange={(event) => setNote(event.target.value)}
            />
            {error && <FormMessage type="error" message={error} />}
            <div className="flex flex-wrap gap-2">
                {getActions(item.status).map(([action, label]) => (
                    <Button
                        key={action}
                        type="button"
                        variant={action === 'Remove' ? 'primary' : 'secondary'}
                        className="px-4 py-2"
                        disabled={isSaving}
                        onClick={() => void decide(action)}
                    >
                        {label}
                    </Button>
                ))}
            </div>
        </article>
    );
}
