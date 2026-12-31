import { useEffect, useRef, useState } from 'react';
import { ApiError } from '@/common/types/api';
import { articlesApi } from '@/features/articles/articles-api';
import type { BasicArticle, Reaction } from '@/features/articles/contracts';
import { communitiesApi } from '@/features/communities/communities-api';
import { getArticleCategory } from '../utils/article.utils';

type Options = {
    setArticles: React.Dispatch<React.SetStateAction<BasicArticle[]>>;
};

export function useNewsInteractions({ setArticles }: Options) {
    const [openMenuArticleId, setOpenMenuArticleId] = useState<number | null>(null);
    const [reportArticleId, setReportArticleId] = useState<number | null>(null);
    const [hiddenArticleIds, setHiddenArticleIds] = useState<number[]>([]);
    const [commentArticleId, setCommentArticleId] = useState<number | null>(null);
    const [deletingArticleId, setDeletingArticleId] = useState<number | null>(null);
    const [openReactionArticleId, setOpenReactionArticleId] = useState<number | null>(null);
    const [notice, setNotice] = useState<string | null>(null);
    const noticeTimerRef = useRef<number | null>(null);
    const reactionCloseTimerRef = useRef<number | null>(null);

    useEffect(() => {
        if (!openMenuArticleId) return;
        const closeMenu = (event: PointerEvent) => {
            if (!(event.target instanceof Element) || !event.target.closest('[data-news-actions]')) setOpenMenuArticleId(null);
        };
        const closeOnEscape = (event: KeyboardEvent) => {
            if (event.key === 'Escape') setOpenMenuArticleId(null);
        };
        document.addEventListener('pointerdown', closeMenu);
        document.addEventListener('keydown', closeOnEscape);
        return () => {
            document.removeEventListener('pointerdown', closeMenu);
            document.removeEventListener('keydown', closeOnEscape);
        };
    }, [openMenuArticleId]);

    useEffect(() => () => {
        if (reactionCloseTimerRef.current) window.clearTimeout(reactionCloseTimerRef.current);
        if (noticeTimerRef.current) window.clearTimeout(noticeTimerRef.current);
    }, []);

    const openReactionPicker = (articleId: number) => {
        /*
            Hover reaction UX:
            - Mở bằng hover/focus, không mở bằng click.
            - Clear timeout cũ để khi rê chuột từ nút lên list, picker không bị đóng giữa chừng.
        */
        if (reactionCloseTimerRef.current) window.clearTimeout(reactionCloseTimerRef.current);
        setOpenReactionArticleId(articleId);
    };

    const scheduleCloseReactionPicker = () => {
        /*
            Delay đóng tạo cảm giác mượt và tha thứ cho đường rê chuột.
            Nếu user lỡ đi qua khoảng nhỏ giữa nút và list, popover vẫn còn sống thêm 260ms.
        */
        if (reactionCloseTimerRef.current) window.clearTimeout(reactionCloseTimerRef.current);
        reactionCloseTimerRef.current = window.setTimeout(() => setOpenReactionArticleId(null), 260);
    };

    /** Shows the choice at once and takes it back if the server refuses it. Null removes the reaction. */
    const selectReaction = async (article: BasicArticle, reaction: Reaction | null) => {
        if (reactionCloseTimerRef.current) window.clearTimeout(reactionCloseTimerRef.current);
        setOpenReactionArticleId(null);
        const show = (myReaction: Reaction | null, countReact: number) =>
            setArticles((current) =>
                current.map((item) => (item.id === article.id ? { ...item, myReaction, countReact } : item)),
            );
        show(reaction, article.countReact - (article.myReaction ? 1 : 0) + (reaction ? 1 : 0));
        try {
            await articlesApi.react(article.id, reaction);
        } catch (err) {
            console.error('Failed to save the reaction:', err);
            show(article.myReaction, article.countReact);
            showNotice('Không thể lưu cảm xúc. Vui lòng thử lại.');
        }
    };

    const showNotice = (message: string) => {
        setNotice(message);
        if (noticeTimerRef.current) window.clearTimeout(noticeTimerRef.current);
        noticeTimerRef.current = window.setTimeout(() => setNotice(null), 2600);
    };

    /** Shows the choice at once and takes it back if the server refuses it. */
    const toggleSaveArticle = async (article: BasicArticle) => {
        setOpenMenuArticleId(null);
        const show = (isSaved: boolean) =>
            setArticles((current) => current.map((item) => (item.id === article.id ? { ...item, isSaved } : item)));
        show(!article.isSaved);
        try {
            await articlesApi.setSaved(article.id, !article.isSaved);
            showNotice(article.isSaved ? 'Đã bỏ lưu bài viết.' : 'Đã lưu. Xem lại ở mục "Đã lưu".');
        } catch (err) {
            console.error('Failed to save the article:', err);
            show(article.isSaved);
            showNotice('Không thể lưu bài viết. Vui lòng thử lại.');
        }
    };

    const hideSimilarArticle = (article: BasicArticle) => {
        setHiddenArticleIds((current) => [...current, article.id]);
        setOpenMenuArticleId(null);
        showNotice(`Đã ẩn bớt bài tương tự "${getArticleCategory(article)}".`);
    };

    /** Asks first, then takes the article off the list once the server has done it. */
    const removeArticle = async (article: BasicArticle, question: string, remove: () => Promise<unknown>, done: string) => {
        setOpenMenuArticleId(null);
        if (!window.confirm(question)) return;
        setDeletingArticleId(article.id);
        try {
            await remove();
            setArticles((current) => current.filter((item) => item.id !== article.id));
            showNotice(done);
        } catch (err) {
            console.error('Failed to remove article:', err);
            showNotice(err instanceof ApiError ? err.message : 'Không thể thực hiện. Vui lòng thử lại.');
        } finally {
            setDeletingArticleId(null);
        }
    };

    const deleteArticle = (article: BasicArticle) =>
        removeArticle(article, 'Bạn có chắc muốn xóa bài viết này?', () => articlesApi.remove(article.id), 'Đã xóa bài viết.');

    const removeFromCommunity = async (article: BasicArticle) => {
        const { communityId } = article;
        if (!communityId) return;
        await removeArticle(
            article,
            `Gỡ bài "${article.title}" khỏi cộng đồng? Bài vẫn thuộc về tác giả và họ sẽ được thông báo.`,
            () => communitiesApi.removeArticle(communityId, article.id),
            'Đã gỡ bài khỏi cộng đồng.',
        );
    };

    return {
        openMenuArticleId,
        reportArticleId,
        setReportArticleId,
        hiddenArticleIds,
        commentArticleId,
        deletingArticleId,
        openReactionArticleId,
        notice,
        setOpenMenuArticleId,
        setCommentArticleId,
        openReactionPicker,
        scheduleCloseReactionPicker,
        selectReaction,
        toggleSaveArticle,
        hideSimilarArticle,
        deleteArticle,
        removeFromCommunity,
    };
}
