import { apiRequest } from './api-client';
import type {
  CancelarCompraInput,
  Compra,
  CompraListItem,
  CreateCompraInput,
  EstadoCompra,
  PagedResult,
  UpdateCompraInput,
} from '@/types/api';

/** Parámetros del listado de compras (GET /api/v1/compras). */
export interface CompraListParams {
  page?: number;
  pageSize?: number;
  search?: string;
  proveedorId?: number;
  estado?: EstadoCompra;
  /** Fecha ISO (yyyy-MM-dd) inclusive. */
  dateFrom?: string;
  /** Fecha ISO (yyyy-MM-dd) inclusive. */
  dateTo?: string;
}

/** Listado paginado con filtros de proveedor, estado y fechas (COMPRAS_VIEW). */
export function listCompras(
  params: CompraListParams = {},
  signal?: AbortSignal
): Promise<PagedResult<CompraListItem>> {
  return apiRequest<PagedResult<CompraListItem>>('/api/v1/compras', {
    query: {
      page: params.page,
      pageSize: params.pageSize,
      search: params.search,
      proveedorId: params.proveedorId,
      estado: params.estado,
      dateFrom: params.dateFrom,
      dateTo: params.dateTo,
    },
    signal,
  });
}

/** Detalle con snapshot, historial y saldo (COMPRAS_VIEW). */
export function getCompra(id: number, signal?: AbortSignal): Promise<Compra> {
  return apiRequest<Compra>(`/api/v1/compras/${id}`, { signal });
}

/** Alta en Borrador (COMPRAS_CREATE); no afecta stock ni deuda. */
export function createCompra(input: CreateCompraInput): Promise<Compra> {
  return apiRequest<Compra>('/api/v1/compras', { method: 'POST', body: input });
}

/** Edición de un Borrador (COMPRAS_UPDATE). */
export function updateCompra(id: number, input: UpdateCompraInput): Promise<Compra> {
  return apiRequest<Compra>(`/api/v1/compras/${id}`, {
    method: 'PUT',
    body: input,
  });
}

/** Borrador → Confirmada (COMPRAS_CONFIRM); no mueve stock. */
export function confirmarCompra(id: number): Promise<Compra> {
  return apiRequest<Compra>(`/api/v1/compras/${id}/confirmar`, { method: 'POST' });
}

/**
 * Confirmada → Recibida (COMPRAS_RECEIVE): ingresa stock de forma atómica e
 * idempotente. Un reintento no duplica movimientos.
 */
export function recibirCompra(id: number): Promise<Compra> {
  return apiRequest<Compra>(`/api/v1/compras/${id}/recibir`, { method: 'POST' });
}

/** Borrador/Confirmada → Cancelada (COMPRAS_CANCEL); una recibida no se anula. */
export function cancelarCompra(id: number, motivo: string): Promise<Compra> {
  const input: CancelarCompraInput = { motivo };
  return apiRequest<Compra>(`/api/v1/compras/${id}/cancelar`, {
    method: 'POST',
    body: input,
  });
}
