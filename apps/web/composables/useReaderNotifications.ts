import type { HubConnection } from "@microsoft/signalr";
import type {
  ListResponse,
  ReaderNotification,
  ReaderNotificationPush,
  UnreadNotificationCount
} from "~/types/public";

let notificationHubConnection: HubConnection | null = null;
let notificationHubStartPromise: Promise<void> | null = null;

export function useReaderNotifications() {
  const notifications = useState<ReaderNotification[]>("reader-notifications", () => []);
  const unreadCount = useState("reader-notification-unread-count", () => 0);
  const isLoadingNotifications = useState("reader-notifications-loading", () => false);
  const notificationNextCursor = useState<string | null>("reader-notifications-next-cursor", () => null);
  const hasMoreNotifications = useState("reader-notifications-has-more", () => false);
  const { accessToken, authHeaders, isLoggedIn } = useReaderAuth();

  async function refreshUnreadCount() {
    if (!isLoggedIn.value) {
      notifications.value = [];
      notificationNextCursor.value = null;
      hasMoreNotifications.value = false;
      unreadCount.value = 0;
      return 0;
    }

    const payload = await $fetch<UnreadNotificationCount>("/api/v1/me/notifications/unread-count", {
      headers: authHeaders()
    });
    unreadCount.value = payload.unreadCount;
    return unreadCount.value;
  }

  async function loadNotifications(options: { append?: boolean } = {}) {
    if (!isLoggedIn.value) {
      notifications.value = [];
      notificationNextCursor.value = null;
      hasMoreNotifications.value = false;
      unreadCount.value = 0;
      return notifications.value;
    }

    if (options.append && !notificationNextCursor.value) {
      return notifications.value;
    }

    isLoadingNotifications.value = true;
    try {
      const query = new URLSearchParams({ pageSize: "20" });
      if (options.append && notificationNextCursor.value) {
        query.set("cursor", notificationNextCursor.value);
      }

      const payload = await $fetch<ListResponse<ReaderNotification>>(`/api/v1/me/notifications?${query}`, {
        headers: authHeaders()
      });
      const items = payload.items ?? [];
      notifications.value = options.append
        ? [...notifications.value, ...items.filter((item) => !notifications.value.some((current) => current.id === item.id))]
        : items;
      notificationNextCursor.value = payload.nextCursor ?? null;
      hasMoreNotifications.value = Boolean(payload.hasMore);
      await refreshUnreadCount();
      return notifications.value;
    } finally {
      isLoadingNotifications.value = false;
    }
  }

  async function loadMoreNotifications() {
    return loadNotifications({ append: true });
  }

  async function markRead(id: string) {
    const current = notifications.value.find((item) => item.id === id);
    await $fetch(`/api/v1/me/notifications/${id}/read`, {
      method: "POST",
      headers: authHeaders()
    });
    notifications.value = notifications.value.map((item) => item.id === id ? { ...item, isRead: true } : item);
    if (current && !current.isRead) {
      unreadCount.value = Math.max(0, unreadCount.value - 1);
    }
  }

  async function markAllRead() {
    const payload = await $fetch<{ read: number; unreadCount: number }>("/api/v1/me/notifications/read-all", {
      method: "POST",
      headers: authHeaders()
    });
    notifications.value = notifications.value.map((item) => ({ ...item, isRead: true }));
    unreadCount.value = payload.unreadCount;
    return payload;
  }

  async function deleteNotification(id: string) {
    await $fetch(`/api/v1/me/notifications/${id}`, {
      method: "DELETE",
      headers: authHeaders()
    });
    const removed = notifications.value.find((item) => item.id === id);
    notifications.value = notifications.value.filter((item) => item.id !== id);
    if (removed && !removed.isRead) {
      unreadCount.value = Math.max(0, unreadCount.value - 1);
    }
  }

  async function deleteReadNotifications() {
    const payload = await $fetch<{ deleted: number }>("/api/v1/me/notifications/read", {
      method: "DELETE",
      headers: authHeaders()
    });
    notifications.value = notifications.value.filter((item) => !item.isRead);
    return payload;
  }

  async function connectRealtime() {
    if (!import.meta.client || !isLoggedIn.value || !accessToken.value) {
      return;
    }

    if (notificationHubConnection?.state === "Connected" || notificationHubStartPromise) {
      return notificationHubStartPromise;
    }

    const { HubConnectionBuilder, LogLevel } = await import("@microsoft/signalr");
    notificationHubConnection = new HubConnectionBuilder()
      .withUrl("/api/hubs/notifications", {
        accessTokenFactory: () => accessToken.value
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    notificationHubConnection.on("notificationReceived", (payload: ReaderNotificationPush) => {
      notifications.value = [
        payload,
        ...notifications.value.filter((item) => item.id !== payload.id)
      ].slice(0, 50);
      unreadCount.value = payload.unreadCount;
    });

    notificationHubConnection.on("notificationUnreadCountChanged", (payload: UnreadNotificationCount) => {
      unreadCount.value = payload.unreadCount;
    });

    notificationHubConnection.onreconnected(() => {
      refreshUnreadCount().catch(() => undefined);
    });

    notificationHubStartPromise = notificationHubConnection
      .start()
      .catch((error) => {
        console.warn("Notification hub connection failed.", error);
        notificationHubConnection = null;
      })
      .finally(() => {
        notificationHubStartPromise = null;
      });

    return notificationHubStartPromise;
  }

  async function disconnectRealtime() {
    if (!notificationHubConnection) {
      return;
    }

    const currentConnection = notificationHubConnection;
    notificationHubConnection = null;
    notificationHubStartPromise = null;
    await currentConnection.stop().catch(() => undefined);
  }

  return {
    notifications,
    unreadCount,
    isLoadingNotifications,
    hasMoreNotifications,
    refreshUnreadCount,
    loadNotifications,
    loadMoreNotifications,
    markRead,
    markAllRead,
    deleteNotification,
    deleteReadNotifications,
    connectRealtime,
    disconnectRealtime
  };
}
