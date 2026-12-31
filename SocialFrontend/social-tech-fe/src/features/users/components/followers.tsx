'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { ApiError } from '@/common/types/api';
import type { UserSummary } from '@/features/users/contracts';
import { usersApi } from '@/features/users/users-api';
import { Button } from '@/shared/ui/button';
import { FormMessage } from '@/shared/ui/form-message';

const PAGE_SIZE = 20;

/** The user's own followers, who can be removed. Give it a new key when someone was added. */
export function Followers({ onRemoved }: { onRemoved: () => void }) {
    const [people, setPeople] = useState<UserSummary[]>([]);
    const [page, setPage] = useState({ number: 1 });
    const [hasMore, setHasMore] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [savingId, setSavingId] = useState<string | null>(null);

    useEffect(() => {
        let isMounted = true;
        usersApi
            .getFollowers(page.number, PAGE_SIZE)
            .then(({ data }) => {
                if (!isMounted) return;
                const items = data ?? [];
                setPeople((current) => [
                    ...current,
                    ...items.filter((x) => !current.some((y) => y.publicId === x.publicId)),
                ]);
                setHasMore(items.length === PAGE_SIZE);
                setError(null);
            })
            .catch((cause) => {
                console.error('Failed to load the followers:', cause);
                if (!isMounted) return;
                setError('Không tải được người theo dõi.');
                setHasMore(true);
            });
        return () => {
            isMounted = false;
        };
    }, [page]);

    async function remove(person: UserSummary) {
        if (!window.confirm(`Gỡ ${person.displayName} khỏi người theo dõi?`)) return;
        setError(null);
        setSavingId(person.publicId);
        try {
            await usersApi.removeFollower(person.publicId);
            setPeople((current) => current.filter((x) => x.publicId !== person.publicId));
            onRemoved();
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không gỡ được. Vui lòng thử lại.');
        } finally {
            setSavingId(null);
        }
    }

    if (people.length === 0 && !error) return null;

    return (
        <section className="space-y-3 rounded-[2rem] border border-[var(--line)] bg-[var(--surface)] p-6 shadow-[var(--shadow)]">
            <h3 className="font-bold">Người theo dõi</h3>
            {error && <FormMessage type="error" message={error} />}
            <ul className="max-h-80 space-y-2 overflow-y-auto">
                {people.map((person) => (
                    <li key={person.publicId} className="flex items-center gap-2 text-sm">
                        <Link
                            href={`/profile/${person.publicId}`}
                            className="mr-auto min-w-0 truncate font-semibold hover:underline"
                        >
                            {person.displayName}
                        </Link>
                        <Button
                            type="button"
                            variant="secondary"
                            className="px-4 py-1.5"
                            aria-label={`Gỡ ${person.displayName}`}
                            disabled={savingId === person.publicId}
                            onClick={() => void remove(person)}
                        >
                            Gỡ
                        </Button>
                    </li>
                ))}
            </ul>
            {hasMore && (
                <button
                    type="button"
                    // Counted from what is shown, because removing someone moves the others forward.
                    onClick={() => setPage({ number: Math.floor(people.length / PAGE_SIZE) + 1 })}
                    className="w-full cursor-pointer py-1 text-xs font-bold text-[var(--accent)] hover:underline"
                >
                    {error ? 'Thử lại' : 'Xem thêm'}
                </button>
            )}
        </section>
    );
}
