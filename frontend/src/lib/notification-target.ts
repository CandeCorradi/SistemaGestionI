import type { NotificacionItem } from '@/types/api';

export type NotificationScope = 'admin' | 'portal';

/**
 * Destino de una notificación según la entidad referenciada y el ámbito
 * (panel administrativo o portal del cliente). Devuelve null cuando la
 * notificación no tiene una entidad navegable.
 */
export function notificationHref(
  item: NotificacionItem,
  scope: NotificationScope
): string | null {
  const entityId = item.entityId;
  if (!entityId || entityId <= 0) {
    return null;
  }

  // El backend guarda la entidad navegable ("Presupuesto" o "Pedido").
  // El respaldo por tipo cubre notificaciones antiguas sin entidad.
  const entityType =
    item.entityType ?? (item.type === 0 || item.type === 5 ? 'Presupuesto' : 'Pedido');

  switch (entityType) {
    case 'Presupuesto':
      if (scope === 'admin') {
        // Las solicitudes del portal abren directamente la edición para cotizar.
        const edit = item.type === 5 ? '&edit=1' : '';
        return `/presupuestos?quoteId=${entityId}${edit}`;
      }
      return `/portal/presupuestos/${entityId}`;
    case 'Pedido':
      return scope === 'admin'
        ? `/pedidos?orderId=${entityId}`
        : `/portal/pedidos/${entityId}`;
    default:
      return null;
  }
}
