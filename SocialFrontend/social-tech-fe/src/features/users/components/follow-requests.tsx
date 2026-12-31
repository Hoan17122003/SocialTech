'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { ApiError } from '@/common/types/api';
import type { UserSummary } from '@/features/users/contracts';
import { usersApi } from '@/features/users/users-api';
import { Button } from '@/shared/ui/button';
import { FormMessage } from '@/shared/ui/form-message';

/** People waiting for the owner of a private account to let them in. Shows nothing when there are none. */
export function FollowRequests({ onAccepted }: { onAccepted: () => void }) {
    const [people, setPeople] = useState<UserSummary[]>([]);
    const [error, setError] = useState<string | null>(null);
    const [savingId, setSavingId] = useState<string | null>(null);

    useEffect(() => {
        let isMounted = true;
        usersApi
            .getFollowRequests()
            .then(({ data }) => {
                if (isMounted) setPeople(data ?? []);
            })
            .catch((cause) => {
                console.error('Failed to load follow requests:', cause);
                if (isMounted) setError('Không tải được yêu cầu theo dõi.');
            });
        return () => {
            isMounted = false;
        };
    }, []);

    async function answer(person: UserSummary, isAccepted: boolean) {
        setError(null);
        setSavingId(person.publicId);
        try {
            await usersApi.answerFollowRequest(person.publicId, isAccepted);
            setPeople((current) => current.filter((x) => x.publicId !== person.publicId));
            if (isAccepted) onAccepted();
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không lưu được. Vui lòng thử lại.');
        } finally {
            setSavingId(null);
        }
    }

    if (people.length === 0 && !error) return null;

    return (
        <section className="space-y-3 rounded-[2rem] border border-[var(--line)] bg-[var(--surface)] p-6 shadow-[var(--shadow)]">
            <h3 className="font-bold">Yêu cầu theo dõi</h3>
            {error && <FormMessage type="error" message={error} />}
            <ul className="space-y-2">
                {people.map((person) => (
                    <li key={person.publicId} className="flex flex-wrap items-center gap-2 text-sm">
                        <Link href={`/profile/${person.publicId}`} className="mr-auto font-semibold hover:underline">
                            {person.displayName}
                        </Link>
                        <Button type="button" className="px-4 py-1.5" disabled={savingId === person.publicId} onClick={() => void answer(person, true)}>
                            Đồng ý
                        </Button>
                        <Button
                            type="button"
                            variant="secondary"
                            className="px-4 py-1.5"
                            disabled={savingId === person.publicId}
                            onClick={() => void answer(person, false)}
                        >
                            Từ chối
                        </Button>
                    </li>
                ))}
            </ul>
        </section>
    );
}
