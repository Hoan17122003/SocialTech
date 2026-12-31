'use client';

import { useState } from 'react';
import { ApiError } from '@/common/types/api';
import { Button } from '@/shared/ui/button';
import { Dialog } from '@/shared/ui/dialog';
import { Input, Textarea } from '@/shared/ui/field';
import { FormMessage } from '@/shared/ui/form-message';
import type { Community, CommunityInput } from '../communities-api';

type CommunityDialogProps = {
    /** Missing for a new one. */
    community?: Community;
    rules?: string[];
    onSave: (input: CommunityInput) => Promise<void>;
    onClose: () => void;
};

/** Form for a new community or for changing an existing one. */
export function CommunityDialog({ community, rules, onSave, onClose }: CommunityDialogProps) {
    const [name, setName] = useState(community?.name ?? '');
    const [description, setDescription] = useState(community?.description ?? '');
    const [rulesText, setRulesText] = useState(rules?.join('\n') ?? '');
    const [isPrivate, setIsPrivate] = useState(community?.isPrivate ?? false);
    const [isSaving, setIsSaving] = useState(false);
    const [error, setError] = useState<string | null>(null);

    async function handleSubmit(event: React.FormEvent) {
        event.preventDefault();
        if (
            community &&
            isPrivate &&
            !community.isPrivate &&
            !window.confirm('Chuyển thành cộng đồng kín? Bạn sẽ không thể chuyển lại thành công khai.')
        )
            return;
        setError(null);
        setIsSaving(true);
        try {
            await onSave({ name: name.trim(), description: description.trim(), isPrivate, rules: rulesText.split('\n') });
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không lưu được. Vui lòng thử lại.');
            setIsSaving(false);
        }
    }

    return (
        <Dialog title={community ? 'Sửa cộng đồng' : 'Tạo cộng đồng'} onClose={onClose}>
            <form onSubmit={handleSubmit} className="space-y-4 text-xs font-semibold">
                <label className="block space-y-1.5">
                    <span>Tên</span>
                    <Input
                        required
                        minLength={3}
                        maxLength={120}
                        value={name}
                        onChange={(event) => setName(event.target.value)}
                    />
                </label>
                <label className="block space-y-1.5">
                    <span>Mô tả (không bắt buộc)</span>
                    <Textarea
                        maxLength={1000}
                        value={description}
                        onChange={(event) => setDescription(event.target.value)}
                    />
                </label>
                <label className="block space-y-1.5">
                    <span>Nội quy (mỗi dòng một điều, tối đa 20 điều)</span>
                    <Textarea value={rulesText} onChange={(event) => setRulesText(event.target.value)} />
                </label>
                <label className="flex items-start gap-3">
                    <input
                        type="checkbox"
                        className="mt-0.5"
                        checked={isPrivate}
                        disabled={community?.isPrivate}
                        onChange={(event) => setIsPrivate(event.target.checked)}
                    />
                    <span>
                        Cộng đồng kín
                        <span className="mt-1 block font-normal text-[var(--muted)]">
                            Chỉ thành viên đọc được bài, và bạn duyệt người tham gia. Không thể chuyển lại thành công khai.
                        </span>
                    </span>
                </label>
                {error && <FormMessage type="error" message={error} />}
                <Button type="submit" className="w-full" disabled={isSaving || name.trim().length < 3}>
                    {isSaving ? 'Đang lưu...' : community ? 'Lưu' : 'Tạo'}
                </Button>
            </form>
        </Dialog>
    );
}
