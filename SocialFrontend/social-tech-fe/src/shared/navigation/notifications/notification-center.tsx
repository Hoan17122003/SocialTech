'use client';

import { NotificationBellButton } from '@/shared/navigation/notifications/notification-bell-button';
import { NotificationPanel } from '@/shared/navigation/notifications/notification-panel';
import { NotificationToastList } from '@/shared/navigation/notifications/notification-toast-list';
import { useNotificationCenter } from '@/shared/navigation/notifications/use-notification-center';

export function NotificationCenter() {
    const {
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
    } = useNotificationCenter();

    return (
        <>
            <NotificationToastList
                items={toastNotifications}
                onClick={(toast) => {
                    dismissToast(toast.toastId);
                    handleNotificationClick(toast);
                }}
            />

            <div className="relative" ref={notifRef}>
                <NotificationBellButton
                    isOpen={isNotifOpen}
                    onClick={handleNotificationPanelToggle}
                    unreadCount={unreadCount}
                />
                <NotificationPanel
                    isOpen={isNotifOpen}
                    hasOlder={hasOlder}
                    onLoadOlder={() => void handleLoadOlder()}
                    items={displayNotifications}
                    onClearAll={() => void handleClearAll()}
                    onItemClick={handleNotificationClick}
                    onMarkAllRead={() => void handleMarkAllRead()}
                    onMarkRead={(id) => void handleMarkRead([id])}
                    unreadCount={unreadCount}
                />
            </div>
        </>
    );
}
