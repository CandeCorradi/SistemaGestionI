'use client';

/**
 * Alta/edición de compras a proveedor (Fase 3, functional-spec §7A). Sólo
 * los borradores son editables; el backend valida proveedor activo,
 * productos activos, cantidades/costos positivos y unicidad de producto
 * por línea. Los totales definitivos los calcula el backend (AGENTS.md §16).
 */

import { useEffect, useState, type FormEvent } from 'react';
import { ApiError } from '@/services/api-client';
import { createCompra, updateCompra } from '@/services/compras';
import { listProveedores } from '@/services/proveedores';
import { listProductos } from '@/services/productos';
import { formatMoney, parseDecimalInput } from '@/lib/format';
import type { Compra, ProductoList, ProveedorList } from '@/types/api';
import { Modal } from '@/components/ui/modal';
import { AppAlert } from '@/components/ui/app-alert';
import { AppButton } from '@/components/ui/app-button';
import { AppInput, AppSelect, AppTextarea } from '@/components/ui/form-fields';
import { LoadingSpinner } from '@/components/ui/loading-spinner';

interface CompraFormModalProps {
  open: boolean;
  /** null = crear; con valor = editar (sólo Borrador). */
  compra: Compra | null;
  onClose: () => void;
  onSaved: () => void;
}

interface LineState {
  productoId: string;
  descripcion: string;
  cantidad: string;
  costoUnitario: string;
}

function emptyLine(): LineState {
  return { productoId: '', descripcion: '', cantidad: '1', costoUnitario: '' };
}

/** Fecha local de hoy en 'YYYY-MM-DD' (no usar toISOString: en UTC-3
 *  después de las 21:00 devuelve el día siguiente). */
