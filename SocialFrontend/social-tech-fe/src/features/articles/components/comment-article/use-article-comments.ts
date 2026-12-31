import { useEffect, useState } from 'react';
import { articlesApi } from '@/features/articles/articles-api';
import {
    PENDING_REVIEW,
    REMOVED,
    type CommentOfArticleModelView,
    type RealtimeCommentPayload,
    type RequestWriteComment,
    type RestrictedCommentPayload,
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
    /** By the automatic check or a moderator; only its author still gets it. */
    isRemoved?: boolean;
    moderationNote?: string | null;
    canAppeal?: boolean;
    /** The author may change it and send it again. */
    canResubmit?: boolean;
    isOwn?: boolean;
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
        isPending: raw.status === PENDING_REVIEW,
        isRemoved: raw.status === REMOVED,
        moderationNote: raw.moderationNote,
        canAppeal: raw.canAppeal,
        canResubmit: raw.canResubmit,
        isOwn: raw.isPermissionEdit,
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

const PAGE_SIZE = 50;

/** Comments of one article: loads them, follows new ones and sends the user's own. */
export function useArticleComments(articleId: number) {
    const [comments, setComments] = useState<ArticleComment[]>([]);
    const [isLoading, setIsLoading] = useState(true);
    const [page, setPage] = useState(1);
    const [hasMore, setHasMore] = useState(false);
    const [isLoadingMore, setIsLoadingMore] = useState(false);
    const [myProfile, setMyProfile] = useState<UserProfile | null>(null);

    useEffect(() => {
        let isMounted = true;

        async function loadComments() {
            setIsLoading(true);
            try {
                const response = await articlesApi.getComments(articleId, { page: 1, limit: PAGE_SIZE });
                if (!isMounted) return;
                const items = response.data ?? [];
                setComments(items.map(fromApi));
                setPage(1);
                setHasMore(items.length === PAGE_SIZE);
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
        connection.on('commentCreated', (payload: RealtimeCommentPayload | RestrictedCommentPayload) => {
            if (payload.postId !== articleId) return;
            if (!payload.isRestricted) {
                show(fromRealtime(payload));
                return;
            }
            // Not everyone may read this article, so the server checks again whether this user still may.
            articlesApi
                .getComments(articleId, { page: 1, limit: PAGE_SIZE })
                .then(({ data }) => {
                    const comment = data?.find((x) => x.id === payload.id);
                    if (comment && !isDisposed) show(fromApi(comment));
                })
                .catch((err) => console.warn(`A new comment of article ${articleId} could not be loaded.`, err));
        });

        function show(incoming: ArticleComment) {
            setComments((current) =>
                current.some((x) => x.id === incoming.id)
                    ? // The own comment passed the check. It keeps its attachments, which the event does not carry.
                      current.map((x) => (x.id === incoming.id ? { ...x, isPending: false } : x))
                    : [incoming, ...current],
            );
        }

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

    /** Comments written since the last page move the older ones along, so a page can repeat some already shown. */
    const loadMore = async () => {
        setIsLoadingMore(true);
        try {
            const items = (await articlesApi.getComments(articleId, { page: page + 1, limit: PAGE_SIZE })).data ?? [];
            setComments((current) => [...current, ...items.map(fromApi).filter((x) => !current.some((y) => y.id === x.id))]);
            setPage(page + 1);
            setHasMore(items.length === PAGE_SIZE);
        } catch (err) {
            // The button stays for another try.
            console.error(`Failed to load older comments of article ${articleId}:`, err);
        } finally {
            setIsLoadingMore(false);
        }
    };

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
            isOwn: true,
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

    /** Sends a removed comment to the check again with a new text. Throws when the server refuses it. */
    const resubmit = async (id: ArticleComment['id'], body: string) => {
        await articlesApi.updateComment(Number(id), body);
        setComments((current) => current.map((x) => (x.id === id ? { ...x, content: body, isRemoved: false, isPending: true } : x)));
    };

    return { comments, isLoading, hasMore, isLoadingMore, loadMore, myProfile, submit, resubmit };
}
