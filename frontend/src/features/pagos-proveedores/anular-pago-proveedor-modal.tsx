'use client';

/**
 * Anulación lógica de un pago a proveedor (Fase 3). El motivo es
 * obligatorio y el registro se conserva para auditoría; deja de computar en
 * la deuda (AGENTS.md §57).
 */

import { useState, type FormEvent } from 'react';
import { ApiError } from '@/services/api-client';
import { anularPagoProveedor } from '@/services/pagos-proveedores';
import { formatMoney } from '@/lib/format';
import type { PagoProveedorItem } from '@/types/api';
import { Modal } from '@/components/ui/modal';
import { AppAlert } from '@/components/ui/app-alert';
import { AppButton } from '@/components/ui/app-button';
import { AppTextarea } from '@/components/ui/form-fields';

interface AnularPagoProveedorModalProps {
  open: boolean;
  proveedorId: number;
  pago: PagoProveedorItem | null;
  onClose: () => void;
  onSaved: () => void;
}

export function AnularPagoProveedorModal({
  open,
  proveedorId,
  pago,
  onClose,
  onSaved,
}: AnularPagoProveedorModalProps) {
  const [motivo, setMotivo] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (!pago) {
      return;
    }
    if (!motivo.trim()) {
      setError('El motivo de anulación es obligatorio.');
      return;
    }

    setSubmitting(true);
    setError(null);
    try {
      await anularPagoProveedor(proveedorId, pago.id, motivo.trim());
      onSaved();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo anular el pago.');
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <Modal
      open={open}
      title="Anular pago"
      onClose={onClose}
      footer={
        <>
          <AppButton variant="secondary" onClick={onClose} disabled={submitting}>
            Cancelar
          </AppButton>
          <AppButton type="submit" form="anular-pago-form" variant="danger" loading={submitting}>
            Anular pago
          </AppButton>
        </>
      }
    >
      {error ? (
        <AppAlert variant="danger" onClose={() => setError(null)}>
          {error}
        </AppAlert>
      ) : null}

      {pago ? (
        <p className="small text-muted">
          Se anulará el pago de <span className="font-monospace">{formatMoney(pago.importe)}</span>{' '}
          del {new Date(pago.fechaPago).toLocaleDateString('es-AR')}. El registro se conserva para
          auditoría.
        </p>
      ) : null}

      <form id="anular-pago-form" onSubmit={onSubmit} noValidate>
        <AppTextarea
          label="Motivo"
          name="motivo"
          rows={3}
          maxLength={500}
          required
          value={motivo}
          hint="Obligatorio; queda registrado junto al pago anulado."
          onChange={(event) => setMotivo(event.target.value)}
        />
      </form>
    </Modal>
  );
}
