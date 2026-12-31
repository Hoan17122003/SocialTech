'use client';

import { useEffect, useRef, type ReactNode } from 'react';

/** Native modal dialog: the browser provides focus trapping, Escape and the backdrop. */
export function Dialog({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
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
                <button
                    type="button"
                    aria-label="Đóng"
                    onClick={onClose}
                    className="cursor-pointer rounded-full px-2 text-xl leading-none text-[var(--muted)] hover:text-[var(--foreground)]"
                >
                    ×
                </button>
            </div>
            {children}
        </dialog>
    );
}
