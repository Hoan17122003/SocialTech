import type { Reaction } from '@/features/articles/contracts';

export const NEWS_CATEGORIES = ['All', 'AI & Machine Learning', 'Frontend Dev', 'Cybersecurity', 'General Tech'];
export const REACTIONS: Record<Reaction, string> = { Like: '👍', Love: '❤️', Haha: '😂', Wow: '😮' };
