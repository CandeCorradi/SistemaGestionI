'use client';

/**
 * Detalle de una compra (Fase 3, functional-spec §7A): snapshot de líneas,
 * totales y saldo calculados por el backend, historial de estados y
 * transiciones Confirmar/Recibir/Cancelar con permisos granulares. Recibir
 * ingresa stock en el backend de forma atómica e idempotente.
 */

import { useEffect, useState } from 'react';
import { useAuth } from '@/features/auth/auth-provider';
import { ApiError } from '@/services/api-client';
import { cancelarCompra, confirmarCompra, getCompra, recibirCompra } from '@/services/compras';
import { formatDateOnly, formatDateTime, formatMoney } from '@/lib/format';
import {
  ESTADO_COMPRA_BADGE,
  ESTADO_COMPRA_LABELS,
  type Compra,
  type EstadoCompra,
} from '@/types/api';
import { Modal } from '@/components/ui/modal';
import { AppAlert } from '@/components/ui/app-alert';
import { AppButton } from '@/components/ui/app-button';
import { AppTextarea } from '@/components/ui/form-fields';
import { ConfirmDialog } from '@/components/ui/confirm-dialog';
import { LoadingSpinner } from '@/components/ui/loading-spinner';

interface CompraDetailModalProps {
  open: boolean;
  compraId: number;
  onClose: () => void;
  onChanged: () => void;
}

const CANCELABLES: EstadoCompra[] = [0, 1];

