import type { AuthProfile } from '@/types/api';

/**
 * Acceso del encabezado público según la identidad real del backend
 * (AGENTS.md §9): los visitantes anónimos ingresan, los clientes van a su
 * portal y el personal administrativo al panel. Los permisos siguen
 * validándose en el backend; esto sólo decide el destino visible.
 */
export interface PublicEntry {
  href: string;
  label: string;
  icon: string;
}

export function getPublicEntry(account: AuthProfile | null): PublicEntry {
  if (account?.rol === 'Cliente') {
    return { href: '/portal', label: 'Mi portal', icon: 'bi-person-check' };
  }

  if (account) {
    return { href: '/dashboard', label: 'Panel', icon: 'bi-speedometer2' };
  }

  return { href: '/login', label: 'Ingresar', icon: 'bi-box-arrow-in-right' };
}
