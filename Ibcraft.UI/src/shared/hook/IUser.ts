interface User {
    id?: string;
    name?: string;
    minecraftUsername?: string | null;
    avatarIco?: string | null;
    roles?: string[];
    isBanned?: boolean;
    gameBan?: { reason: string; expiresAtUnixMs: number | null } | null;
    minecraftWhitelisted?: boolean | null;
    requiresNickname?: boolean;
    canEditNickname?: boolean;
    createdAt?: string | null;
}


type TypefetchRegister = {
    confirmPassword: string;
    email: string;
    nikname: string;
    password: string;
}


export type {User, TypefetchRegister};
