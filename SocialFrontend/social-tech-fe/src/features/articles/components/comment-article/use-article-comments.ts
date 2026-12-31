import { useEffect, useState } from 'react';
import { articlesApi } from '@/features/articles/articles-api';
import type {
    CommentOfArticleModelView,
    RealtimeCommentPayload,
    RequestWriteComment,
} from '@/features/articles/contracts';
import type { UserProfile } from '@/features/users/contracts';
import { usersApi } from '@/features/users/users-api';
import { publicIdStorage } from '@/shared/api/public-id-storage';
import { createNotificationHubConnection } from '@/shared/api/realtime-client';

export type ArticleComment = {
    id: string | number;
    authorName: string;
    authorAvatar: string | null;
    content: string;
    attachments: string[];
    createDate: string;
    replyToName?: string | null;
    /** Written here and not public yet: still being sent or checked. */
    isPending?: boolean;
};

export type ReplyTarget = Pick<ArticleComment, 'id' | 'authorName'>;

function fromApi(raw: CommentOfArticleModelView): ArticleComment {
    return {
        id: raw.id!,
        authorName: raw.authorOfComment?.nameAuthor || 'Người dùng',
        authorAvatar: raw.authorOfComment?.avatarAuthor || null,
        content: raw.content,
        attachments: raw.attachments ?? [],
        createDate: raw.createDate,
        replyToName: raw.replyToName,
    };
}

function fromRealtime(payload: RealtimeCommentPayload): ArticleComment {
    return {
        id: payload.id,
        authorName: payload.authorDisplayName || 'Người dùng',
        authorAvatar: payload.authorAvatarUrl || null,
        content: payload.body,
        attachments: payload.attachments ?? [],
        createDate: payload.createdAtUtc,
        replyToName: payload.replyToName,
    };
}

/** Comments of one article: loads them, follows new ones and sends the user's own. */
export function useArticleComments(articleId: number) {
    const [comments, setComments] = useState<ArticleComment[]>([]);
    const [isLoading, setIsLoading] = useState(true);
    const [myProfile, setMyProfile] = useState<UserProfile | null>(null);

    useEffect(() => {
        let isMounted = true;

        async function loadComments() {
            setIsLoading(true);
            try {
                const response = await articlesApi.getComments(articleId, { page: 1, limit: 50 });
                if (isMounted) setComments((response.data ?? []).map(fromApi));
            } catch (err) {
                console.error(`Failed to load comments for article ${articleId}:`, err);
            } finally {
                if (isMounted) setIsLoading(false);
            }
        }

        async function loadProfile() {
            const publicId = publicIdStorage.get();
            if (!publicId) return;
            try {
                const response = await usersApi.getProfile(publicId);
                if (isMounted) setMyProfile(response.data);
            } catch {
                // Only the name and picture next to the own comment are missing then.
            }
        }

        void loadComments();
        void loadProfile();

        return () => {
            isMounted = false;
        };
    }, [articleId]);

    useEffect(() => {
        const connection = createNotificationHubConnection();
        let isDisposed = false;
        connection.on('commentCreated', (payload: RealtimeCommentPayload) => {
            if (payload.postId !== articleId) return;
            const incoming = fromRealtime(payload);
            setComments((current) =>
                current.some((x) => x.id === incoming.id)
                    ? // The own comment passed the check. It keeps its attachments, which the event does not carry.
                      current.map((x) => (x.id === incoming.id ? { ...x, isPending: false } : x))
                    : [incoming, ...current],
            );
        });

        async function start() {
            try {
                await connection.start();
                await connection.invoke('JoinPostGroup', articleId);
                await connection.invoke('JoinCommentDisplayGroup', articleId);
            } catch (err) {
                if (!isDisposed) console.warn(`New comments of article ${articleId} will not appear by themselves.`, err);
            }
        }

        void start();

        return () => {
            isDisposed = true;
            connection.off('commentCreated');
            // The server removes a closed connection from its groups.
            void connection.stop();
        };
    }, [articleId]);

    /** Shows the comment at once. Throws, and removes it again, when the server refuses it. */
    const submit = async (payload: RequestWriteComment, replyTo: ReplyTarget | null) => {
        const localId = `local-${Date.now()}-${Math.random()}`;
        const local: ArticleComment = {
            id: localId,
            authorName: myProfile?.displayName ?? 'Bạn',
            authorAvatar: myProfile?.profileImageUrl ?? null,
            content: payload.body,
            attachments: [],
            createDate: new Date().toISOString(),
            replyToName: replyTo?.authorName,
            isPending: true,
        };
        setComments((current) => [local, ...current]);

        try {
            const saved = (
                await articlesApi.comment(articleId, {
                    ...payload,
                    parentCommentId: replyTo ? Number(replyTo.id) : null,
                })
            ).data;
            if (!saved) return;
            // From here on the server's id identifies it, so a comment by someone else can never take its place.
            setComments((current) => {
                const isPublic = current.some((x) => x.id === saved.id);
                return current
                    .filter((x) => x.id !== saved.id)
                    .map((x) =>
                        x.id === localId
                            ? {
                                  ...x,
                                  id: saved.id,
                                  attachments: saved.attachments,
                                  createDate: saved.createdAtUtc,
                                  isPending: !isPublic,
                              }
                            : x,
                    );
            });
        } catch (err) {
            setComments((current) => current.filter((x) => x.id !== localId));
            throw err;
        }
    };

    return { comments, isLoading, myProfile, submit };
}
