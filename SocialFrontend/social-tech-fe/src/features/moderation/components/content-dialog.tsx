'use client';

import { useState } from 'react';
import { ApiError } from '@/common/types/api';
import { moderationApi, type ContentTarget } from '@/features/moderation/moderation-api';
import { Button } from '@/shared/ui/button';
import { Dialog } from '@/shared/ui/dialog';
import { Textarea } from '@/shared/ui/field';
import { FormMessage } from '@/shared/ui/form-message';

const REASONS = ['Spam hoặc lừa đảo', 'Quấy rối, xúc phạm', 'Thông tin sai sự thật', 'Nội dung phản cảm', 'Lý do khác'];

type Props = {
    kind: 'report' | 'appeal';
    target: ContentTarget;
    onClose: () => void;
    onSent?: () => void;
};

/** Reports someone else's content, or asks a person to look at the removal of one's own. */
export function ContentDialog({ kind, target, onClose, onSent }: Props) {
    const [reason, setReason] = useState(REASONS[0]);
    const [details, setDetails] = useState('');
    const [isSending, setIsSending] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [result, setResult] = useState<string | null>(null);
    const isAppeal = kind === 'appeal';

    async function handleSubmit(event: React.FormEvent) {
        event.preventDefault();
        setError(null);
        setIsSending(true);
        try {
            const response = await (isAppeal
                ? moderationApi.appeal(target, details.trim())
                : moderationApi.report(target, reason, details.trim()));
            setResult(response.message);
            onSent?.();
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không gửi được. Vui lòng thử lại.');
        } finally {
            setIsSending(false);
        }
    }

    return (
        <Dialog title={isAppeal ? 'Khiếu nại quyết định gỡ' : 'Báo cáo vi phạm'} onClose={onClose}>
            {result ? (
                <div className="space-y-4">
                    <FormMessage type="success" message={result} />
                    <Button type="button" className="w-full" onClick={onClose}>
                        Đóng
                    </Button>
                </div>
            ) : (
                <form onSubmit={handleSubmit} className="space-y-4">
                    {!isAppeal && (
                        <fieldset className="space-y-2 text-sm">
                            <legend className="mb-2 text-xs text-[var(--muted)]">Nội dung này có vấn đề gì?</legend>
                            {REASONS.map((x) => (
                                <label key={x} className="flex cursor-pointer items-center gap-2">
                                    <input type="radio" name="reason" checked={reason === x} onChange={() => setReason(x)} />
                                    {x}
                                </label>
                            ))}
                        </fieldset>
                    )}
                    <Textarea
                        aria-label={isAppeal ? 'Lý do khiếu nại' : 'Chi tiết'}
                        placeholder={isAppeal ? 'Vì sao nội dung này không vi phạm?' : 'Chi tiết thêm (không bắt buộc)'}
                        required={isAppeal}
                        maxLength={2000}
                        value={details}
                        onChange={(event) => setDetails(event.target.value)}
                    />
                    {error && <FormMessage type="error" message={error} />}
                    <Button type="submit" className="w-full" disabled={isSending || (isAppeal && !details.trim())}>
                        {isSending ? 'Đang gửi...' : 'Gửi'}
                    </Button>
                </form>
            )}
        </Dialog>
    );
}
