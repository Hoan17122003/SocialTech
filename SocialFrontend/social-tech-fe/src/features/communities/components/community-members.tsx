'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { ApiError } from '@/common/types/api';
import { Button } from '@/shared/ui/button';
import { FormMessage } from '@/shared/ui/form-message';
import { communitiesApi, type CommunityMember, type MemberDecision, type MemberStatus } from '../communities-api';

const PAGE_SIZE = 20;

const LISTS: { status: MemberStatus; title: string }[] = [
    { status: 'PendingApproval', title: 'Yêu cầu tham gia' },
    { status: 'Active', title: 'Thành viên' },
    { status: 'Banned', title: 'Người bị cấm' },
];

const LABELS: Record<MemberDecision, string> = {
    accept: 'Đồng ý',
    decline: 'Từ chối',
    ban: 'Cấm',
    unban: 'Bỏ cấm',
    promote: 'Đặt làm quản lý',
    demote: 'Thôi quản lý',
    makeowner: 'Chuyển quyền sở hữu',
};

/** Asked before decisions that are hard to take back. */
const QUESTIONS: Partial<Record<MemberDecision, (name: string) => string>> = {
    ban: (name) => `Cấm ${name}? Người này sẽ không đăng bài, bình luận hay tham gia lại được.`,
    makeowner: (name) => `Chuyển cộng đồng cho ${name}? Bạn sẽ chỉ còn là quản lý và không tự lấy lại được.`,
};

/** What this manager may decide about the person. The server checks it again. */
function actionsFor(status: MemberStatus, person: CommunityMember, isOwner: boolean): MemberDecision[] {
    if (status === 'PendingApproval') return ['accept', 'decline'];
    if (status === 'Banned') return ['unban'];
    if (!isOwner) return person.isModerator ? [] : ['ban'];
    return [person.isModerator ? 'demote' : 'promote', 'makeowner', 'ban'];
}

/** For managers: who wants to join, who is a member and who is banned. Empty lists are not shown. */
export function CommunityMembers({
    communityId,
    isOwner,
    onChanged,
}: {
    communityId: number;
    isOwner: boolean;
    onChanged: () => void;
}) {
    // A decision moves someone from one list to another, so all of them load again.
    const [version, setVersion] = useState(0);
    return LISTS.map((list) => (
        <MemberList
            key={`${list.status}-${version}`}
            communityId={communityId}
            isOwner={isOwner}
            {...list}
            onDecided={() => {
                setVersion((current) => current + 1);
                onChanged();
            }}
        />
    ));
}

type MemberListProps = (typeof LISTS)[number] & { communityId: number; isOwner: boolean; onDecided: () => void };

function MemberList({ communityId, isOwner, status, title, onDecided }: MemberListProps) {
    const [people, setPeople] = useState<CommunityMember[]>([]);
    const [page, setPage] = useState({ number: 1 });
    const [hasMore, setHasMore] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [savingId, setSavingId] = useState<string | null>(null);

    useEffect(() => {
        let isMounted = true;
        communitiesApi
            .getMembers(communityId, { status, page: page.number, limit: PAGE_SIZE })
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
                console.error('Failed to load the members:', cause);
                if (!isMounted) return;
                setError('Không tải được danh sách.');
                setHasMore(true);
            });
        return () => {
            isMounted = false;
        };
    }, [communityId, status, page]);

    async function decide(person: CommunityMember, decision: MemberDecision) {
        const question = QUESTIONS[decision]?.(person.displayName);
        if (question && !window.confirm(question)) return;
        setError(null);
        setSavingId(person.publicId);
        try {
            await communitiesApi.decide(communityId, person.publicId, decision);
            onDecided();
        } catch (cause) {
            setError(cause instanceof ApiError ? cause.message : 'Không lưu được. Vui lòng thử lại.');
            setSavingId(null);
        }
    }

    if (people.length === 0 && !error) return null;

    return (
        <section className="mt-6 space-y-3 rounded-[2rem] border border-[var(--line)] bg-[var(--surface)] p-6 shadow-[var(--shadow)]">
            <h2 className="font-bold">{title}</h2>
            {error && <FormMessage type="error" message={error} />}
            <ul className="max-h-80 space-y-2 overflow-y-auto">
                {people.map((person) => (
                    <li key={person.publicId} className="flex flex-wrap items-center gap-2 text-sm">
                        <Link
                            href={`/profile/${person.publicId}`}
                            className="mr-auto min-w-0 truncate font-semibold hover:underline"
                        >
                            {person.displayName}
                            {person.isModerator && <span className="font-normal text-[var(--muted)]"> · Quản lý</span>}
                        </Link>
                        {actionsFor(status, person, isOwner).map((decision) => (
                            <Button
                                key={decision}
                                type="button"
                                variant={decision === 'accept' ? 'primary' : 'secondary'}
                                className="px-4 py-1.5"
                                aria-label={`${LABELS[decision]} ${person.displayName}`}
                                disabled={savingId === person.publicId}
                                onClick={() => void decide(person, decision)}
                            >
                                {LABELS[decision]}
                            </Button>
                        ))}
                    </li>
                ))}
            </ul>
            {hasMore && (
                <button
                    type="button"
                    onClick={() => setPage({ number: Math.floor(people.length / PAGE_SIZE) + 1 })}
                    className="w-full cursor-pointer py-1 text-xs font-bold text-[var(--accent)] hover:underline"
                >
                    {error ? 'Thử lại' : 'Xem thêm'}
                </button>
            )}
        </section>
    );
}