function hoyLocal(): string {
  const now = new Date();
  const year = now.getFullYear();
  const month = String(now.getMonth() + 1).padStart(2, '0');
  const day = String(now.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

/** Fecha ISO a 'YYYY-MM-DD' para el input date. */
function soloFecha(iso: string | null | undefined): string {
  return iso ? iso.slice(0, 10) : hoyLocal();
}

export function CompraFormModal({ open, compra, onClose, onSaved }: CompraFormModalProps) {
  const [proveedores, setProveedores] = useState<ProveedorList[]>([]);
  const [productos, setProductos] = useState<ProductoList[]>([]);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);

  const [proveedorId, setProveedorId] = useState(() =>
    compra ? String(compra.proveedorId) : ''
  );
  const [fecha, setFecha] = useState(() => soloFecha(compra?.fecha));
  const [observaciones, setObservaciones] = useState(compra?.observaciones ?? '');
  const [lines, setLines] = useState<LineState[]>(() =>
    compra
      ? compra.detalles.map((detalle) => ({
          productoId: String(detalle.productoId),
          descripcion: detalle.descripcion,
          cantidad: String(detalle.cantidad),
          costoUnitario: String(detalle.costoUnitario),
        }))
      : [emptyLine()]
  );

  const [errors, setErrors] = useState<Record<string, string>>({});
  const [apiError, setApiError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    Promise.all([
      listProveedores({ pageSize: 100 }, controller.signal),
      listProductos({ pageSize: 100 }, controller.signal),
    ])
      .then(([proveedoresPage, productosPage]) => {
        setProveedores(proveedoresPage.items);
        setProductos(productosPage.items);
      })
      .catch((err: unknown) => {
        if (!controller.signal.aborted) {
          setLoadError(err instanceof Error ? err.message : 'No se pudieron cargar los datos.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setLoading(false);
        }
      });
    return () => controller.abort();
  }, []);

  function updateLine(index: number, patch: Partial<LineState>) {
    setLines((current) =>
      current.map((line, i) => (i === index ? { ...line, ...patch } : line))
    );
    setErrors({});
  }

  function addLine() {
    setLines((current) => [...current, emptyLine()]);
  }

  function removeLine(index: number) {
    setLines((current) => (current.length === 1 ? current : current.filter((_, i) => i !== index)));
  }

  function validate(): boolean {
    const next: Record<string, string> = {};
    if (!proveedorId) {
      next.proveedor = 'Seleccioná un proveedor.';
    }
    if (lines.length === 0) {
      next.lines = 'La compra debe tener al menos una línea.';
    }
    const usados = new Set<string>();
    lines.forEach((line, index) => {
      if (!line.productoId) {
        next[`producto-${index}`] = 'Seleccioná un producto.';
        return;
      }
      if (usados.has(line.productoId)) {
        next[`producto-${index}`] = 'El producto está repetido; unificá la cantidad.';
      }
      usados.add(line.productoId);
      const cantidad = Number(line.cantidad);
      if (!Number.isInteger(cantidad) || cantidad <= 0) {
        next[`cantidad-${index}`] = 'La cantidad debe ser un entero mayor a cero.';
      }
      const costo = parseDecimalInput(line.costoUnitario);
      if (!Number.isFinite(costo) || costo <= 0) {
        next[`costo-${index}`] = 'El costo debe ser mayor a cero.';
      }
    });
    setErrors(next);
    return Object.keys(next).length === 0;
  }

  const totalPreview = lines.reduce((total, line) => {
    const cantidad = Number(line.cantidad);
    const costo = parseDecimalInput(line.costoUnitario);
    return total + (Number.isFinite(cantidad) && Number.isFinite(costo) ? cantidad * costo : 0);
  }, 0);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (!validate()) {
      return;
    }

    setSubmitting(true);
    setApiError(null);
    try {
      const input = {
        proveedorId: Number(proveedorId),
        fecha: `${fecha}T00:00:00Z`,
        observaciones: observaciones.trim() || null,
        detalles: lines.map((line) => ({
          productoId: Number(line.productoId),
          descripcion: line.descripcion.trim() || null,
          cantidad: Number(line.cantidad),
          costoUnitario: parseDecimalInput(line.costoUnitario),
        })),
      };

      if (compra) {
        await updateCompra(compra.id, input);
      } else {
        await createCompra(input);
      }
      onSaved();
    } catch (err) {
      if (err instanceof ApiError) {
        setApiError(err.message);
      } else {
        setApiError('No se pudo guardar la compra.');
      }
    } finally {
      setSubmitting(false);
    }
  }

  const proveedorOptions = proveedores.map((proveedor) => ({
    value: String(proveedor.id),
    label: proveedor.activo ? proveedor.nombre : `${proveedor.nombre} (inactivo)`,
  }));

  const productoOptions = productos.map((producto) => ({
    value: String(producto.id),
    label: `${producto.codigoSku} · ${producto.nombre}${producto.activo ? '' : ' (inactivo)'}`,
  }));

  return (
    <Modal
      open={open}
      title={compra ? `Editar compra ${compra.numero}` : 'Nueva compra'}
      onClose={onClose}
      size="modal-xl"
      footer={
        <>
          <AppButton variant="secondary" onClick={onClose} disabled={submitting}>
            Cancelar
          </AppButton>
          <AppButton type="submit" form="compra-form" loading={submitting}>
            {compra ? 'Guardar cambios' : 'Crear compra'}
          </AppButton>
        </>
      }
    >
      {loading ? (
        <LoadingSpinner label="Cargando proveedores y productos..." />
      ) : loadError ? (
        <AppAlert variant="danger" title="Error al cargar">
          {loadError}
        </AppAlert>
      ) : (
        <>
          {apiError ? (
            <AppAlert variant="danger" onClose={() => setApiError(null)}>
              {apiError}
            </AppAlert>
          ) : null}

          <AppAlert variant="info">
            Registrá una compra ya realizada al proveedor. Confirmar no mueve
            stock; Recibir genera el ingreso de stock y la deuda.
          </AppAlert>

          <form id="compra-form" onSubmit={onSubmit} noValidate>
            <div className="row">
              <div className="col-md-6">
                <AppSelect
                  label="Proveedor"
                  name="proveedorId"
                  required
                  options={proveedorOptions}
                  placeholder="Seleccionar proveedor..."
                  value={proveedorId}
                  error={errors.proveedor}
                  onChange={(event) => setProveedorId(event.target.value)}
                />
              </div>
              <div className="col-md-3">
                <AppInput
                  label="Fecha"
                  name="fecha"
                  type="date"
                  required
                  value={fecha}
                  onChange={(event) => setFecha(event.target.value)}
                />
              </div>
              <div className="col-md-3">
                <div className="mb-3">
                  <span className="form-label d-block">Total</span>
                  <div className="form-control bg-light font-monospace">{formatMoney(totalPreview)}</div>
                  <div className="form-text">Se calcula con cantidad × costo; el backend guarda el total definitivo.</div>
                </div>
              </div>
            </div>

            <AppTextarea
              label="Observaciones"
              name="observaciones"
              rows={2}
              maxLength={1000}
              value={observaciones}
              onChange={(event) => setObservaciones(event.target.value)}
            />

            <h2 className="h6 mt-2 mb-2">Detalle</h2>
            {errors.lines ? (
              <div className="text-danger small mb-2" role="alert">
                {errors.lines}
              </div>
            ) : null}
            <div className="table-responsive">
              <table className="table table-sm align-middle">
                <thead>
                  <tr className="small text-muted">
                    <th style={{ minWidth: '16rem' }}>Producto</th>
                    <th style={{ minWidth: '10rem' }}>Descripción</th>
                    <th style={{ width: '7rem' }}>Cantidad</th>
                    <th style={{ width: '9rem' }}>Costo unit.</th>
                    <th className="text-end" style={{ width: '8rem' }}>
                      Subtotal
                    </th>
                    <th style={{ width: '3rem' }} />
                  </tr>
                </thead>
                <tbody>
                  {lines.map((line, index) => {
                    const cantidad = Number(line.cantidad);
                    const costo = parseDecimalInput(line.costoUnitario);
                    const subtotal =
                      Number.isFinite(cantidad) && Number.isFinite(costo) ? cantidad * costo : 0;
                    return (
                      <tr key={index}>
                        <td>
                          <select
                            className={`form-select form-select-sm ${
                              errors[`producto-${index}`] ? 'is-invalid' : ''
                            }`}
                            value={line.productoId}
                            aria-label={`Producto de la línea ${index + 1}`}
                            onChange={(event) =>
                              updateLine(index, { productoId: event.target.value })
                            }
                          >
                            <option value="">Seleccionar...</option>
                            {productoOptions.map((option) => (
                              <option key={option.value} value={option.value}>
                                {option.label}
                              </option>
                            ))}
                          </select>
                          {errors[`producto-${index}`] ? (
                            <div className="invalid-feedback d-block">
                              {errors[`producto-${index}`]}
                            </div>
                          ) : null}
                        </td>
                        <td>
                          <input
                            type="text"
                            className="form-control form-control-sm"
                            placeholder="Opcional (snapshot)"
                            value={line.descripcion}
                            aria-label={`Descripción de la línea ${index + 1}`}
                            onChange={(event) =>
                              updateLine(index, { descripcion: event.target.value })
                            }
                          />
                        </td>
                        <td>
                          <input
                            type="number"
                            min={1}
                            step={1}
                            className={`form-control form-control-sm ${
                              errors[`cantidad-${index}`] ? 'is-invalid' : ''
                            }`}
                            value={line.cantidad}
                            aria-label={`Cantidad de la línea ${index + 1}`}
                            onChange={(event) =>
                              updateLine(index, { cantidad: event.target.value })
                            }
                          />
                          {errors[`cantidad-${index}`] ? (
                            <div className="invalid-feedback d-block">
                              {errors[`cantidad-${index}`]}
                            </div>
                          ) : null}
                        </td>
                        <td>
                          <input
                            type="text"
                            inputMode="decimal"
                            placeholder="0,00"
                            className={`form-control form-control-sm ${
                              errors[`costo-${index}`] ? 'is-invalid' : ''
                            }`}
                            value={line.costoUnitario}
                            aria-label={`Costo unitario de la línea ${index + 1}`}
                            onChange={(event) =>
                              updateLine(index, { costoUnitario: event.target.value })
                            }
                          />
                          {errors[`costo-${index}`] ? (
                            <div className="invalid-feedback d-block">
                              {errors[`costo-${index}`]}
                            </div>
                          ) : null}
                        </td>
                        <td className="text-end font-monospace">{formatMoney(subtotal)}</td>
                        <td className="text-end">
                          <button
                            type="button"
                            className="btn btn-outline-danger btn-sm"
                            title="Quitar línea"
                            disabled={lines.length === 1}
                            onClick={() => removeLine(index)}
                          >
                            <i className="bi bi-trash" aria-hidden="true" />
                          </button>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>

            <AppButton
              variant="outline-secondary"
              icon={<i className="bi bi-plus-lg me-1" aria-hidden="true" />}
              onClick={addLine}
            >
              Agregar línea
            </AppButton>
          </form>
        </>
      )}
    </Modal>
  );
}
