"use client";

/**
 * Barra de navegación de las áreas públicas y selector de tema.
 */

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useAuth } from "@/features/auth/auth-provider";
import { getPublicEntry } from "@/features/auth/public-entry";
import { Brand } from "@/components/brand/brand";
import { ThemeToggle } from "@/components/theme/theme-toggle";

const NAV_LINKS = [
  { href: "/catalogo", label: "Catálogo" },
  { href: "/showroom", label: "Trabajos" },
];

export function PublicNav() {
  const pathname = usePathname();
  const { account, initializing } = useAuth();
  const entry = getPublicEntry(account);

  return (
    <header className="site-header">
      <div className="container">
        <div className="site-header-row">
          <Brand href="/catalogo" />

          <nav className="site-nav" aria-label="Navegación pública">
            {NAV_LINKS.map((link) => (
              <Link
                key={link.href}
                href={link.href}
                className={pathname.startsWith(link.href) ? "active" : undefined}
                aria-current={pathname.startsWith(link.href) ? "page" : undefined}
              >
                {link.label}
              </Link>
            ))}
          </nav>

          <div className="site-actions">
            <ThemeToggle />

            {initializing ? (
              <span
                className="btn btn-primary btn-sm disabled"
                aria-hidden="true"
              >
                <i className="bi bi-person me-1" aria-hidden="true" />
                ...
              </span>
            ) : (
              <Link
                href={entry.href}
                className="btn btn-primary btn-sm"
                aria-label={entry.label}
              >
                <i className={`bi ${entry.icon} me-1`} aria-hidden="true" />
                <span>{entry.label}</span>
              </Link>
            )}
          </div>
        </div>
      </div>
    </header>
  );
}
