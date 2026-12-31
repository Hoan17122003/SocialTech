import { appConfig } from '@/common/config/env';
import { ApiError, type ApiErrorPayload } from '@/common/types/api';
import { tokenStorage } from '@/shared/api/token-storage';
import { isAccessTokenExpired } from '@/shared/auth/role-utils';
import { resolveApiAuthentication } from '@/shared/security/security-resolver';
import { globalLoadingStore } from '@/shared/ui/global-loading-store';

type RequestOptions = RequestInit & {
    // Leave `auth` undefined for the central API security config to decide.
    // Pass true/false only when a call intentionally overrides the shared rule.
    auth?: boolean;
    retryOnUnauthorized?: boolean;
    showGlobalLoading?: boolean;
};

type RequestBody = BodyInit | object | number | boolean | null | undefined;

async function parseResponse<T>(response: Response): Promise<T> {
    const contentType = response.headers.get('content-type') ?? '';
    const canParseJson = contentType.includes('application/json');
    const payload = canParseJson ? ((await response.json()) as T | ApiErrorPayload) : null;

    if (!response.ok) {
        const errorPayload = (payload ?? {}) as ApiErrorPayload;
        throw new ApiError(response.status, errorPayload.message ?? 'Request failed', errorPayload.errors ?? []);
    }

    return payload as T;
}

let pendingRefresh: Promise<string | null> | null = null;

/**
 * Returns a token newer than the refused one, or null. Requests that fail together share one refresh, and a token that
 * another request or tab already replaced is simply used.
 */
export async function refreshAccessToken(refusedToken: string | null) {
    const current = tokenStorage.get();
    if (current && current !== refusedToken) return current;
    if (!refusedToken) return null;

    pendingRefresh ??= requestAccessToken(refusedToken).finally(() => {
        pendingRefresh = null;
    });
    return pendingRefresh;
}

/** For connections, which cannot repeat a refused request with a new token themselves. */
export async function getFreshAccessToken() {
    const token = tokenStorage.get();
    return (isAccessTokenExpired(token) ? await refreshAccessToken(token) : token) ?? '';
}

async function requestAccessToken(accessToken: string) {
    const response = await fetch(`${appConfig.apiBaseUrl}/api/Auth/accessToken-generate`, {
        method: 'POST',
        credentials: 'include',
        cache: 'no-store',
        headers: {
            'Content-Type': 'application/json',
        },
        body: JSON.stringify(accessToken),
    });

    if (!response.ok) {
        // Only 401 means that the session ended; a server that is down must not sign anyone out.
        if (response.status === 401 && tokenStorage.get() === accessToken) tokenStorage.clear();
        return null;
    }

    const payload = (await response.json()) as {
        success?: boolean;
        data?: string | { accessToken?: string };
        accessToken?: string;
    };

    const nextToken =
        typeof payload.data === 'string' ? payload.data : (payload.data?.accessToken ?? payload.accessToken ?? null);

    if (nextToken) {
        tokenStorage.set(nextToken);
    }

    return nextToken;
}

async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
    const { auth, retryOnUnauthorized = true, showGlobalLoading = true, headers, ...rest } = options;
    const apiPolicy = resolveApiAuthentication(path);
    const shouldAttachAuth = auth ?? apiPolicy.auth;
    const nextHeaders = new Headers(headers);
    const isFormData = rest.body instanceof FormData;

    if (!isFormData && !nextHeaders.has('Content-Type')) {
        nextHeaders.set('Content-Type', 'application/json');
    }

    const token = shouldAttachAuth ? tokenStorage.get() : null;

    if (token) {
        nextHeaders.set('Authorization', `Bearer ${token}`);
    }

    if (showGlobalLoading) {
        globalLoadingStore.start();
    }

    try {
        const response = await fetch(`${appConfig.apiBaseUrl}${path}`, {
            ...rest,
            headers: nextHeaders,
            credentials: 'include',
            cache: 'no-store',
        });

        if (response.status === 401 && shouldAttachAuth && retryOnUnauthorized) {
            const nextToken = await refreshAccessToken(token);

            if (nextToken) {
                return request<T>(path, {
                    ...options,
                    retryOnUnauthorized: false,
                });
            }
        }

        return parseResponse<T>(response);
    } finally {
        if (showGlobalLoading) {
            globalLoadingStore.stop();
        }
    }
}

export const httpClient = {
    get<T>(path: string, options?: RequestOptions) {
        return request<T>(path, { ...options, method: 'GET' });
    },
    post<T>(path: string, body?: RequestBody, options?: RequestOptions) {
        return request<T>(path, {
            ...options,
            method: 'POST',
            body: body instanceof FormData || typeof body === 'string' ? body : JSON.stringify(body),
        });
    },
    put<T>(path: string, body?: RequestBody, options?: RequestOptions) {
        return request<T>(path, {
            ...options,
            method: 'PUT',
            body: body instanceof FormData || typeof body === 'string' ? body : JSON.stringify(body),
        });
    },
    delete<T>(path: string, options?: RequestOptions) {
        return request<T>(path, {
            ...options,
            method: 'DELETE',
        });
    },
};
