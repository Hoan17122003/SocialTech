'use client';

import { useRouter } from 'next/navigation';
import { useEffect, useState } from 'react';
import { ApiError } from '@/common/types/api';
import { articlesApi } from '@/features/articles/articles-api';
import { ArticleStateNote } from '@/features/articles/components/article-state-note';
import type { ArticleDetail, ArticleStatus } from '@/features/articles/contracts';
import { Button } from '@/shared/ui/button';
import { EmptyState } from '@/shared/ui/empty-state';
import { Input, Textarea } from '@/shared/ui/field';
import { FormMessage } from '@/shared/ui/form-message';
import { SectionShell } from '@/shared/ui/section-shell';

/** Edits an article of the user, and publishes a draft. */
export function ArticleEditForm({ articleId }: { articleId: number }) {
    const router = useRouter();
    const [article, setArticle] = useState<ArticleDetail | null>(null);
    const [title, setTitle] = useState('');
    const [content, setContent] = useState('');
    const [status, setStatus] = useState<ArticleStatus>('Published');
    const [files, setFiles] = useState<File[]>([]);
    const [error, setError] = useState<string | null>(null);
    const [isSaving, setIsSaving] = useState(false);

    useEffect(() => {
        let isMounted = true;
        articlesApi
            .getDetail(articleId)
            .then(({ data }) => {
                if (!isMounted || !data) return;
                setArticle(data);
                setTitle(data.title);
                setContent(data.content);
                // Waiting or rejected articles are meant to be published.
                setStatus(data.status === 'Draft' || data.status === 'HiddenByAuthor' ? data.status : 'Published');
            })
            .catch((cause) => {
                if (isMounted) setError(cause instanceof ApiError ? cause.message : 'Không tải được bài viết.');
            });
        return () => {
            isMounted = false;
        };
    }, [articleId]);

    if (!article) return error ? <EmptyState title="Không tải được bài viết" description={error} /> : null;
    if (!article.isPermissionEdit)
        return <EmptyState title="Không thể sửa" description="Chỉ tác giả mới sửa được bài viết này." />;

    async function handleSubmit(event: React.FormEvent) {
        event.preventDefault();
        setError(null);
        setIsSaving(true);
        try {
            await articlesApi.update(articleId, {
                title: title.trim(),
                content,
                status,
                // Without files the server keeps the ones it has.
                attachments: files.length > 0 ? files : undefined,
            });
            router.push(`/articles/${articleId}`);
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không lưu được bài viết. Vui lòng thử lại.');
            setIsSaving(false);
        }
    }

    return (
        <SectionShell eyebrow="Article Engine" title="Sửa bài viết" description="Nội dung đã đổi sẽ được kiểm duyệt lại trước khi mọi người thấy.">
            <ArticleStateNote article={article} />
            <form onSubmit={handleSubmit} className="mt-6 space-y-5 text-xs font-semibold">
                <label className="block space-y-1.5">
                    <span>Tiêu đề</span>
                    <Input required maxLength={255} value={title} onChange={(event) => setTitle(event.target.value)} />
                </label>
                <label className="block space-y-1.5">
                    <span>Nội dung</span>
                    <Textarea className="min-h-72" value={content} onChange={(event) => setContent(event.target.value)} />
                </label>
                <label className="block space-y-1.5">
                    <span>Trạng thái</span>
                    <select
                        value={status}
                        onChange={(event) => setStatus(event.target.value as ArticleStatus)}
                        className="w-full rounded-2xl border border-[var(--line)] bg-[var(--surface)] px-4 py-3 text-sm outline-none focus:border-[var(--accent)]"
                    >
                        <option value="Published">Đăng công khai</option>
                        <option value="Draft">Bản nháp</option>
                        <option value="HiddenByAuthor">Ẩn</option>
                    </select>
                </label>
                <label className="block space-y-1.5">
                    <span>Thay toàn bộ tệp đính kèm ({article.attachments.length} tệp hiện có, để trống nếu giữ nguyên)</span>
                    <input type="file" multiple className="block" onChange={(event) => setFiles([...(event.target.files ?? [])])} />
                </label>
                {error && <FormMessage type="error" message={error} />}
                <Button type="submit" disabled={isSaving || !title.trim()}>
                    {isSaving ? 'Đang lưu...' : 'Lưu'}
                </Button>
            </form>
        </SectionShell>
    );
}
