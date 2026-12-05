import type { Metadata, Viewport } from "next";
import { Inter, Manrope } from "next/font/google";
import Script from "next/script";
import "bootstrap/dist/css/bootstrap.min.css";
import "bootstrap-icons/font/bootstrap-icons.css";
import "./globals.css";
import { AuthProvider } from "@/features/auth/auth-provider";
import { ServiceWorkerRegister } from "@/components/pwa/service-worker-register";
import { THEME_SCRIPT } from "@/lib/theme";

const manrope = Manrope({
  variable: "--font-manrope",
  subsets: ["latin"],
  display: "swap",
});

const inter = Inter({
  variable: "--font-inter",
  subsets: ["latin"],
  display: "swap",
});

export const metadata: Metadata = {
  title: {
    default: "Mueblería Corradi",
    template: "%s | Mueblería Corradi",
  },
  description:
    "Carpintería contemporánea: catálogo, showroom, presupuestos y gestión integral de la mueblería.",
  applicationName: "Mueblería Corradi",
  appleWebApp: {
    capable: true,
    title: "Corradi",
    statusBarStyle: "default",
  },
};

export const viewport: Viewport = {
  themeColor: [
    { media: "(prefers-color-scheme: light)", color: "#f3ede2" },
    { media: "(prefers-color-scheme: dark)", color: "#191713" },
  ],
};

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html
      lang="es"
      data-bs-theme="light"
      suppressHydrationWarning
      className={`${manrope.variable} ${inter.variable}`}
    >
      <body>
        <Script
          id="corradi-theme"
          strategy="beforeInteractive"
          dangerouslySetInnerHTML={{ __html: THEME_SCRIPT }}
        />
        <AuthProvider>{children}</AuthProvider>
        <ServiceWorkerRegister />
      </body>
    </html>
  );
}
