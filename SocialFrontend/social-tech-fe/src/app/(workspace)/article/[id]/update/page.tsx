import { ArticleEditForm } from '@/features/articles/components/article-edit-form';

export default async function UpdateArticlePage({ params }: { params: Promise<{ id: string }> }) {
    const { id } = await params;

    return <ArticleEditForm articleId={Number(id)} />;
}
