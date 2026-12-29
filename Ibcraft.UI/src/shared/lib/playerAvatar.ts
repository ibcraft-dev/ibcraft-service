export type AvatarSource = {
    minecraftUsername?: string | null;
    avatarIco?: string | null;
};

function customAvatar(path: string | null | undefined, serverUrl: string) {
    if (!path || path.length > 2048 || /[\u0000-\u001f\u007f\\]/.test(path)) return null;
    if (/^\/static\/avatars\/[a-z0-9_-]+\.(?:png|jpe?g|gif|webp)$/i.test(path)) {
        return serverUrl.replace(/\/+$/, "") + path;
    }
    // Existing OAuth images are absolute. Never append them to our own origin.
    if (/^https:\/\/cdn\.discordapp\.com\/avatars\/\d+\/[a-z0-9_-]+\.png$/i.test(path) ||
        /^https:\/\/(?:t\.me\/i\/userpic|telegram\.org\/file)\/[a-z0-9_/=-]+\.(?:jpg|jpeg|png|webp)$/i.test(path)) {
        return path;
    }
    return null;
}

export function resolvePlayerAvatar(
    { minecraftUsername, avatarIco }: AvatarSource,
    useSkinHeads: boolean | undefined,
    serverUrl = "",
) {
    // Only send a registered Minecraft name to the existing skin service.
    const name = minecraftUsername && /^[A-Za-z0-9_]{3,16}$/.test(minecraftUsername) ? minecraftUsername : null;
    const initials = name?.slice(0, 2).toUpperCase() ?? "?";
    if (useSkinHeads === undefined) return { initials, src: null };
    const src = useSkinHeads
        ? (name ? "https://mc-heads.net/avatar/" + name + "/64.png" : null)
        : customAvatar(avatarIco, serverUrl);
    return { initials, src };
}
