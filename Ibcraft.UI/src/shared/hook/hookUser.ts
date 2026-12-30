import axios from "axios";
import api, { endSession } from "../api/api";
import Cookies from "js-cookie";
import { TypefetchRegister, User } from "./IUser";

const AUTH_STATE_CHANGED_EVENT = "auth-state-changed";

const notifyAuthStateChanged = () => {
    if (typeof window !== "undefined") {
        window.dispatchEvent(new Event(AUTH_STATE_CHANGED_EVENT));
    }
};

const needsMinecraftNickname = (user: User | null) => {
    if (!user) {
        return false;
    }

    const name = user.name?.trim();

    return user.requiresNickname === true ||
        !name ||
        /^telegram.+@external\.ibcraft\.local$/i.test(name) ||
        /^discord.+@external\.ibcraft\.local$/i.test(name) ||
        /^google.+@external\.ibcraft\.local$/i.test(name);
};

const fetchUser = async () => {
    try {
        const response = await api.get('/api/auth/get-me');
        return response.data;
    } catch {
        return null;
    };
};

const fetchLogout = async () => {
    try {
        const response = await endSession("/api/auth/logout");
        notifyAuthStateChanged();
        return { data: response.data, status: response.status };
    } catch (error) {
        if(axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        } else {
            return { data: null, status: 500 };
        }
    }
};

const fetchLogin = async (payload: { email: string, password: string }) => {
    try {
        const response = await api.post('/login', payload);
        return { data: response.data, status: response.status };
    } catch (error) {
        if(axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        } else {
            return { data: null, status: 500 };
        }
    }
};

const fetchForgotPassword = async (payload: { email: string }) => {
    try {
        const response = await api.post('/forgot', payload);
        return { data: response.data, status: response.status };
    } catch (error) {
        if(axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        } else {
            return { data: null, status: 500 };
        }
    }
};

const fetchRegister = async (payload: TypefetchRegister) => {
   try {
    const response = await api.post("/register", payload);
    return { data: response.data, status: response.status}
   } catch (error) {
    if(axios.isAxiosError(error) && error.response) {
        return { data: null, status: error.response.status };
    } else {
        return { data: null, status: 500 };
    }
   }
}

const fetctTokenReset = async (payload: {email: string, token: string}) => {
    try {
        const response = await api.post("/reset-token", payload);
        return { data: response.data, status: response.status}
    } catch (error) {
        if(axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        } else {
            return { data: null, status: 500 };
        }
    }
}

const fetchResetPassword = async (payload: {token: string, newPassword: string, confirmPassword: string}) => {  
    try {
        const response = await api.put("/reset", payload);
        return { data: response.data, status: response.status}
    } catch (error) {
        if(axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        } else {
            return { data: null, status: 500 };
        }
    }
}

const fetchCheckToken = async () => {
    try {
        const response = await api.get('/chack-token')
        return { data: response.data, status: response.status };
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            Cookies.remove("dragonkey");
            return { data: null, status: error.response.status };
        } else {
            Cookies.remove("dragonkey");
            return { data: null, status: 500 };
        }    
    }
};

const fetchUpdateUserAvatar = async (payload: {file: FormData}) => {
    try {
        const response = await api.put('/api/auth/update-avatar', payload.file,
            {
                headers: {
                  "Content-Type": "multipart/form-data",
                },
                withCredentials: true,
            },
            
        );
        notifyAuthStateChanged();
        return { data: response.data, status: response.status }
    } catch (error) {
        if (axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        } else {
            return { data: null, status: 500 };
        } 
    }   
}

const fetchUpdateNikname = async (payload: { newNikname: string }) => {
    try {
        const response = await api.put('/api/auth/nikname-update', payload);
        notifyAuthStateChanged();
        return { data: response.data, status: response.status };
    } catch (error) {
        if(axios.isAxiosError(error) && error.response) {
            return { data: null, status: error.response.status };
        } else {
            return { data: null, status: 500 };
        }
    }
};

const googleAuth = (returnUrl?: string) => {
    externalAuth("google", typeof returnUrl === "string" ? returnUrl : undefined);
}

const discordAuth = (returnUrl?: string) => {
    externalAuth("discord", typeof returnUrl === "string" ? returnUrl : undefined);
}

const externalAuth = (provider: "google" | "discord", returnUrl?: string) => {
    const apiUrl = process.env.NEXT_PUBLIC_SERVER_URL_HTTP ?? "";
    const normalizedApiUrl = apiUrl.endsWith("/") ? apiUrl.slice(0, -1) : apiUrl;
    const nextReturnUrl = encodeURIComponent(returnUrl ?? window.location.origin);

    window.location.href = normalizedApiUrl + "/api/auth/" + provider + "?returnUrl=" + nextReturnUrl;
}

export  { 
    fetchUser, 
    fetchLogin, 
    fetchCheckToken, 
    fetchRegister, 
    fetchForgotPassword, 
    fetctTokenReset, 
    fetchResetPassword, 
    fetchUpdateUserAvatar, 
    fetchUpdateNikname,
    fetchLogout,
    AUTH_STATE_CHANGED_EVENT,
    needsMinecraftNickname,
    googleAuth,
    discordAuth };
