import axios from "axios";
import api, { endSession } from "../api/api";
import type { AdminStats } from "../lib/requestStats";

type AdminUser = {
    id: string;
    email: string;
    name: string;
    minecraftUsername?: string | null;
    avatarIco?: string | null;
    roles: string[];
};

type AdminManagedUser = {
    id: string;
    username: string;
    email: string;
    createdAt: string | null;
    minecraftUsername: string | null;
    avatarIco?: string | null;
    permissions: { canEdit: boolean; canChangeRole: boolean; canModerate: boolean; canDelete: boolean; canResetPassword?: boolean; canEditEmail?: boolean };
    nicknameIdentityLinked?: boolean;
    canEditNickname?: boolean;
    role: string;
    roles: string[];
    isBanned: boolean;
};

type AdminUpdateUserPayload = {
    nickname: string;
    email: string;
    role?: string;
};

type AdminNotification = {
    id: string;
    title: string;
    message: string;
    type: "request" | "warning" | "user" | "system";
    link?: string | null;
    createdAt: string;
    isRead: boolean;
};

type SocialSettings = {
    telegramUrl: string;
    discordUrl: string;
    minecraftVersion: string;
    modpackUrl: string;
    useSkinHeads?: boolean;
    updatedAt?: string;
};

const fetchAdminMe = async () => {
    try {
        const response = await api.get<AdminUser>("/api/admin/me");
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const fetchAdminLogin = async (payload: { email: string; password: string }) => {
    try {
        const response = await api.post<AdminUser>("/api/admin/login", payload);
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const fetchAdminLogout = async () => {
    try {
        const response = await endSession("/api/admin/logout");
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const fetchAdminUsers = async (search?: string, role?: string) => {
    try {
        const response = await api.get<AdminManagedUser[]>("/api/admin/users", {
            params: { search: search || undefined, role: role || undefined },
        });
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const updateAdminUser = async (id: string, payload: AdminUpdateUserPayload) => {
    try {
        const response = await api.put<AdminManagedUser>(`/api/admin/users/${id}`, payload);
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const updateAdminUserPassword = async (id: string, password: string, confirmPassword: string) => {
    try {
        const response = await api.patch(`/api/admin/users/${id}/password`, {
            password,
            confirmPassword,
        });
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const toggleAdminUserBan = async (id: string, isBanned: boolean) => {
    try {
        const response = await api.patch<AdminManagedUser>(`/api/admin/users/${id}/ban`, {
            isBanned,
        }, { headers: { "X-IBCraft-Panel": "minecraft" } });
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const deleteAdminUser = async (id: string) => {
    try {
        const response = await api.delete(`/api/admin/users/${id}`);
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const fetchAdminNotifications = async () => {
    try {
        const response = await api.get<AdminNotification[]>("/api/admin/notifications");
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const fetchAdminUnreadNotificationCount = async () => {
    try {
        const response = await api.get<{ count: number }>("/api/admin/notifications/unread-count");
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const markAdminNotificationRead = async (id: string) => {
    try {
        const response = await api.patch(`/api/admin/notifications/${id}/read`);
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const markAllAdminNotificationsRead = async () => {
    try {
        const response = await api.post("/api/admin/notifications/read-all");
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const fetchAdminStats = async (year: number, month: number) => {
    try {
        const response = await api.get<AdminStats>("/api/admin/stats", { params: { year, month } });
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const fetchSocialSettings = async () => {
    try {
        const response = await api.get<SocialSettings>("/api/admin/settings/social");
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const updateSocialSettings = async (payload: Omit<SocialSettings, "updatedAt">) => {
    try {
        const response = await api.put<SocialSettings>("/api/admin/settings/social", payload);
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

const fetchPublicSiteSettings = async () => {
    try {
        const response = await api.get<Omit<SocialSettings, "updatedAt">>("/api/site/settings");
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        }

        return { data: null, status: 500 };
    }
};

export type { AdminManagedUser, AdminUpdateUserPayload, AdminUser, AdminNotification, AdminStats, SocialSettings };
export {
    deleteAdminUser,
    fetchAdminLogin,
    fetchAdminLogout,
    fetchAdminMe,
    fetchAdminUsers,
    toggleAdminUserBan,
    updateAdminUser,
    updateAdminUserPassword,
    fetchAdminNotifications,
    fetchAdminUnreadNotificationCount,
    markAdminNotificationRead,
    markAllAdminNotificationsRead,
    fetchAdminStats,
    fetchSocialSettings,
    updateSocialSettings,
    fetchPublicSiteSettings,
};
