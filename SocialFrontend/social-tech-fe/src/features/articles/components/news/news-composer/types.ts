import type { BasicArticle, Reaction } from '@/features/articles/contracts';

export type ArticleCardProps = {
    article: BasicArticle;
    index: number;
    openMenuArticleId: number | null;
    commentArticleId: number | null;
    deletingArticleId: number | null;
    openReactionArticleId: number | null;
    onToggleMenu: (articleId: number) => void;
    onToggleSave: (article: BasicArticle) => void;
    onReport: (articleId: number) => void;
    onHideSimilar: (article: BasicArticle) => void;
    /** Only for managers, on the page of their community. */
    onRemoveFromCommunity?: (article: BasicArticle) => void;
    onDelete: (article: BasicArticle) => void;
    onOpenReactionPicker: (articleId: number) => void;
    onScheduleCloseReactionPicker: () => void;
    onSelectReaction: (article: BasicArticle, reaction: Reaction | null) => void;
    onToggleComments: (articleId: number) => void;
};
