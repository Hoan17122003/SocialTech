'use client';

import type { ReactNode } from 'react';
import Link from 'next/link';
import { useEffect, useRef, useState } from 'react';
import { chatApi, getChatError } from '@/features/chat/chat-api';
import { ChatAvatar } from '@/features/chat/components/chat-avatar';
import { IconButton } from '@/features/chat/components/chat-icon';
import { useCandidates } from '@/features/chat/components/conversation-list';
import type { ChatCandidate, ChatMember, Conversation } from '@/features/chat/contracts';
import { CONVERSATION_KIND } from '@/features/chat/contracts';
import { useChat } from '@/providers/chat-provider';

const fieldClass =
    'w-full rounded-xl border border-[var(--line)] bg-[var(--surface)] px-3 py-2 text-sm outline-none focus:border-[var(--accent)]';
const primaryClass =
    'cursor-pointer rounded-xl bg-[var(--accent)] px-4 py-2 text-sm font-semibold text-white transition hover:bg-[var(--accent-strong)] disabled:cursor-not-allowed disabled:opacity-40';

const secondaryClass =
    'cursor-pointer rounded-xl border border-[var(--line)] px-4 py-2 text-sm font-semibold transition hover:bg-[var(--bg-hover)] disabled:cursor-not-allowed disabled:opacity-40';

