'use client';

import { useEffect, useRef, useState } from 'react';
import { usePathname, useRouter } from 'next/navigation';
import { APP_ROUTES } from '@/common/constants/app-routes';
import { browserStorage } from '@/common/utils/browser-storage';
import { useAuth } from '@/providers/auth-provider';
import { refreshAccessToken } from '@/shared/api/http-client';
import { createNotificationHubConnection } from '@/shared/api/realtime-client';
import { tokenStorage } from '@/shared/api/token-storage';
import type {
    NotificationItem,
    SignalRNotificationPayload,
    ToastNotification,
} from '@/shared/navigation/notifications/notification-center.types';
import { toNotificationItem } from '@/shared/navigation/notifications/notification-center.utils';

// Earlier versions kept the list here, where the next user of the browser could read it.
const OLD_STORAGE_KEY = 'social-tech.notifications';

/** What the server sends at once. */
const PAGE_SIZE = 50;

type NotificationHubConnection = ReturnType<typeof createNotificationHubConnection>;

export function useNotificationCenter() {
    const pathname = usePathname();
    const pathnameRef = useRef(pathname);
    const router = useRouter();
    const { accessToken, isHydrated, logout } = useAuth();
    const [notifications, setNotifications] = useState<NotificationItem[]>([]);
    const [hasOlder, setHasOlder] = useState(false);
    const [toastNotifications, setToastNotifications] = useState<ToastNotification[]>([]);
    const [isNotifOpen, setIsNotifOpen] = useState(false);
    const notifRef = useRef<HTMLDivElement>(null);
    const toastTimeoutsRef = useRef<Map<string, ReturnType<typeof setTimeout>>>(new Map());
    const connectionRef = useRef<NotificationHubConnection | null>(null);

    useEffect(() => {
        pathnameRef.current = pathname;
    }, [pathname]);

    useEffect(() => {
        if (!isHydrated || !accessToken || typeof window === 'undefined' || !('Notification' in window)) {
            return;
        }

        if (window.Notification.permission === 'default') {
            void window.Notification.requestPermission().catch(() => undefined);
        }
    }, [accessToken, isHydrated]);

    useEffect(() => {
        const isGuestRoute = pathnameRef.current === APP_ROUTES.login || pathnameRef.current === APP_ROUTES.register;
        if (!isHydrated || !accessToken || isGuestRoute) {
            return;
        }

        browserStorage.remove(OLD_STORAGE_KEY);
        const connection = createNotificationHubConnection();
        connectionRef.current = connection;
        let isDisposed = false;
        let hasStarted = false;

        const showToastNotification = (notification: NotificationItem) => {
            const toastId = `${notification.id}-${Date.now()}`;
            const toast: ToastNotification = { ...notification, toastId };

            setToastNotifications((current) => [toast, ...current].slice(0, 3));

            const timeoutId = setTimeout(() => {
                setToastNotifications((current) => current.filter((item) => item.toastId !== toastId));
                toastTimeoutsRef.current.delete(toastId);
            }, 4500);

            toastTimeoutsRef.current.set(toastId, timeoutId);
        };

        const showBrowserNotification = (notification: NotificationItem) => {
            if (typeof window === 'undefined' || !('Notification' in window)) {
                return;
            }

            if (window.Notification.permission !== 'granted') {
                return;
            }

            try {
                const browserNotification = new window.Notification(notification.title, {
                    body: notification.description,
                    tag: notification.id,
                });

                browserNotification.onclick = () => {
                    window.focus();
                    if (notification.href) {
                        router.push(notification.href);
                    }
                    void connection.invoke('MarkNotificationAsRead', [Number(notification.id)]).catch(() => undefined);
                    browserNotification.close();
                };
            } catch (error) {
                console.warn('Failed to show browser notification.', error);
            }
        };

        const handleNotificationReceived = (payload: SignalRNotificationPayload) => {
            const nextNotification = toNotificationItem(payload);

            setNotifications((current) => [
                nextNotification,
                ...current.filter((item) => item.id !== nextNotification.id),
            ]);

            showToastNotification(nextNotification);
            showBrowserNotification(nextNotification);
        };

        const handleNotificationsRead = (notificationIds: Array<string | number>) => {
            const readIds = new Set(notificationIds.map((notificationId) => String(notificationId)));
            setNotifications((current) =>
                current.map((item) => (readIds.has(item.id) ? { ...item, isRead: true } : item)),
            );
        };

        connection.on('notificationReceived', handleNotificationReceived);
        connection.on('notificationsRead', handleNotificationsRead);

        const loadNotifications = async () => {
            const items = (await connection.invoke('GetMyNotifications')) as SignalRNotificationPayload[];
            if (isDisposed) return;
            setNotifications(items.map(toNotificationItem));
            setHasOlder(items.length === PAGE_SIZE);
        };
        // Whatever was sent while the connection was down is only on the server.
        connection.onreconnected(() => {
            loadNotifications().catch((error) => console.warn('Notifications could not be reloaded.', error));
        });

        async function startConnection(hubConnection: NotificationHubConnection, isRetry = false) {
            try {
                await hubConnection.start();
                hasStarted = true;

                await loadNotifications();
            } catch (error: unknown) {
                console.error('Failed to connect to notification hub.', error);
                const errorStr = String(error);
                if (errorStr.includes('401') || errorStr.includes('Unauthorized')) {
                    if (isDisposed) return;
                    const token = isRetry ? null : await refreshAccessToken(tokenStorage.get()).catch(() => null);
                    if (token && !isDisposed) return startConnection(hubConnection, true);
                    // The token is only gone when the server ended the session; anything else is a passing problem.
                    if (tokenStorage.get()) return;
                    try {
                        await logout();
                    } finally {
                        router.push(APP_ROUTES.login);
                    }
                }
            }
        }

        void startConnection(connection);

        return () => {
            isDisposed = true;
            connection.off('notificationReceived', handleNotificationReceived);
            connection.off('notificationsRead', handleNotificationsRead);
            if (connectionRef.current === connection) {
                connectionRef.current = null;
            }

            if (!hasStarted) {
                return;
            }

            void connection.stop().catch((error: unknown) => {
                console.error('Failed to stop notification hub connection.', error);
            });
        };
    }, [accessToken, isHydrated, logout, router]);

    useEffect(() => {
        const toastTimeouts = toastTimeoutsRef.current;

        return () => {
            toastTimeouts.forEach((timeoutId) => clearTimeout(timeoutId));
            toastTimeouts.clear();
        };
    }, []);

    useEffect(() => {
        function handleClickOutside(event: MouseEvent) {
            if (notifRef.current && !notifRef.current.contains(event.target as Node)) {
                setIsNotifOpen(false);
            }
        }

        document.addEventListener('mousedown', handleClickOutside);
        return () => document.removeEventListener('mousedown', handleClickOutside);
    }, []);

    const dismissToast = (toastId: string) => {
        const timeoutId = toastTimeoutsRef.current.get(toastId);
        if (timeoutId) {
            clearTimeout(timeoutId);
            toastTimeoutsRef.current.delete(toastId);
        }

        setToastNotifications((current) => current.filter((item) => item.toastId !== toastId));
    };

    /** The server answers with "notificationsRead" on every open tab, which is what updates the list. */
    const handleMarkRead = async (ids: string[]) => {
        const unreadIds = notifications
            .filter((item) => !item.isRead && ids.includes(item.id))
            .map((item) => Number(item.id));
        if (unreadIds.length === 0) return;
        try {
            await connectionRef.current?.invoke('MarkNotificationAsRead', unreadIds);
        } catch (error) {
            console.error('Failed to mark notifications as read.', error);
        }
    };

    const handleMarkAllRead = () => handleMarkRead(notifications.map((item) => item.id));

    const handleClearAll = async () => {
        const connection = connectionRef.current;
        if (!connection || !window.confirm('Xóa toàn bộ thông báo?')) return;
        try {
            await connection.invoke('ClearMyNotifications');
            setNotifications([]);
            setHasOlder(false);
        } catch (error) {
            console.error('Failed to clear notifications.', error);
        }
    };

    const handleLoadOlder = async () => {
        const oldestId = Math.min(...notifications.map((item) => Number(item.id)));
        try {
            const items = (await connectionRef.current?.invoke('GetOlderNotifications', oldestId)) as
                | SignalRNotificationPayload[]
                | undefined;
            if (!items) return;
            const older = items.map(toNotificationItem);
            setNotifications((current) => [...current, ...older.filter((x) => !current.some((y) => y.id === x.id))]);
            setHasOlder(items.length === PAGE_SIZE);
        } catch (error) {
            console.error('Failed to load older notifications.', error);
        }
    };

    const handleNotificationPanelToggle = () => setIsNotifOpen(!isNotifOpen);

    const handleNotificationClick = (item: NotificationItem) => {
        void handleMarkRead([item.id]);
        if (item.href) {
            router.push(item.href);
        }

        setIsNotifOpen(false);
    };

    const displayNotifications = isHydrated ? notifications : [];
    const unreadCount = displayNotifications.filter((item) => !item.isRead).length;

    return {
        displayNotifications,
        dismissToast,
        handleClearAll,
        handleLoadOlder,
        hasOlder,
        handleMarkAllRead,
        handleNotificationClick,
        handleNotificationPanelToggle,
        handleMarkRead,
        isNotifOpen,
        notifRef,
        toastNotifications,
        unreadCount,
    };
}
