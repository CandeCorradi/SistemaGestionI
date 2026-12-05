import { apiRequest } from './api-client';
import type {
  AnularPagoProveedorInput,
  CreatePagoProveedorInput,
  CuentaCorrienteProveedor,
  PagoProveedorItem,
} from '@/types/api';

/**
 * Pagos a proveedores y cuenta corriente (Fase 3). Los permisos
 * PROVEEDORES_PAGOS_* son independientes de los PAGOS_* de clientes
 * (AGENTS.md §7/§8).
 */

/** Pagos del proveedor, incluidos los anulados con su motivo. */
export function listPagosProveedor(
  proveedorId: number,
  signal?: AbortSignal
): Promise<PagoProveedorItem[]> {
  return apiRequest<PagoProveedorItem[]>(`/api/v1/proveedores/${proveedorId}/pagos`, {
    signal,
  });
}

/**
 * Registra un pago imputado a una compra del proveedor o a cuenta. Se
 * admiten sobrepagos (saldo a favor). El backend valida pertenencia,
 * estado de la compra y monto (PROVEEDORES_PAGOS_CREATE).
 */
export function registerPagoProveedor(
  proveedorId: number,
  input: CreatePagoProveedorInput
): Promise<PagoProveedorItem> {
  return apiRequest<PagoProveedorItem>(`/api/v1/proveedores/${proveedorId}/pagos`, {
    method: 'POST',
    body: input,
  });
}

/** Anulación lógica con motivo obligatorio (PROVEEDORES_PAGOS_CANCEL). */
export function anularPagoProveedor(
  proveedorId: number,
  pagoId: number,
  motivo: string
): Promise<PagoProveedorItem> {
  const input: AnularPagoProveedorInput = { motivo };
  return apiRequest<PagoProveedorItem>(
    `/api/v1/proveedores/${proveedorId}/pagos/${pagoId}/anular`,
    { method: 'POST', body: input }
  );
}

/**
 * Cuenta corriente con deuda, saldo a favor, compras, pagos e historial
 * cronológico. La deuda la calcula siempre el backend (PROVEEDORES_PAGOS_VIEW).
 */
export function getCuentaCorriente(
  proveedorId: number,
  signal?: AbortSignal
): Promise<CuentaCorrienteProveedor> {
  return apiRequest<CuentaCorrienteProveedor>(
    `/api/v1/proveedores/${proveedorId}/cuenta-corriente`,
    { signal }
  );
}