/** Native modal dialog: the browser provides focus trapping, Escape and the backdrop. */
function Dialog({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
    const ref = useRef<HTMLDialogElement>(null);
    useEffect(() => {
        const dialog = ref.current;
        dialog?.showModal();
        return () => dialog?.close();
    }, []);

    return (
        <dialog
            ref={ref}
            onCancel={onClose}
            // Escape and Ctrl+F typed here must not also reach the chat panel or the popover behind it.
            onKeyDown={(event) => {
                event.stopPropagation();
                event.nativeEvent.stopImmediatePropagation();
            }}
            aria-label={title}
            className="m-auto max-h-[85vh] w-[min(26rem,92vw)] overflow-y-auto rounded-3xl border border-[var(--line)] bg-[var(--background-soft)] p-5 text-[var(--foreground)] shadow-2xl backdrop:bg-black/50"
        >
            <div className="mb-4 flex items-center justify-between">
                <h2 className="text-lg font-bold">{title}</h2>
                <IconButton icon="close" label="Đóng" onClick={onClose} />
            </div>
            {children}
        </dialog>
    );
}

type MemberPickerProps = {
    selected: ChatCandidate[];
    excludedIds?: string[];
    onChange: (selected: ChatCandidate[]) => void;
};

function MemberPicker({ selected, excludedIds = [], onChange }: MemberPickerProps) {
    const [query, setQuery] = useState('');
    const candidates = useCandidates(query);
    const hidden = new Set([...excludedIds, ...selected.map((x) => x.publicId)]);
    const people = candidates?.people.filter((x) => !hidden.has(x.publicId)) ?? [];

    return (
        <div className="space-y-2">
            {selected.length > 0 && (
                <ul className="flex flex-wrap gap-1.5">
                    {selected.map((person) => (
                        <li key={person.publicId}>
                            <button
                                type="button"
                                aria-label={`Bỏ ${person.displayName}`}
                                onClick={() => onChange(selected.filter((x) => x !== person))}
                                className="cursor-pointer rounded-full bg-[var(--accent)]/15 px-3 py-1 text-xs font-semibold"
                            >
                                {person.displayName} ×
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            <input
                type="search"
                value={query}
                onChange={(event) => setQuery(event.target.value)}
                placeholder="Tìm người để thêm"
                aria-label="Tìm người để thêm"
                className={fieldClass}
            />
            <ul className="max-h-44 overflow-y-auto">
                {people.map((person) => (
                    <li key={person.publicId}>
                        <button
                            type="button"
                            onClick={() => {
                                onChange([...selected, person]);
                                setQuery('');
                            }}
                            className="flex w-full cursor-pointer items-center gap-3 rounded-xl p-2 text-left text-sm hover:bg-[var(--bg-hover)]"
                        >
                            <ChatAvatar name={person.displayName} src={person.avatar} className="h-8 w-8" />
                            {person.displayName}
                        </button>
                    </li>
                ))}
            </ul>
            {query.trim() && candidates && people.length === 0 && (
                <p className="text-xs text-[var(--muted)]">
                    {candidates.error ?? 'Không tìm thấy. Chỉ thêm được người theo dõi lẫn nhau với bạn.'}
                </p>
            )}
        </div>
    );
}

/** Runs one action at a time and keeps its error message. */
function useAction() {
    const [isBusy, setIsBusy] = useState(false);
    const [error, setError] = useState<string | null>(null);
    async function run(action: () => Promise<unknown>) {
        setIsBusy(true);
        setError(null);
        try {
            await action();
        } catch (reason) {
            setError(getChatError(reason));
        } finally {
            setIsBusy(false);
        }
    }
    return { isBusy, error, run };
}

export function CreateGroupDialog({ onClose }: { onClose: () => void }) {
    const { openChat, refreshInbox } = useChat();
    const [title, setTitle] = useState('');
    const [selected, setSelected] = useState<ChatCandidate[]>([]);
    const { isBusy, error, run } = useAction();

    return (
        <Dialog title="Tạo nhóm chat" onClose={onClose}>
            <div className="space-y-3">
                <input
                    value={title}
                    maxLength={100}
                    onChange={(event) => setTitle(event.target.value)}
                    placeholder="Tên nhóm (không bắt buộc)"
                    aria-label="Tên nhóm"
                    className={fieldClass}
                />
                <MemberPicker selected={selected} onChange={setSelected} />
                {error && (
                    <p role="alert" className="text-sm text-[var(--danger)]">
                        {error}
                    </p>
                )}
                <button
                    type="button"
                    disabled={isBusy || selected.length < 2}
                    className={`${primaryClass} w-full`}
                    onClick={() =>
                        void run(async () => {
                            const key = await chatApi.createGroup(
                                selected.map((x) => x.publicId),
                                title,
                            );
                            await refreshInbox();
                            openChat(key);
                            onClose();
                        })
                    }
                >
                    {selected.length < 2 ? 'Chọn ít nhất 2 người' : `Tạo nhóm ${selected.length + 1} người`}
                </button>
            </div>
        </Dialog>
    );
}

type ConversationInfoDialogProps = { conversation: Conversation; members: ChatMember[]; onClose: () => void };

/** Notices, blocking, members, nicknames and group management. Buttons mirror the backend rules, which still decide. */
export function ConversationInfoDialog({ conversation, members, onClose }: ConversationInfoDialogProps) {
    const { currentUserId, refreshInbox } = useChat();
    const key = conversation.conversationKey;
    const isGroup = conversation.kind === CONVERSATION_KIND.group;
    const [title, setTitle] = useState(conversation.title ?? '');
    const [added, setAdded] = useState<ChatCandidate[]>([]);
    const { isBusy, error, run } = useAction();

    function remove(member: ChatMember) {
        const isSelf = String(member.userId) === currentUserId;
        const question = isSelf ? 'Rời khỏi nhóm này?' : `Xóa ${member.displayName} khỏi nhóm?`;
        if (window.confirm(question)) void run(() => chatApi.removeGroupMember(key, member.userId));
    }

    function toggleBlock(publicId: string) {
        const isBlocking = !conversation.isBlocked;
        if (isBlocking && !window.confirm('Chặn người này? Hai bên sẽ không nhắn tin và gọi cho nhau được.')) return;
        void run(async () => {
            await chatApi.setBlocked(publicId, isBlocking);
            await refreshInbox();
        });
    }

    return (
        <Dialog title="Thông tin cuộc trò chuyện" onClose={onClose}>
            <div className="space-y-5">
                {error && (
                    <p role="alert" className="text-sm text-[var(--danger)]">
                        {error}
                    </p>
                )}
                {isGroup && conversation.isOwner && (
                    <form
                        className="flex gap-2"
                        onSubmit={(event) => {
                            event.preventDefault();
                            void run(() => chatApi.renameGroup(key, title));
                        }}
                    >
                        <input
                            value={title}
                            maxLength={100}
                            onChange={(event) => setTitle(event.target.value)}
                            aria-label="Tên nhóm"
                            className={fieldClass}
                        />
                        <button type="submit" disabled={isBusy || !title.trim()} className={primaryClass}>
                            Lưu
                        </button>
                    </form>
                )}

                <section className="flex flex-wrap gap-2">
                    <button
                        type="button"
                        disabled={isBusy}
                        className={secondaryClass}
                        onClick={() =>
                            void run(async () => {
                                await chatApi.setMuted(key, !conversation.isMuted);
                                await refreshInbox();
                            })
                        }
                    >
                        {conversation.isMuted ? 'Bật thông báo' : 'Tắt thông báo'}
                    </button>
                    {conversation.publicTargetUserID && (
                        <button
                            type="button"
                            disabled={isBusy}
                            className={secondaryClass}
                            onClick={() => toggleBlock(conversation.publicTargetUserID!)}
                        >
                            {conversation.isBlocked ? 'Bỏ chặn' : 'Chặn người này'}
                        </button>
                    )}
                </section>

                {conversation.kind !== CONVERSATION_KIND.community && (
                    <section>
                        <h3 className="mb-2 text-sm font-semibold">Thành viên ({members.length}) và biệt danh</h3>
                        <ul className="space-y-2">
                            {members.map((member) => (
                                <li key={member.userId} className="flex items-center gap-2">
                                    <ChatAvatar
                                        name={member.displayName}
                                        src={member.avatarUrl}
                                        isOnline={member.isOnline}
                                        className="h-9 w-9"
                                    />
                                    <span className="min-w-0 flex-1">
                                        <span className="block truncate text-xs text-[var(--muted)]">
                                            <Link href={`/profile/${member.publicId}`} className="hover:underline">
                                                {member.displayName}
                                            </Link>
                                            {member.isOwner && ' · Trưởng nhóm'}
                                        </span>
                                        <input
                                            // Remounts when someone else changes the nickname.
                                            key={member.nickName}
                                            defaultValue={member.nickName ?? ''}
                                            maxLength={20}
                                            placeholder="Đặt biệt danh"
                                            aria-label={`Biệt danh của ${member.displayName}`}
                                            onKeyDown={(event) => event.key === 'Enter' && event.currentTarget.blur()}
                                            onBlur={(event) => {
                                                const nickName = event.currentTarget.value.trim();
                                                if (nickName === (member.nickName ?? '')) return;
                                                void run(() => chatApi.setNickName(key, member.userId, nickName));
                                            }}
                                            className="w-full border-b border-transparent bg-transparent text-sm outline-none focus:border-[var(--accent)]"
                                        />
                                    </span>
                                    {isGroup && (conversation.isOwner || String(member.userId) === currentUserId) && (
                                        <button
                                            type="button"
                                            disabled={isBusy}
                                            onClick={() => remove(member)}
                                            className="cursor-pointer text-xs font-semibold text-[var(--danger)] disabled:opacity-40"
                                        >
                                            {String(member.userId) === currentUserId ? 'Rời nhóm' : 'Xóa'}
                                        </button>
                                    )}
                                </li>
                            ))}
                        </ul>
                    </section>
                )}

                {isGroup && (
                    <section className="space-y-2">
                        <h3 className="text-sm font-semibold">Thêm thành viên</h3>
                        <MemberPicker
                            selected={added}
                            excludedIds={members.map((x) => x.publicId)}
                            onChange={setAdded}
                        />
                        {added.length > 0 && (
                            <button
                                type="button"
                                disabled={isBusy}
                                className={`${primaryClass} w-full`}
                                onClick={() =>
                                    void run(async () => {
                                        await chatApi.addGroupMembers(
                                            key,
                                            added.map((x) => x.publicId),
                                        );
                                        setAdded([]);
                                    })
                                }
                            >
                                Thêm {added.length} người
                            </button>
                        )}
                    </section>
                )}
            </div>
        </Dialog>
    );
}
