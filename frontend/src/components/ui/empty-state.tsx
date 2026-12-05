"use client";

interface EmptyStateProps {
  icon?: string;
  title: string;
  description?: string;
  action?: React.ReactNode;
}

/** Estado vacío de listados (roadmap §17, AGENTS.md §35). */
export function EmptyState({ icon = "bi-inbox", title, description, action }: EmptyStateProps) {
  return (
    <div className="empty-state">
      <i className={`bi ${icon}`} aria-hidden="true" />
      <h6>{title}</h6>
      {description ? <p>{description}</p> : null}
      {action ? <div className="mt-3">{action}</div> : null}
    </div>
  );
}
