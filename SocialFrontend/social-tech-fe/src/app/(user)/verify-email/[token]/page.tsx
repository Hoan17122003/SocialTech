'use client';

import Link from 'next/link';
import { useParams } from 'next/navigation';
import { useState } from 'react';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { ApiError } from '@/common/types/api';
import { usersApi } from '@/features/users/users-api';
import { Button } from '@/shared/ui/button';
import { Card } from '@/shared/ui/card';
import { FormMessage } from '@/shared/ui/form-message';

/** Waits for a click: mail programs open links by themselves, and the link works only once. */
export default function VerifyEmailPage() {
    const { token } = useParams<{ token: string }>();
    const [isSaving, setIsSaving] = useState(false);
    const [isVerified, setIsVerified] = useState(false);
    const [error, setError] = useState<string | null>(null);

    async function handleVerify() {
        setError(null);
        setIsSaving(true);
        try {
            await usersApi.verifyEmail(decodeURIComponent(token));
            setIsVerified(true);
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không xác minh được email. Vui lòng thử lại.');
        } finally {
            setIsSaving(false);
        }
    }

    return (
        <main className="page-shell flex min-h-screen items-center justify-center px-6 py-12">
            <Card className="w-full max-w-md space-y-5 text-center">
                <h1 className="text-2xl font-bold">Xác minh email</h1>
                {isVerified ? (
                    <FormMessage type="success" message="Email đã được xác minh. Bạn có thể đăng nhập." />
                ) : (
                    <Button type="button" className="w-full" disabled={isSaving} onClick={() => void handleVerify()}>
                        {isSaving ? 'Đang xác minh...' : 'Xác minh email của tôi'}
                    </Button>
                )}
                {error && <FormMessage type="error" message={error} />}
                <Link href={APP_ROUTES.login} className="block text-sm font-semibold text-[var(--accent)] hover:underline">
                    Về trang đăng nhập
                </Link>
            </Card>
        </main>
    );
}
