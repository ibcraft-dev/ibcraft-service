import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  ...(process.env.IBCRAFT_STANDALONE === "1" ? { output: "standalone" as const } : {}),
  poweredByHeader: false,
  reactStrictMode: false,
  devIndicators: false,
  async rewrites() {
    const backendUrl = process.env.BACKEND_INTERNAL_URL ?? "http://backend_ibcraft:8080";

    return [
      {
        source: "/signin-google",
        destination: `${backendUrl}/signin-google`,
      },
      {
        source: "/signin-discord",
        destination: `${backendUrl}/signin-discord`,
      },
      {
        source: "/api/:path*",
        destination: `${backendUrl}/api/:path*`,
      },
      {
        source: "/static/:path*",
        destination: `${backendUrl}/static/:path*`,
      },
    ];
  },
  env: {
    NEXT_PUBLIC_SERVER_URL_HTTP: process.env.NEXT_PUBLIC_SERVER_URL_HTTP,
    NEXT_PUBLIC_SERVER_URL_HTTPS: process.env.NEXT_PUBLIC_SERVER_URL_HTTPS,
    DEVMODE: (process.env.NEXT_PUBLIC_DEVMODE === 'development').toString(),
    TG_BOT: process.env.NEXT_PUBLIC_BOT_URL,
    VK: process.env.NEXT_PUBLIC_VK_URL,
    DISCORD: process.env.NEXT_PUBLIC_DISCORD_URL,
    TELEGRAM: process.env.NEXT_PUBLIC_TELEGRAM_URL,
    MODPACK_LINK: process.env.NEXT_PUBLIC_MODPACK_LINK
  }
};

export default nextConfig;
