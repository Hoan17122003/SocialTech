'use client';

import { useMemo, useState } from 'react';
import { useRouter } from 'next/navigation';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { ContentDialog } from '@/features/moderation/components/content-dialog';
import { SectionShell } from '@/shared/ui/section-shell';
import { useNewsFeed, type NewsList } from './news-composer/hooks/useNewsFeed';
import { useNewsInteractions } from './news-composer/hooks/useNewsInteractions';
import { NEWS_CATEGORIES } from './news-composer/constants';
import { filterNewsArticles } from './news-composer/utils/filter.utils';
import { NewsFeedList } from './news-composer/ui/NewsFeedList';
import { NewsFilters } from './news-composer/ui/NewsFilters';
import { NewsNotice } from './news-composer/ui/NewsNotice';
import { NewsEmptyState, NewsError, NewsLoading } from './news-composer/ui/NewsState';

type Props = { searchText?: string; communityId?: number; canManageCommunity?: boolean };

/** The articles page. With a search text from the header it shows what was found instead of the feed; with a community, its articles. */
export function NewComposer({ searchText = '', communityId, canManageCommunity }: Props) {
    const router = useRouter();
    const [list, setList] = useState<NewsList>('Latest');
    const shownList = communityId ? 'Community' : searchText ? 'Search' : list;

    return (
        <NewsPageContent
            key={`${shownList}:${searchText}`}
            list={shownList}
            searchText={searchText}
            communityId={communityId}
            canManageCommunity={canManageCommunity}
            onListChange={(next) => {
                setList(next);
                if (searchText) router.push(APP_ROUTES.news);
            }}
        />
    );
}

type ContentProps = {
    list: NewsList;
    searchText: string;
    communityId?: number;
    canManageCommunity?: boolean;
    onListChange: (list: NewsList) => void;
};

function NewsPageContent({ list, searchText, communityId, canManageCommunity, onListChange }: ContentProps) {
    const { articles, setArticles, loading, loadFailed, reload, hasMore, loadingMore, loadMoreFailed, loadMore } = useNewsFeed(list, searchText, communityId);
    const [activeTab, setActiveTab] = useState('All');
    const interactions = useNewsInteractions({ setArticles });
    const filteredArticles = useMemo(
        () => filterNewsArticles(articles, activeTab, interactions.hiddenArticleIds),
        [activeTab, articles, interactions.hiddenArticleIds],
    );

    return (
        <div className="relative min-h-screen py-6 text-[var(--foreground)]">
            <NewsNotice message={interactions.notice} />
            {interactions.reportArticleId && (
                <ContentDialog
                    kind="report"
                    target={{ articleId: interactions.reportArticleId }}
                    onClose={() => interactions.setReportArticleId(null)}
                />
            )}
            <SectionShell
                eyebrow=""
                title={communityId ? 'Bài viết' : searchText ? `Kết quả cho "${searchText}"` : 'News'}
                description=""
            >
                <NewsFilters
                    categories={NEWS_CATEGORIES as unknown as string[]}
                    activeTab={activeTab}
                    onTabChange={setActiveTab}
                    list={list}
                    onListChange={onListChange}
                />
                {loading ? (
                    <NewsLoading />
                ) : loadFailed ? (
                    <NewsError onRetry={reload} />
                ) : filteredArticles.length === 0 ? (
                    <NewsEmptyState />
                ) : (
                    <NewsFeedList
                        articles={filteredArticles}
                        cardProps={{
                            openMenuArticleId: interactions.openMenuArticleId,
                            commentArticleId: interactions.commentArticleId,
                            deletingArticleId: interactions.deletingArticleId,
                            openReactionArticleId: interactions.openReactionArticleId,
                            onToggleMenu: (articleId) =>
                                interactions.setOpenMenuArticleId((current) =>
                                    current === articleId ? null : articleId,
                                ),
                            onToggleSave: (article) => void interactions.toggleSaveArticle(article),
                            onReport: (articleId) => {
                                interactions.setOpenMenuArticleId(null);
                                interactions.setReportArticleId(articleId);
                            },
                            onHideSimilar: interactions.hideSimilarArticle,
                            onRemoveFromCommunity: canManageCommunity
                                ? (article) => void interactions.removeFromCommunity(article)
                                : undefined,
                            onDelete: (article) => void interactions.deleteArticle(article),
                            onOpenReactionPicker: interactions.openReactionPicker,
                            onScheduleCloseReactionPicker: interactions.scheduleCloseReactionPicker,
                            onSelectReaction: (article, reaction) => void interactions.selectReaction(article, reaction),
                            onToggleComments: (articleId) =>
                                interactions.setCommentArticleId((current) =>
                                    current === articleId ? null : articleId,
                                ),
                        }}
                    />
                )}
                {hasMore && (
                    <div className="mt-6 flex flex-col items-center gap-2">
                        {loadMoreFailed && (
                            <p role="alert" className="text-xs text-rose-500">
                                Không tải được thêm bài viết. Vui lòng thử lại.
                            </p>
                        )}
                        <button
                            type="button"
                            disabled={loadingMore}
                            onClick={() => void loadMore()}
                            className="rounded-full border border-[var(--line)] px-5 py-2 text-sm font-bold text-[var(--foreground)] transition hover:bg-[var(--bg-hover)] disabled:opacity-50"
                        >
                            {loadingMore ? 'Đang tải...' : 'Tải thêm'}
                        </button>
                    </div>
                )}
            </SectionShell>
        </div>
    );
}
