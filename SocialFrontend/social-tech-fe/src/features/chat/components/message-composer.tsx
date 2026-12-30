'use client';

import type { ClipboardEvent, KeyboardEvent } from 'react';
import { useEffect, useRef, useState } from 'react';
import Image from 'next/image';
import { getChatError } from '@/features/chat/chat-api';
import { ChatIcon, IconButton } from '@/features/chat/components/chat-icon';
import type { ChatMessage } from '@/features/chat/contracts';
import { IMAGE_TYPES, MAX_IMAGE_BYTES, MAX_IMAGES, MAX_MESSAGE_LENGTH } from '@/features/chat/contracts';
import type { MessageDraft } from '@/providers/chat-provider';

const EMOJIS = ['😀', '😂', '🥰', '😍', '😎', '🤔', '😢', '😡', '👍', '👏', '🙏', '💪', '🎉', '❤️', '🔥', '✨'];

// Keeps unsent text when the user switches conversations; cleared by a page reload.
const drafts = new Map<string, string>();

type MessageComposerProps = {
    draftKey: string;
    replyTo: ChatMessage | null;
    editing: ChatMessage | null;
    onCancel: () => void;
    onSend: (draft: MessageDraft) => void;
    onSaveEdit: (message: ChatMessage, content: string) => Promise<void>;
    onTyping: () => void;
};

