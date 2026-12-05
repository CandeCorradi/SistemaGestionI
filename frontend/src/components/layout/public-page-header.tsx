'use client';

/**
 * Encabezado de las secciones públicas (Catálogo y Showroom): acceso al
 * inicio del sitio y CTA según la sesión (AGENTS.md §9/§23).
 *
 * - Visitante anónimo → «Ingresar».
 * - Cliente autenticado → «Mi portal».
 * - Personal administrativo → «Panel».
 *
 * Usa `next/link` para que la navegación sea de cliente (sin recarga
 * completa). La protección de rutas y permisos no cambia: `/dashboard` y
 * `/portal` siguen pasando por sus guardas de layout.
 */

import Link from 'next/link';
import type { ReactNode } from 'react';
import { useAuth } from '@/features/auth/auth-provider';
import { getPublicEntry } from '@/features/auth/public-entry';

interface PublicPageHeaderProps {
  /** Título principal de la sección. */
  title: string;
  /** Texto secundario del banner (contador, ayuda, etc.). */
  subtitle: ReactNode;
}

export function PublicPageHeader({ title, subtitle }: PublicPageHeaderProps) {
  const { account, initializing } = useAuth();
  const entry = getPublicEntry(account);

  return (
    <div className="mb-4">
      <div className="d-flex align-items-center justify-content-between gap-2 mb-3">
        <Link href="/" className="btn btn-outline-secondary btn-sm" aria-label="Volver al inicio">
          <i className="bi bi-arrow-left me-1" aria-hidden="true" />
          Inicio
        </Link>

        {initializing ? (
          <span className="btn btn-primary btn-sm disabled" aria-hidden="true">
            <span className="spinner-border spinner-border-sm me-1" />
            Verificando...
          </span>
        ) : (
          <Link href={entry.href} className="btn btn-primary btn-sm">
            <i className={`bi ${entry.icon} me-1`} aria-hidden="true" />
            {entry.label}
          </Link>
        )}
      </div>

      <div className="dashboard-banner rounded-3 p-3">
        <h1 className="h4 mb-1">{title}</h1>
        <p className="text-muted mb-0 small">{subtitle}</p>
      </div>
    </div>
  );
}
