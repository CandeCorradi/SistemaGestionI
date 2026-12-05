import Link from "next/link";
import type { ReactNode } from "react";

interface PublicPageHeaderProps {
  /** Título principal de la sección. */
  title: string;
  /** Texto secundario del banner (contador, ayuda, etc.). */
  subtitle: ReactNode;
}

/**
 * Encabezado editorial de las secciones públicas. El acceso de sesión
 * vive en la barra de navegación para no duplicar acciones en pantalla.
 */
export function PublicPageHeader({ title, subtitle }: PublicPageHeaderProps) {
  return (
    <header className="public-page-head">
      <div className="public-page-top">
        <Link
          href="/"
          className="btn btn-link btn-sm px-0"
          aria-label="Volver al inicio"
        >
          <i className="bi bi-arrow-left me-1" aria-hidden="true" />
          Inicio
        </Link>
      </div>

      <span className="public-eyebrow">Mueblería Corradi</span>
      <h1>{title}</h1>
      <p className="public-page-subtitle">{subtitle}</p>
      <div className="public-rule" />
    </header>
  );
}