export function CompraDetailModal({ open, compraId, onClose, onChanged }: CompraDetailModalProps) {
  const { can } = useAuth();

  const [compra, setCompra] = useState<Compra | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [acting, setActing] = useState(false);
  const [confirming, setConfirming] = useState<'confirmar' | 'recibir' | null>(null);
  const [cancelMode, setCancelMode] = useState(false);
  const [cancelReason, setCancelReason] = useState('');

  useEffect(() => {
    const controller = new AbortController();
    getCompra(compraId, controller.signal)
      .then((data) => setCompra(data))
      .catch((err: unknown) => {
        if (!controller.signal.aborted) {
          setLoadError(err instanceof Error ? err.message : 'No se pudo cargar la compra.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setLoading(false);
        }
      });
    return () => controller.abort();
  }, [compraId]);

  async function ejecutar(accion: 'confirmar' | 'recibir') {
    setActing(true);
    setActionError(null);
    try {
      const actualizada =
        accion === 'confirmar'
          ? await confirmarCompra(compraId)
          : await recibirCompra(compraId);
      setCompra(actualizada);
      setConfirming(null);
      onChanged();
    } catch (err) {
      setConfirming(null);
      setActionError(
        err instanceof ApiError ? err.message : 'No se pudo ejecutar la acción.'
      );
    } finally {
      setActing(false);
    }
  }

  async function confirmarCancelacion() {
    if (!cancelReason.trim()) {
      setActionError('Indicá el motivo de la cancelación.');
      return;
    }
    setActing(true);
    setActionError(null);
    try {
      const actualizada = await cancelarCompra(compraId, cancelReason.trim());
      setCompra(actualizada);
      setCancelMode(false);
      setCancelReason('');
      onChanged();
    } catch (err) {
      setActionError(
        err instanceof ApiError ? err.message : 'No se pudo cancelar la compra.'
      );
    } finally {
      setActing(false);
    }
  }

  const estado = compra?.estado;
  const puedeConfirmar = estado === 0 && can('COMPRAS_CONFIRM');
  const puedeRecibir = estado === 1 && can('COMPRAS_RECEIVE');
  const puedeCancelar =
    estado !== undefined && CANCELABLES.includes(estado) && can('COMPRAS_CANCEL');

  return (
    <>
      <Modal
        open={open}
        title={compra ? `Compra ${compra.numero}` : 'Compra'}
        onClose={onClose}
        size="modal-xl"
        footer={
          cancelMode ? (
            <>
              <AppButton
                variant="secondary"
                onClick={() => setCancelMode(false)}
                disabled={acting}
              >
                Volver
              </AppButton>
              <AppButton variant="danger" loading={acting} onClick={() => void confirmarCancelacion()}>
                Confirmar cancelación
              </AppButton>
            </>
          ) : (
            <>
              <AppButton variant="secondary" onClick={onClose} disabled={acting}>
                Cerrar
              </AppButton>
              {puedeConfirmar ? (
                <AppButton
                  loading={acting}
                  icon={<i className="bi bi-check-circle me-1" aria-hidden="true" />}
                  onClick={() => setConfirming('confirmar')}
                >
                  Confirmar compra
                </AppButton>
              ) : null}
              {puedeRecibir ? (
                <AppButton
                  variant="success"
                  loading={acting}
                  icon={<i className="bi bi-box-arrow-in-down me-1" aria-hidden="true" />}
                  onClick={() => setConfirming('recibir')}
                >
                  Recibir mercadería
                </AppButton>
              ) : null}
              {puedeCancelar ? (
                <AppButton
                  variant="outline-danger"
                  disabled={acting}
                  icon={<i className="bi bi-slash-circle me-1" aria-hidden="true" />}
                  onClick={() => setCancelMode(true)}
                >
                  Cancelar compra
                </AppButton>
              ) : null}
            </>
          )
        }
      >
        {loading ? (
          <LoadingSpinner label="Cargando compra..." />
        ) : loadError ? (
          <AppAlert variant="danger" title="Error al cargar">
            {loadError}
          </AppAlert>
        ) : compra ? (
          <>
            {actionError ? (
              <AppAlert variant="danger" onClose={() => setActionError(null)}>
                {actionError}
              </AppAlert>
            ) : null}

            {cancelMode ? (
              <AppAlert variant="warning" title="Cancelar compra">
                <AppTextarea
                  label="Motivo"
                  name="cancelReason"
                  rows={2}
                  maxLength={500}
                  required
                  value={cancelReason}
                  hint="Se conserva en el historial; la compra no podrá reabrirse."
                  onChange={(event) => setCancelReason(event.target.value)}
                />
              </AppAlert>
            ) : null}

            <div className="row small mb-3">
              <div className="col-md-6">
                <dl className="row mb-0">
                  <dt className="col-5 text-muted fw-normal">Proveedor</dt>
                  <dd className="col-7">{compra.proveedorNombre ?? `#${compra.proveedorId}`}</dd>
                  <dt className="col-5 text-muted fw-normal">Fecha</dt>
                  <dd className="col-7">{formatDateOnly(compra.fecha)}</dd>
                  <dt className="col-5 text-muted fw-normal">Estado</dt>
                  <dd className="col-7">
                    <span className={`badge ${ESTADO_COMPRA_BADGE[compra.estado]}`}>
                      {ESTADO_COMPRA_LABELS[compra.estado]}
                    </span>
                  </dd>
                  <dt className="col-5 text-muted fw-normal">Registrada por</dt>
                  <dd className="col-7">{compra.usuarioNombre ?? '—'}</dd>
                </dl>
              </div>
              <div className="col-md-6">
                <dl className="row mb-0">
                  <dt className="col-5 text-muted fw-normal">Total</dt>
                  <dd className="col-7 font-monospace">{formatMoney(compra.total)}</dd>
                  <dt className="col-5 text-muted fw-normal">Pagado</dt>
                  <dd className="col-7 font-monospace">{formatMoney(compra.totalPagado)}</dd>
                  <dt className="col-5 text-muted fw-normal">Saldo</dt>
                  <dd
                    className={`col-7 font-monospace fw-semibold ${
                      compra.saldo > 0 ? 'text-danger' : 'text-success'
                    }`}
                  >
                    {formatMoney(compra.saldo)}
                  </dd>
                  <dt className="col-5 text-muted fw-normal">Recepción</dt>
                  <dd className="col-7">
                    {compra.fechaRecepcion ? formatDateTime(compra.fechaRecepcion) : '—'}
                  </dd>
                </dl>
              </div>
            </div>

            {compra.observaciones ? (
              <p className="small">
                <span className="text-muted">Observaciones:</span> {compra.observaciones}
              </p>
            ) : null}

            {compra.estado === 3 && compra.motivoCancelacion ? (
              <AppAlert variant="danger" title="Compra cancelada">
                {compra.motivoCancelacion}
              </AppAlert>
            ) : null}

            <div className="table-responsive mb-3">
              <table className="table table-sm align-middle">
                <thead>
                  <tr className="small text-muted">
                    <th>Descripción</th>
                    <th>Producto</th>
                    <th className="text-center">Cant.</th>
                    <th className="text-end">Costo unit.</th>
                    <th className="text-end">Subtotal</th>
                  </tr>
                </thead>
                <tbody>
                  {compra.detalles.map((detalle) => (
                    <tr key={detalle.id}>
                      <td>{detalle.descripcion}</td>
                      <td>
                        <div>{detalle.productoNombre ?? `Producto #${detalle.productoId}`}</div>
                        <div className="small text-muted">{detalle.productoCodigoSku ?? '—'}</div>
                      </td>
                      <td className="text-center">{detalle.cantidad}</td>
                      <td className="text-end font-monospace">
                        {formatMoney(detalle.costoUnitario)}
                      </td>
                      <td className="text-end font-monospace">{formatMoney(detalle.subtotal)}</td>
                    </tr>
                  ))}
                </tbody>
                <tfoot className="small">
                  <tr>
                    <td colSpan={4} className="text-end fw-semibold">
                      Total de la compra
                    </td>
                    <td className="text-end font-monospace fw-semibold">
                      {formatMoney(compra.total)}
                    </td>
                  </tr>
                </tfoot>
              </table>
            </div>

            <h2 className="h6 mt-4 mb-2">Historial de estados</h2>
            {compra.historial.length === 0 ? (
              <p className="small text-muted mb-0">Sin movimientos registrados.</p>
            ) : (
              <ul className="list-group list-group-flush small">
                {compra.historial.map((fila) => (
                  <li key={fila.id} className="list-group-item px-0 py-2">
                    <div className="d-flex flex-wrap align-items-center gap-2">
                      <span className="text-muted">{formatDateTime(fila.fechaUtc)}</span>
                      {fila.estadoAnterior !== null ? (
                        <>
                          <span className={`badge ${ESTADO_COMPRA_BADGE[fila.estadoAnterior]}`}>
                            {ESTADO_COMPRA_LABELS[fila.estadoAnterior]}
                          </span>
                          <i className="bi bi-arrow-right" aria-hidden="true" />
                        </>
                      ) : (
                        <i className="bi bi-plus-circle" aria-hidden="true" />
                      )}
                      <span className={`badge ${ESTADO_COMPRA_BADGE[fila.estadoNuevo]}`}>
                        {ESTADO_COMPRA_LABELS[fila.estadoNuevo]}
                      </span>
                      <span className="ms-auto text-muted">{fila.usuarioNombre ?? 'Sistema'}</span>
                    </div>
                    {fila.comentario ? (
                      <div className="text-muted mt-1">{fila.comentario}</div>
                    ) : null}
                  </li>
                ))}
              </ul>
            )}
          </>
        ) : null}
      </Modal>

      <ConfirmDialog
        open={confirming !== null}
        title={confirming === 'recibir' ? 'Recibir mercadería' : 'Confirmar compra'}
        message={
          confirming === 'recibir'
            ? 'Se ingresará el stock de todas las líneas en una única transacción y la compra pasará a Recibida. Si ya estaba recibida, la operación no se duplica.'
            : 'La compra pasará a Confirmada. Esta acción no mueve stock ni genera deuda.'
        }
        confirmLabel={confirming === 'recibir' ? 'Recibir' : 'Confirmar'}
        loading={acting}
        onConfirm={() => {
          if (confirming) {
            void ejecutar(confirming);
          }
        }}
        onCancel={() => setConfirming(null)}
      />
    </>
  );
}
