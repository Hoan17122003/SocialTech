import type { BasicArticle } from '@/features/articles/contracts';
import { getArticleCategory } from './article.utils';

export function filterNewsArticles(articles: BasicArticle[], activeTab: string, hiddenArticleIds: number[]) {
    return articles.filter(
        (article) => !hiddenArticleIds.includes(article.id) && (activeTab === 'All' || getArticleCategory(article) === activeTab),
    );
}