/** Mounted with a new key when editing starts, so the text always begins with the edited message. */
export function MessageComposer({
    draftKey,
    replyTo,
    editing,
    onCancel,
    onSend,
    onSaveEdit,
    onTyping,
}: MessageComposerProps) {
    const [text, setText] = useState(() => editing?.content ?? drafts.get(draftKey) ?? '');
    const [images, setImages] = useState<{ file: File; url: string }[]>([]);
    const [isEmojiOpen, setIsEmojiOpen] = useState(false);
    const [isSaving, setIsSaving] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const inputRef = useRef<HTMLTextAreaElement>(null);
    const fileRef = useRef<HTMLInputElement>(null);

    // Grow with the content up to the CSS max height.
    useEffect(() => {
        const input = inputRef.current;
        if (!input) return;
        input.style.height = 'auto';
        input.style.height = `${input.scrollHeight}px`;
    }, [text]);

    useEffect(() => {
        if (replyTo || editing) inputRef.current?.focus();
    }, [replyTo, editing]);

    function changeText(next: string) {
        setText(next);
        if (editing) return;
        drafts.set(draftKey, next);
        if (next) onTyping();
    }

    function addImages(files: File[]) {
        setError(null);
        const valid = files.filter((file) => IMAGE_TYPES.includes(file.type) && file.size <= MAX_IMAGE_BYTES);
        if (valid.length < files.length) setError('Chỉ nhận ảnh JPG, PNG, WebP, tối đa 10 MB mỗi ảnh.');
        const accepted = valid.slice(0, MAX_IMAGES - images.length);
        if (accepted.length < valid.length) setError(`Mỗi tin nhắn tối đa ${MAX_IMAGES} ảnh.`);
        setImages([...images, ...accepted.map((file) => ({ file, url: URL.createObjectURL(file) }))]);
    }

    function handlePaste(event: ClipboardEvent) {
        const files = [...event.clipboardData.files];
        if (editing || files.length === 0) return;
        event.preventDefault();
        addImages(files);
    }

    async function submit() {
        const content = text.trim();
        if (editing) {
            if (!content || isSaving) return;
            setIsSaving(true);
            try {
                await onSaveEdit(editing, content);
            } catch (reason) {
                setError(getChatError(reason));
                setIsSaving(false);
            }
            return;
        }
        if (!content && images.length === 0) return;
        images.forEach((image) => URL.revokeObjectURL(image.url));
        onSend({ content, files: images.map((x) => x.file), replyTo });
        drafts.delete(draftKey);
        setText('');
        setImages([]);
        setError(null);
        setIsEmojiOpen(false);
        inputRef.current?.focus();
    }

    function handleKeyDown(event: KeyboardEvent) {
        // Vietnamese and other IMEs use Enter to finish a word; that Enter must not send.
        if (event.nativeEvent.isComposing) return;
        if (event.key === 'Enter' && !event.shiftKey) {
            event.preventDefault();
            void submit();
        } else if (event.key === 'Escape' && (replyTo || editing)) {
            onCancel();
        }
    }

    const quoted = editing ?? replyTo;
    return (
        <div className="border-t border-[var(--line)] p-2">
            {quoted && (
                <div className="mb-2 flex items-center gap-2 rounded-xl border-l-4 border-[var(--accent)] bg-[var(--bg-hover)] py-1 pl-3 text-xs">
                    <span className="min-w-0 flex-1">
                        <span className="block font-semibold">
                            {editing
                                ? 'Đang sửa tin nhắn'
                                : `Trả lời ${quoted.senderNickName || quoted.senderName || 'tin nhắn'}`}
                        </span>
                        <span className="block truncate text-[var(--muted)]">{quoted.content || '[Hình ảnh]'}</span>
                    </span>
                    <IconButton icon="close" label="Hủy" onClick={onCancel} iconClassName="h-4 w-4" />
                </div>
            )}
            {images.length > 0 && (
                <ul className="mb-2 flex gap-2 overflow-x-auto pt-2">
                    {images.map((image) => (
                        <li key={image.url} className="relative h-16 w-16 shrink-0">
                            <Image
                                src={image.url}
                                alt={image.file.name}
                                fill
                                unoptimized
                                className="rounded-xl object-cover"
                            />
                            <IconButton
                                icon="close"
                                label={`Bỏ ảnh ${image.file.name}`}
                                onClick={() => {
                                    URL.revokeObjectURL(image.url);
                                    setImages(images.filter((x) => x !== image));
                                }}
                                className="absolute -right-1 -top-2 h-6 w-6 bg-black/70 text-white hover:bg-black"
                                iconClassName="h-3 w-3"
                            />
                        </li>
                    ))}
                </ul>
            )}
            {isEmojiOpen && (
                <div className="mb-2 flex flex-wrap gap-1 rounded-xl bg-[var(--bg-hover)] p-1">
                    {EMOJIS.map((emoji) => (
                        <button
                            key={emoji}
                            type="button"
                            aria-label={`Chèn ${emoji}`}
                            onClick={() => {
                                const at = inputRef.current?.selectionStart ?? text.length;
                                changeText((text.slice(0, at) + emoji + text.slice(at)).slice(0, MAX_MESSAGE_LENGTH));
                                inputRef.current?.focus();
                            }}
                            className="h-8 w-8 cursor-pointer rounded-lg text-lg hover:bg-[var(--bg-hover)]"
                        >
                            {emoji}
                        </button>
                    ))}
                </div>
            )}
            {error && (
                <p role="alert" className="mb-1 px-2 text-xs text-[var(--danger)]">
                    {error}
                </p>
            )}

            <div className="flex items-end gap-1">
                {!editing && (
                    <IconButton icon="image" label="Gửi ảnh" onClick={() => fileRef.current?.click()} />
                )}
                <input
                    ref={fileRef}
                    type="file"
                    accept={IMAGE_TYPES.join(',')}
                    multiple
                    hidden
                    onChange={(event) => {
                        addImages([...(event.target.files ?? [])]);
                        // Lets the user pick the same file again after removing it.
                        event.target.value = '';
                    }}
                />
                <IconButton icon="smile" label="Chèn emoji" onClick={() => setIsEmojiOpen(!isEmojiOpen)} />
                <textarea
                    ref={inputRef}
                    value={text}
                    rows={1}
                    maxLength={MAX_MESSAGE_LENGTH}
                    onChange={(event) => changeText(event.target.value)}
                    onKeyDown={handleKeyDown}
                    onPaste={handlePaste}
                    placeholder="Nhập tin nhắn..."
                    aria-label="Nhập tin nhắn"
                    className="max-h-32 min-w-0 flex-1 resize-none rounded-2xl border border-[var(--line)] bg-[var(--surface)] px-3.5 py-2 text-sm outline-none placeholder:text-[var(--muted)] focus:border-[var(--accent)]"
                />
                <button
                    type="button"
                    aria-label={editing ? 'Lưu' : 'Gửi'}
                    disabled={isSaving || (!text.trim() && images.length === 0)}
                    onClick={() => void submit()}
                    className="flex h-9 w-9 shrink-0 cursor-pointer items-center justify-center rounded-full bg-[var(--accent)] text-white transition hover:bg-[var(--accent-strong)] disabled:cursor-not-allowed disabled:opacity-40"
                >
                    <ChatIcon name="send" className="h-4 w-4" />
                </button>
            </div>
        </div>
    );
}
