'use client';

/**
 * Encabezado de las secciones públicas (Catálogo y Showroom): botón de
 * regreso y banner clickeable hacia el Dashboard (AGENTS.md §9/§23).
 *
 * Usa `next/link` para que la navegación sea de cliente (sin recarga
 * completa). La protección de rutas y permisos no cambia: `/dashboard`
 * sigue pasando por la guarda del layout administrativo, que redirige al
 * login cuando no hay sesión interna habilitada.
 */

import Link from 'next/link';
import type { ReactNode } from 'react';

interface PublicPageHeaderProps {
  /** Título principal de la sección. */
  title: string;
  /** Texto secundario del banner (contador, ayuda, etc.). */
  subtitle: ReactNode;
}

export function PublicPageHeader({ title, subtitle }: PublicPageHeaderProps) {
  return (
    <div className="mb-4">
      <Link
        href="/dashboard"
        className="btn btn-outline-secondary mb-3"
        aria-label="Volver al dashboard"
      >
        <i className="bi bi-arrow-left me-1" aria-hidden="true" />
        Dashboard
      </Link>

      <Link
        href="/dashboard"
        className="dashboard-banner d-block rounded-3 p-3 text-decoration-none text-reset"
        aria-label={`${title}. Ir al dashboard`}
      >
        <div className="d-flex align-items-center justify-content-between gap-2">
          <div>
            <h1 className="h4 mb-1">{title}</h1>
            <p className="text-muted mb-0 small">{subtitle}</p>
          </div>
          <span className="small text-nowrap d-none d-sm-inline">
            <i className="bi bi-speedometer2 me-1" aria-hidden="true" />
            Ir al panel
          </span>
        </div>
      </Link>
    </div>
  );
}
