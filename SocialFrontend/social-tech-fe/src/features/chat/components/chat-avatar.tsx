import { cn } from '@/common/utils/cn';
import { AvatarImage } from '@/shared/ui/avatar-image';

type ChatAvatarProps = { name: string; src?: string | null; isOnline?: boolean; className?: string };

export function ChatAvatar({ name, src, isOnline, className = 'h-11 w-11' }: ChatAvatarProps) {
    return (
        <span className={cn('relative block shrink-0', className)}>
            <AvatarImage
                src={src}
                alt=""
                fallback={name.trim().charAt(0).toUpperCase() || '?'}
                className="rounded-full"
                fallbackClassName="bg-gradient-to-br from-[var(--accent)] to-[#4facfe] text-sm font-bold text-white"
            />
            {isOnline && (
                <span
                    role="img"
                    aria-label="Đang hoạt động"
                    className="absolute bottom-0 right-0 h-3 w-3 rounded-full border-2 border-[var(--background-soft)] bg-emerald-500"
                />
            )}
        </span>
    );
}
