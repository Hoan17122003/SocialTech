import { useEffect, useState } from 'react';
import { communitiesApi, type Community } from '@/features/communities/communities-api';
import type { ArticleFormState } from '../types';
import { Card } from '@/shared/ui/card';
import { Input } from '@/shared/ui/field';

type Props = { form: ArticleFormState; setForm: React.Dispatch<React.SetStateAction<ArticleFormState>> };

export function MetadataCard({ form, setForm }: Props) {
    const [communities, setCommunities] = useState<Community[]>([]);
    const [hasError, setHasError] = useState(false);

    useEffect(() => {
        let isMounted = true;
        communitiesApi
            // shortcut: offers the 100 largest joined communities; add a search when someone is in more.
            .list({ page: 1, limit: 100, joined: true })
            .then(({ data }) => {
                if (isMounted) setCommunities(data ?? []);
            })
            .catch((cause) => {
                console.error('Failed to load the joined communities:', cause);
                if (isMounted) setHasError(true);
            });
        return () => {
            isMounted = false;
        };
    }, []);

    return <Card className="space-y-4 rounded-[2rem] p-6 border border-[var(--line)] bg-[var(--surface)] shadow-[var(--shadow)]">
        <h3 className="text-lg font-bold text-[var(--foreground)]">Thông tin bài viết</h3>
        <div className="grid gap-4">
            <label className="space-y-1.5 text-xs font-semibold text-[var(--foreground)]">Tiêu đề bài viết
                <Input placeholder="Ví dụ: Hướng dẫn Next.js toàn tập" value={form.title} onChange={(event) => setForm((previous) => ({ ...previous, title: event.target.value }))} required />
            </label>
            <div className="grid gap-4 sm:grid-cols-2">
                <label className="space-y-1.5 text-xs font-semibold text-[var(--foreground)]">Đăng vào
                    <select value={form.comunityId} onChange={(event) => setForm((previous) => ({ ...previous, comunityId: event.target.value }))} className="w-full rounded-2xl border border-[var(--line)] bg-[var(--surface)] px-4 py-3 text-sm text-[var(--foreground)] outline-none focus:border-[var(--accent)]">
                        <option value="">Trang của tôi</option>
                        {communities.map((community) => <option key={community.id} value={community.id}>{community.name}</option>)}
                    </select>
                    {hasError && <span role="alert" className="block text-rose-500">Không tải được cộng đồng của bạn.</span>}
                </label>
                <label className="space-y-1.5 text-xs font-semibold text-[var(--foreground)]">Trạng thái
                    <select value={form.articleStatus} onChange={(event) => setForm((previous) => ({ ...previous, articleStatus: event.target.value as ArticleFormState['articleStatus'] }))} className="w-full rounded-2xl border border-[var(--line)] bg-[var(--surface)] px-4 py-3 text-sm text-[var(--foreground)] outline-none focus:border-[var(--accent)]">
                        <option value="Published">Published</option><option value="Draft">Draft</option>
                    </select>
                </label>
            </div>
        </div>
    </Card>;
}
