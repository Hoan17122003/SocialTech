import { PaganationRequest } from '@/common/contract/CommonContract';
import type { ApiResponse } from '@/common/types/api';

export type ArticleStatus = 'Draft' | 'Published' | 'HiddenByAuthor';

/** Set by a moderator: the article can be read but not commented. */
export const LOCKED = 'Locked';

/** Set by the server while the content check runs; only the author sees such an article. */
export const PENDING_REVIEW = 'PendingReview';

/** By the automatic check or a moderator; only the author still sees it. */
export const REMOVED = 'RemovedByModerator';

export type CreateArticleRequest = {
    title: string;
    content?: string;
    attachments?: File[];
    comunityId?: number;
    articleStatus?: ArticleStatus;
};

export type UpdateArticleRequest = {
    title?: string;
    content?: string;
    attachments?: File[];
    communityId?: number;
    status?: ArticleStatus;
};

export type ArticleDetail = {
    id: number;
    title: string;
    content: string;
    attachments: string[];
    isPermissionEdit: boolean;
    createDate: string;
    nameAuthor: string;
    publicIdAuthor: string;
    avatarAuthor: string;
    status?: string;
    isSaved: boolean;
    /** Why it was removed or locked; only the author gets it. */
    moderationNote?: string | null;
    canAppeal: boolean;
    communityId?: number | null;
    communityName?: string | null;
};

/** Names of the reactions in the API that the UI offers. */
export type Reaction = 'Like' | 'Love' | 'Haha' | 'Wow';

export type BasicArticle = ArticleDetail & {
    countComment: number;
    countReact: number;
    myReaction: Reaction | null;
};

/** Lists that differ per person; the common feed is "news". */
export type ArticleListKind = 'Followed' | 'Own' | 'Saved' | 'Author' | 'Search' | 'Community';

export type RequestGetNewsPaper = {
    limit: number;
    /** Id of the last article already shown; missing for the first page. */
    before?: number;
};

export type CommentAuthorModelView = {
    authorPublicId?: number;
    nameAuthor: string;
    avatarAuthor: string;
};

export type CommentOfArticleModelView = {
    id?: number | string;
    authorOfComment: CommentAuthorModelView;
    content: string;
    attachments: string[];
    isPermissionEdit: boolean;
    createDate: string;
    replyToName?: string | null;
    status: string;
    moderationNote?: string | null;
    canAppeal: boolean;
    canResubmit: boolean;
};

export type CommentView = {
    id: number;
    authorPublicId: CommentAuthorModelView;
    content: string;
    attachments: string[];
    createdAtUtc: string;
};

/** Sent instead of the comment when not everyone may read the article: it has to be asked for. */
export type RestrictedCommentPayload = { id: number; postId: number; isRestricted: true };

export type RealtimeCommentPayload = {
    id: number;
    postId: number;
    isRestricted?: false;
    authorId: number;
    authorDisplayName: string;
    authorAvatarUrl: string;
    body: string;
    attachments?: string[];
    createdAtUtc: string;
    replyToName?: string | null;
};

export type RequestWriteComment = {
    body: string;
    status?: number;
    depth?: number;
    parentCommentId?: number | null;
    attachments?: File[];
};

export type RequestGetComments = PaganationRequest & {
    articleId: number;
};

export type ResponseGetNewsPaper = ApiResponse<BasicArticle[]>;

export type ArticleDetailResponse = ApiResponse<ArticleDetail>;

export type CommentsOfArticleResponse = ApiResponse<CommentOfArticleModelView[]>;
