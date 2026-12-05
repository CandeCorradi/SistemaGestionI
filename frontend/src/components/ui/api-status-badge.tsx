'use client';

import { useApiHealth } from '@/hooks/useApiHealth';

export function ApiStatusBadge() {
  const { status } = useApiHealth();

  const badgeMap = {
    loading: { bg: 'text-bg-secondary', text: 'Verificando API...' },
    healthy: { bg: 'text-bg-success', text: 'API operativa' },
    degraded: { bg: 'text-bg-warning', text: 'API degradada' },
    error: { bg: 'text-bg-danger', text: 'API sin conexión' },
  };

  const current = badgeMap[status];

  return (
    <span className={`badge ${current.bg} p-2 fs-6`}>
      <i className="bi bi-activity me-1"></i> {current.text}
    </span>
  );
}