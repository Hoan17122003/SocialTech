export function toQueryString(params: Record<string, string | number | boolean | undefined | null>) {
    const searchParams = new URLSearchParams();

    Object.entries(params).forEach(([key, value]) => {
        if (value === undefined || value === null || value === '') {
            return;
        }

        searchParams.set(key, String(value));
    });

    const result = searchParams.toString();
    return result ? `?${result}` : '';
}
