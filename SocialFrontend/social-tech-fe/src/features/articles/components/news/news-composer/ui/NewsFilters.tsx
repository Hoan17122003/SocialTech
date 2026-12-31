import type { NewsList } from '../hooks/useNewsFeed';

const LISTS: [NewsList, string][] = [
    ['Latest', 'Mới nhất'],
    ['Followed', 'Đang theo dõi'],
    ['Saved', 'Đã lưu'],
    ['Own', 'Bài của tôi'],
];

type Props = {
    list: NewsList;
    onListChange: (list: NewsList) => void;
    categories: string[];
    activeTab: string;
    onTabChange: (tab: string) => void;
};

export function NewsFilters({ list, onListChange, categories, activeTab, onTabChange }: Props) {
    return (
        <div className="mt-6 space-y-4">
            {list !== 'Community' && (
                <div className="flex flex-wrap gap-5 border-b border-[var(--line)] text-sm font-bold">
                    {LISTS.map(([key, label]) => (
                        <button
                            key={key}
                            type="button"
                            aria-pressed={list === key}
                            onClick={() => onListChange(key)}
                            className={`-mb-px cursor-pointer border-b-2 pb-2.5 transition ${list === key ? 'border-[var(--accent)] text-[var(--accent)]' : 'border-transparent text-[var(--muted)] hover:text-[var(--foreground)]'}`}
                        >
                            {label}
                        </button>
                    ))}
                </div>
            )}
            <div className="flex flex-wrap gap-2.5">
                {categories.map((tab) => (
                    <button
                        key={tab}
                        type="button"
                        onClick={() => onTabChange(tab)}
                        className={`rounded-full px-4 py-2 text-xs font-bold transition-all ${activeTab === tab ? 'bg-gradient-to-r from-indigo-500 to-cyan-500 text-white shadow-[0_0_12px_rgba(99,102,241,0.3)]' : 'border border-[var(--line)] bg-[var(--surface)] text-[var(--foreground)] hover:bg-[var(--bg-hover)]'}`}
                    >
                        {tab === 'All' ? 'Tất cả' : tab}
                    </button>
                ))}
            </div>
        </div>
    );
}
