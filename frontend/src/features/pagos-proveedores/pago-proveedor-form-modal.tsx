'use client';

/**
 * Registro de pago a proveedor (Fase 3): imputado a una compra recibida del
 * mismo proveedor o a cuenta. Se admiten sobrepagos (saldo a favor). El
 * backend valida pertenencia, estado y monto (PROVEEDORES_PAGOS_CREATE).
 */

import { useState, type FormEvent } from 'react';
import { ApiError } from '@/services/api-client';
import { registerPagoProveedor } from '@/services/pagos-proveedores';
import { formatMoney, parseDecimalInput } from '@/lib/format';
import { METODO_PAGO_LABELS, type CompraListItem, type MetodoPago } from '@/types/api';
import { Modal } from '@/components/ui/modal';
import { AppAlert } from '@/components/ui/app-alert';
import { AppButton } from '@/components/ui/app-button';
import { AppInput, AppSelect, AppTextarea } from '@/components/ui/form-fields';

interface PagoProveedorFormModalProps {
  open: boolean;
  proveedorId: number;
  /** Compras candidatas para imputar; sólo las recibidas del proveedor. */
  compras: CompraListItem[];
  onClose: () => void;
  onSaved: () => void;
}

const METODO_OPTIONS = Object.entries(METODO_PAGO_LABELS).map(([value, label]) => ({
  value,
  label,
}));

/** Fecha local de hoy en formato 'YYYY-MM-DD' para el input date. */
function hoy(): string {
  const now = new Date();
  const year = now.getFullYear();
  const month = String(now.getMonth() + 1).padStart(2, '0');
  const day = String(now.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

/** Clave de idempotencia para evitar duplicados por doble click/reintento. */
function nuevaClave(): string {
  if (typeof crypto !== 'undefined' && 'randomUUID' in crypto) {
    return crypto.randomUUID();
  }
  return `pago-${Date.now()}-${Math.random().toString(16).slice(2)}`;
}

export function PagoProveedorFormModal({
  open,
  proveedorId,
  compras,
  onClose,
  onSaved,
}: PagoProveedorFormModalProps) {
  const [compraId, setCompraId] = useState('');
  const [fecha, setFecha] = useState(hoy);
  const [importe, setImporte] = useState('');
  const [metodo, setMetodo] = useState<MetodoPago>(0);
  const [referencia, setReferencia] = useState('');
  const [notas, setNotas] = useState('');
  // Se genera al montar el modal. El padre lo monta sólo al abrirlo, para
  // que cada pago tenga una clave de idempotencia nueva.
  const [clave] = useState(nuevaClave);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const compraOptions = compras.map((compra) => ({
    value: String(compra.id),
    label: `${compra.numero} · ${formatMoney(compra.total)}`,
  }));

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    const monto = parseDecimalInput(importe);
    if (!fecha) {
      setError('La fecha del pago es obligatoria.');
      return;
    }
    if (!Number.isFinite(monto) || monto <= 0) {
      setError('El importe debe ser mayor a cero.');
      return;
    }

    setSubmitting(true);
    setError(null);
    try {
      await registerPagoProveedor(proveedorId, {
        compraId: compraId ? Number(compraId) : null,
        importe: monto,
        // Mediodía UTC: conserva el día elegido en la zona local (AGENTS.md §17).
        fechaPago: `${fecha}T12:00:00Z`,
        metodo,
        referencia: referencia.trim() || null,
        notas: notas.trim() || null,
        claveIdempotencia: clave,
      });
      onSaved();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo registrar el pago.');
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <Modal
      open={open}
      title="Registrar pago a proveedor"
      onClose={onClose}
      footer={
        <>
          <AppButton variant="secondary" onClick={onClose} disabled={submitting}>
            Cancelar
          </AppButton>
          <AppButton
            type="submit"
            form="pago-proveedor-form"
            loading={submitting}
            icon={<i className="bi bi-cash-coin me-1" aria-hidden="true" />}
          >
            Registrar pago
          </AppButton>
        </>
      }
    >
      {error ? (
        <AppAlert variant="danger" onClose={() => setError(null)}>
          {error}
        </AppAlert>
      ) : null}

      <form id="pago-proveedor-form" onSubmit={onSubmit} noValidate>
        <AppSelect
          label="Imputación"
          name="compraId"
          options={compraOptions}
          placeholder="A cuenta (sin imputar)"
          value={compraId}
          hint="Elegí una compra recibida del proveedor o dejá vacío para un pago a cuenta."
          onChange={(event) => setCompraId(event.target.value)}
        />

        <div className="row">
          <div className="col-sm-6 col-lg-3">
            <AppInput
              label="Fecha"
              name="fechaPago"
              type="date"
              required
              value={fecha}
              onChange={(event) => setFecha(event.target.value)}
            />
          </div>
          <div className="col-sm-6 col-lg-3">
            <AppInput
              label="Importe"
              name="importe"
              type="text"
              inputMode="decimal"
              placeholder="Ej: 105750,00"
              required
              value={importe}
              hint="Podés usar coma o punto decimal; no hace falta separador de miles."
              onChange={(event) => setImporte(event.target.value)}
            />
          </div>
          <div className="col-sm-6 col-lg-3">
            <AppSelect
              label="Método"
              name="metodo"
              options={METODO_OPTIONS}
              value={String(metodo)}
              onChange={(event) => setMetodo(Number(event.target.value) as MetodoPago)}
            />
          </div>
          <div className="col-sm-6 col-lg-3">
            <AppInput
              label="Referencia"
              name="referencia"
              maxLength={100}
              placeholder="TRX-12345"
              value={referencia}
              onChange={(event) => setReferencia(event.target.value)}
            />
          </div>
        </div>

        <AppTextarea
          label="Notas"
          name="notas"
          rows={2}
          maxLength={500}
          value={notas}
          onChange={(event) => setNotas(event.target.value)}
        />
        <p className="small text-muted mb-0">
          Se permiten sobrepagos; el excedente se muestra como saldo a favor del proveedor.
        </p>
      </form>
    </Modal>
  );
}
