'use client';

import { useState } from 'react';
import { ApiError } from '@/common/types/api';
import { Button } from '@/shared/ui/button';
import { Dialog } from '@/shared/ui/dialog';
import { Textarea } from '@/shared/ui/field';
import { FormMessage } from '@/shared/ui/form-message';

type Props = {
    content: string;
    onClose: () => void;
    onSubmit: (body: string) => Promise<void>;
};

/** Changes a rejected comment and sends it to the check again. */
export function EditCommentDialog({ content, onClose, onSubmit }: Props) {
    const [body, setBody] = useState(content);
    const [isSending, setIsSending] = useState(false);
    const [error, setError] = useState<string | null>(null);

    async function handleSubmit(event: React.FormEvent) {
        event.preventDefault();
        setError(null);
        setIsSending(true);
        try {
            await onSubmit(body.trim());
            onClose();
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không gửi được. Vui lòng thử lại.');
            setIsSending(false);
        }
    }

    return (
        <Dialog title="Sửa bình luận" onClose={onClose}>
            <form onSubmit={handleSubmit} className="space-y-4">
                <Textarea
                    aria-label="Nội dung bình luận"
                    maxLength={5000}
                    value={body}
                    onChange={(event) => setBody(event.target.value)}
                />
                {error && <FormMessage type="error" message={error} />}
                <Button
                    type="submit"
                    className="w-full"
                    disabled={isSending || !body.trim() || body.trim() === content}
                >
                    {isSending ? 'Đang gửi...' : 'Gửi lại để kiểm duyệt'}
                </Button>
            </form>
        </Dialog>
    );
}
