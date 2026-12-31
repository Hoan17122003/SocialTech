import { CommunityPage } from '@/features/communities/components/community-page';

export default async function CommunityDetailPage({ params }: { params: Promise<{ id: string }> }) {
    const { id } = await params;

    return <CommunityPage key={id} communityId={Number(id)} />;
}
