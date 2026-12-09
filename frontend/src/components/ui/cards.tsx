"use client";

import type { ReactNode } from "react";

interface StatCardProps {
  title: string;
  value: ReactNode;
  icon: string;
  /** Tono de Bootstrap o de la paleta (bg-primary, bg-warning...). */
  tone?: string;
  footer?: ReactNode;
}

/**
 * Tarjeta resumen para dashboard y portal (roadmap §17). El tono se
 * traduce a un fondo suave de la paleta: los indicadores acompañan sin
 * competir con los datos.
 */
export function StatCard({ title, value, icon, tone = "bg-primary", footer }: StatCardProps) {
  const toneName = tone.replace(/^bg-/, "").split(/\s+/)[0] || "primary";

  return (
    <div className={`card stat-card stat-tone-${toneName} h-100`}>
      <div className="card-body">
        <div className="stat-card-top">
          <span className="stat-card-title">{title}</span>
          <span className="stat-card-icon" aria-hidden="true">
            <i className={`bi ${icon}`} />
          </span>
        </div>
        <div className="stat-card-value">{value}</div>
        {footer ? <div className="stat-card-footer">{footer}</div> : null}
      </div>
    </div>
  );
}

interface PanelCardProps {
  title: string;
  actions?: ReactNode;
  children: ReactNode;
  /** Clases del cuerpo; por defecto `p-0` para tablas a sangre. */
  bodyClassName?: string;
}

/** Panel genérico con encabezado (contenedores de listados). */
export function PanelCard({
  title,
  actions,
  children,
  bodyClassName = 'p-0',
}: PanelCardProps) {
  return (
    <div className="card panel-card shadow-sm">
      <div className="card-header d-flex flex-wrap align-items-center justify-content-between gap-2">
        <h5 className="mb-0">{title}</h5>
        {actions ? <div className="d-flex flex-wrap gap-2">{actions}</div> : null}
      </div>
      <div className={`card-body ${bodyClassName}`.trim()}>{children}</div>
    </div>
  );
}
