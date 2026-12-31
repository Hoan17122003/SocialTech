import { NewComposer } from '@/features/articles/components/news/news-composer';

export default async function NewsPage({ searchParams }: { searchParams: Promise<{ text?: string | string[] }> }) {
    const { text } = await searchParams;

    return <NewComposer searchText={typeof text === 'string' ? text.trim() : ''} />;
}
