import { ArticleComposer } from '@/features/articles/components/create-article/article-composer';

export default async function CreateArticlePage({ searchParams }: { searchParams: Promise<{ community?: string | string[] }> }) {
    const { community } = await searchParams;

    return <ArticleComposer titlePage="Tạo bài viết" mode="new" communityId={typeof community === 'string' ? community : undefined} />;
}
