import test from "node:test";
import assert from "node:assert/strict";
import { resolvePlayerAvatar } from "./.next/tests/playerAvatar.js";

const player = { minecraftUsername: "Player_123", avatarIco: "/static/avatars/abc-123.png" };

test("No external request before settings or without a registered Minecraft nickname", () => {
    assert.equal(resolvePlayerAvatar(player, undefined).src, null);
    for (const minecraftUsername of [null, undefined, "", "AB", "a/b", "name@example.test", "abcdefghijklmnopq"]) {
        const identity = { ...player, minecraftUsername, name: "OAuthName", id: "123" };
        assert.deepEqual(resolvePlayerAvatar(identity, true), { src: null, initials: "?" });
    }
});

test("Only the registered name is used with MC-Heads", () => {
    assert.deepEqual(resolvePlayerAvatar(player, true, "https://api.example.test"), {
        src: "https://mc-heads.net/avatar/Player_123/64.png", initials: "PL",
    });
});

test("Switching back to custom restores the same saved upload", () => {
    const saved = resolvePlayerAvatar(player, false);
    assert.equal(saved.src, player.avatarIco);
    assert.notEqual(resolvePlayerAvatar(player, true).src, saved.src);
    assert.deepEqual(resolvePlayerAvatar(player, false), saved);
    assert.equal(resolvePlayerAvatar(player, false, "https://api.example.test/").src,
        "https://api.example.test/static/avatars/abc-123.png");
    assert.equal(resolvePlayerAvatar({ avatarIco: player.avatarIco }, false).src, player.avatarIco);
});

test("Custom avatars never fall back to a head or request an arbitrary URL", () => {
    for (const avatarIco of ["", null, "//other.test/a.jpg", "https://other.test/a.jpg",
        "/static/avatars/../a.gif", "/static/avatars/avatar.svg", "data:text/plain,test"]) {
        assert.deepEqual(resolvePlayerAvatar({ ...player, avatarIco }, false), { src: null, initials: "PL" });
    }
});

test("Supported OAuth avatar addresses are preserved in custom mode", () => {
    for (const avatarIco of ["https://cdn.discordapp.com/avatars/123/avatar.png", "https://t.me/i/userpic/320/example.jpg"]) {
        assert.equal(resolvePlayerAvatar({ avatarIco }, false, "https://api.example.test").src, avatarIco);
    }
});
