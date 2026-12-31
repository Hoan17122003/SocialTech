import { useEffect, useState } from 'react';
import { articlesApi } from '@/features/articles/articles-api';
import type { ArticleListKind, BasicArticle } from '@/features/articles/contracts';

const PAGE_SIZE = 20;

export type NewsList = 'Latest' | Exclude<ArticleListKind, 'Author'>;

function loadPage(list: NewsList, text: string, community?: number, before?: number) {
    return list === 'Latest'
        ? articlesApi.news({ limit: PAGE_SIZE, before })
        : articlesApi.list(list, { limit: PAGE_SIZE, before, text: text || undefined, community });
}

/** One list of articles, page by page. Give the component a new key to show another list. */
export function useNewsFeed(list: NewsList, text: string, community?: number) {
    const [articles, setArticles] = useState<BasicArticle[]>([]);
    const [loading, setLoading] = useState(true);
    const [loadFailed, setLoadFailed] = useState(false);
    const [attempt, setAttempt] = useState(0);
    const [nextBefore, setNextBefore] = useState<number | null>(null);
    const [loadingMore, setLoadingMore] = useState(false);
    const [loadMoreFailed, setLoadMoreFailed] = useState(false);

    useEffect(() => {
        let isMounted = true;

        async function fetchNews() {
            try {
                setLoading(true);
                setLoadFailed(false);
                const response = await loadPage(list, text, community);
                if (!isMounted) return;

                const page = response.data ?? [];
                setArticles(page);
                setNextBefore(getNextBefore(page));
            } catch (err) {
                if (!isMounted) return;
                console.error('Failed to load the feed:', err);
                setLoadFailed(true);
            } finally {
                if (isMounted) setLoading(false);
            }
        }

        void fetchNews();
        return () => {
            isMounted = false;
        };
    }, [attempt, community, list, text]);

    /** Appends the articles after the last loaded one. */
    async function loadMore() {
        if (nextBefore === null || loadingMore) return;
        setLoadingMore(true);
        setLoadMoreFailed(false);
        try {
            const page = (await loadPage(list, text, community, nextBefore)).data ?? [];
            // An article that was waiting for its check at the top can come again at its normal place.
            setArticles((current) => [...current, ...page.filter((item) => !current.some((known) => known.id === item.id))]);
            setNextBefore(getNextBefore(page));
        } catch (err) {
            console.error('Failed to load more articles:', err);
            setLoadMoreFailed(true);
        } finally {
            setLoadingMore(false);
        }
    }

    return { articles, setArticles, loading, loadFailed, reload: () => setAttempt((x) => x + 1), hasMore: nextBefore !== null, loadingMore, loadMoreFailed, loadMore };
}

/** A page that is not full is the last one. Kept apart from the list, so deleting an article does not move the position. */
function getNextBefore(page: BasicArticle[]) {
    return page.length < PAGE_SIZE ? null : page[page.length - 1].id;
}
