'use client';

/**
 * Detalle de proveedor y cuenta corriente (Fase 3, functional-spec §7A).
 *
 * Muestra los datos del proveedor, sus compras (todos los estados), los
 * pagos registrados —incluidos los anulados con su motivo— y el historial
 * cronológico de la cuenta corriente. La deuda y el saldo a favor los
 * calcula siempre el backend; aquí sólo se presentan. Las acciones están
 * protegidas por COMPRAS_VIEW, PROVEEDORES_PAGOS_CREATE y
 * PROVEEDORES_PAGOS_CANCEL, y el backend valida cada permiso.
 */

import { useCallback, useEffect, useMemo, useState } from 'react';
import Link from 'next/link';
import { useParams } from 'next/navigation';
import { useAuth } from '@/features/auth/auth-provider';
import { ProveedorFormModal } from '@/features/proveedores/proveedor-form-modal';
import { CompraDetailModal } from '@/features/compras/compra-detail-modal';
import { PagoProveedorFormModal } from '@/features/pagos-proveedores/pago-proveedor-form-modal';
import { AnularPagoProveedorModal } from '@/features/pagos-proveedores/anular-pago-proveedor-modal';
import { getProveedor } from '@/services/proveedores';
import { getCuentaCorriente } from '@/services/pagos-proveedores';
import { listCompras } from '@/services/compras';
import { formatDate, formatDateOnly, formatDateTime, formatMoney } from '@/lib/format';
import {
  ESTADO_COMPRA_BADGE,
  ESTADO_COMPRA_LABELS,
  ESTADO_PAGO_PROVEEDOR_BADGE,
  ESTADO_PAGO_PROVEEDOR_LABELS,
  METODO_PAGO_LABELS,
  type CompraListItem,
  type CuentaCorrienteProveedor,
  type EstadoCompra,
  type EstadoPagoProveedor,
  type MovimientoCuentaProveedor,
  type PagoProveedorItem,
  type Proveedor,
} from '@/types/api';
import { PanelCard, StatCard } from '@/components/ui/cards';
import { DataTable } from '@/components/ui/data-table';
import { StatusBadge } from '@/components/ui/status-badge';
import { AppAlert } from '@/components/ui/app-alert';
import { AppButton } from '@/components/ui/app-button';
import { EmptyState } from '@/components/ui/empty-state';
import { LoadingSpinner } from '@/components/ui/loading-spinner';

const ESTADOS_COMPRA: EstadoCompra[] = [0, 1, 2, 3];
const ESTADOS_PAGO: EstadoPagoProveedor[] = [0, 1];

export default function ProveedorDetailPage() {
  const params = useParams<{ id: string }>();
  const proveedorId = Number(params?.id);
  const { can } = useAuth();

  const puedeVerProveedor = can('PROVEEDORES_VIEW');
  const puedeVerPagos = can('PROVEEDORES_PAGOS_VIEW');
  const puedeEditar = can('PROVEEDORES_UPDATE');
  const puedeRegistrarPago = can('PROVEEDORES_PAGOS_CREATE');
  const puedeAnularPago = can('PROVEEDORES_PAGOS_CANCEL');
  const puedeVerCompras = can('COMPRAS_VIEW');

  const [proveedor, setProveedor] = useState<Proveedor | null>(null);
  const [cuenta, setCuenta] = useState<CuentaCorrienteProveedor | null>(null);
  const [compras, setCompras] = useState<CompraListItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [reloadKey, setReloadKey] = useState(0);

  const [editOpen, setEditOpen] = useState(false);
  const [paymentOpen, setPaymentOpen] = useState(false);
  const [cancelTarget, setCancelTarget] = useState<PagoProveedorItem | null>(null);
  const [detailCompraId, setDetailCompraId] = useState<number | null>(null);
  const [compraFilter, setCompraFilter] = useState<EstadoCompra | ''>('');
  const [pagoFilter, setPagoFilter] = useState<EstadoPagoProveedor | ''>('');

  const recargar = useCallback(() => {
    setError(null);
    setReloadKey((key) => key + 1);
  }, []);

  useEffect(() => {
    if (!puedeVerProveedor || !Number.isInteger(proveedorId) || proveedorId <= 0) {
      return;
    }

    const controller = new AbortController();

    Promise.all([
      getProveedor(proveedorId, controller.signal),
      puedeVerPagos
        ? getCuentaCorriente(proveedorId, controller.signal)
        : Promise.resolve<CuentaCorrienteProveedor | null>(null),
      puedeVerCompras
        ? listCompras(
            { proveedorId, pageSize: 100 },
            controller.signal
          )
        : Promise.resolve({ items: [] as CompraListItem[] }),
    ])
      .then(([proveedorData, cuentaData, comprasData]) => {
        setProveedor(proveedorData);
        setCuenta(cuentaData);
        setCompras(comprasData.items);
      })
      .catch((err: unknown) => {
        if (!controller.signal.aborted) {
          setError(
            err instanceof Error ? err.message : 'No se pudo cargar el proveedor.'
          );
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setLoading(false);
        }
      });

    return () => controller.abort();
  }, [proveedorId, puedeVerProveedor, puedeVerPagos, puedeVerCompras, reloadKey]);

  const comprasFiltradas = useMemo(() => {
    return compraFilter === ''
      ? compras
      : compras.filter((compra) => compra.estado === compraFilter);
  }, [compras, compraFilter]);

  const pagosFiltrados = useMemo(() => {
    if (!cuenta) {
      return [] as PagoProveedorItem[];
    }
    return pagoFilter === ''
      ? cuenta.pagos
      : cuenta.pagos.filter((pago) => pago.estado === pagoFilter);
  }, [cuenta, pagoFilter]);

  const comprasParaImputar = useMemo(() => {
    const origen = compras.length > 0 ? compras : cuenta?.compras ?? [];
    return origen.filter((compra) => compra.estado === 2);
  }, [compras, cuenta]);

  if (!puedeVerProveedor) {
    return (
      <AppAlert variant="warning" title="Sin permiso">
        No tenés permiso para ver proveedores (<code>PROVEEDORES_VIEW</code>).
      </AppAlert>
    );
  }

  if (!Number.isInteger(proveedorId) || proveedorId <= 0) {
    return (
      <AppAlert variant="danger" title="Proveedor inválido">
        La dirección no corresponde a un proveedor válido.
      </AppAlert>
    );
  }

  return (
    <>
      <div className="d-flex flex-wrap justify-content-between align-items-start gap-2 mb-4">
        <div>
          <Link
            href="/proveedores"
            className="small text-decoration-none d-inline-flex align-items-center mb-2"
          >
            <i className="bi bi-arrow-left me-1" aria-hidden="true" />
            Volver a proveedores
          </Link>
          <div className="d-flex flex-wrap align-items-center gap-2">
            <h1 className="h4 mb-0">{proveedor?.nombre ?? 'Proveedor'}</h1>
            {proveedor ? <StatusBadge active={proveedor.activo} /> : null}
          </div>
          <p className="text-muted mb-0 small">
            Ficha, compras, pagos y cuenta corriente del proveedor
          </p>
        </div>
        {proveedor && puedeEditar ? (
          <AppButton
            variant="outline-secondary"
            icon={<i className="bi bi-pencil me-1" aria-hidden="true" />}
            onClick={() => setEditOpen(true)}
          >
            Editar proveedor
          </AppButton>
        ) : null}
      </div>

      {actionError ? (
        <AppAlert variant="danger" onClose={() => setActionError(null)}>
          {actionError}
        </AppAlert>
      ) : null}

      {loading ? (
        <LoadingSpinner label="Cargando proveedor..." />
      ) : error ? (
        <AppAlert variant="danger" title="Error al cargar">
          {error}
        </AppAlert>
      ) : proveedor ? (
        <>
          {puedeVerPagos && cuenta ? (
            <div className="row g-3 mb-4">
              <div className="col-sm-6 col-xl-3">
                <StatCard
                  title="Deuda"
                  value={formatMoney(cuenta.deuda)}
                  icon="bi-exclamation-circle"
                  tone={cuenta.deuda > 0 ? 'bg-danger' : 'bg-success'}
                  footer="Compras recibidas menos pagos válidos"
                />
              </div>
              <div className="col-sm-6 col-xl-3">
                <StatCard
                  title="Saldo a favor"
                  value={formatMoney(cuenta.saldoAFavor)}
                  icon="bi-wallet2"
                  tone="bg-success"
                  footer="Sobrepagos y pagos a cuenta"
                />
              </div>
              <div className="col-sm-6 col-xl-3">
                <StatCard
                  title="Compras recibidas"
                  value={formatMoney(cuenta.totalComprasRecibidas)}
                  icon="bi-bag-check"
                  tone="bg-primary"
                  footer={`${compras.filter((compra) => compra.estado === 2).length} compra(s) recibida(s)`}
                />
              </div>
              <div className="col-sm-6 col-xl-3">
                <StatCard
                  title="Total pagado"
                  value={formatMoney(cuenta.totalPagado)}
                  icon="bi-cash-coin"
                  tone="bg-secondary"
                  footer="Sólo pagos registrados (no anulados)"
                />
              </div>
            </div>
          ) : null}

          <div className="row g-3 mb-4">
            <div className="col-lg-5">
              <PanelCard title="Datos del proveedor">
                <div className="p-3">
                  <dl className="row small mb-0">
                    <dt className="col-sm-4 text-muted fw-normal">Contacto</dt>
                    <dd className="col-sm-8">{proveedor.contacto ?? '—'}</dd>
                    <dt className="col-sm-4 text-muted fw-normal">Email</dt>
                    <dd className="col-sm-8">{proveedor.email ?? '—'}</dd>
                    <dt className="col-sm-4 text-muted fw-normal">Teléfono</dt>
                    <dd className="col-sm-8">{proveedor.telefono ?? '—'}</dd>
                    <dt className="col-sm-4 text-muted fw-normal">Dirección</dt>
                    <dd className="col-sm-8">{proveedor.direccion ?? '—'}</dd>
                    <dt className="col-sm-4 text-muted fw-normal">Notas</dt>
                    <dd className="col-sm-8 mb-0">{proveedor.notas ?? '—'}</dd>
                    <dt className="col-sm-4 text-muted fw-normal">Alta</dt>
                    <dd className="col-sm-8 mb-0">{formatDate(proveedor.fechaCreacion)}</dd>
                  </dl>
                </div>
              </PanelCard>
            </div>
            <div className="col-lg-7">
              <PanelCard title="Resumen de operaciones">
                <div className="p-3">
                  {puedeVerPagos && cuenta ? (
                    <dl className="row small mb-0">
                      <dt className="col-sm-6 text-muted fw-normal">Compras totales</dt>
                      <dd className="col-sm-6 text-end">{compras.length}</dd>
                      <dt className="col-sm-6 text-muted fw-normal">Pagos registrados</dt>
                      <dd className="col-sm-6 text-end">
                        {cuenta.pagos.filter((pago) => pago.estado === 0).length}
                      </dd>
                      <dt className="col-sm-6 text-muted fw-normal">Pagos anulados</dt>
                      <dd className="col-sm-6 text-end">
                        {cuenta.pagos.filter((pago) => pago.estado === 1).length}
                      </dd>
                      <dt className="col-sm-6 text-muted fw-normal">Compras en borrador/confirmadas</dt>
                      <dd className="col-sm-6 text-end mb-0">
                        {compras.filter((compra) => compra.estado === 0 || compra.estado === 1).length}
                      </dd>
                    </dl>
                  ) : (
                    <AppAlert variant="info">
                      No tenés permiso para consultar la cuenta corriente
                      (<code>PROVEEDORES_PAGOS_VIEW</code>).
                    </AppAlert>
                  )}
                </div>
              </PanelCard>
            </div>
          </div>

          {puedeVerCompras ? (
            <>
              <PanelCard
                title="Compras del proveedor"
                actions={
                  <select
                    className="form-select form-select-sm"
                    style={{ width: '10rem' }}
                    value={compraFilter === '' ? '' : String(compraFilter)}
                    aria-label="Filtrar compras por estado"
                    onChange={(event) =>
                      setCompraFilter(
                        event.target.value === ''
                          ? ''
                          : (Number(event.target.value) as EstadoCompra)
                      )
                    }
                  >
                    <option value="">Todos los estados</option>
                    {ESTADOS_COMPRA.map((estado) => (
                      <option key={estado} value={estado}>
                        {ESTADO_COMPRA_LABELS[estado]}
                      </option>
                    ))}
                  </select>
                }
              >
                {comprasFiltradas.length === 0 ? (
                  <EmptyState
                    icon="bi-bag"
                    title="Sin compras"
                    description={
                      compraFilter === ''
                        ? 'El proveedor todavía no tiene compras registradas.'
                        : 'Ninguna compra coincide con el estado seleccionado.'
                    }
                  />
                ) : (
                  <DataTable
                    columns={[
                      {
                        header: 'Número',
                        render: (row: CompraListItem) => (
                          <span className="font-monospace small">{row.numero}</span>
                        ),
                      },
                      {
                        header: 'Fecha',
                        render: (row: CompraListItem) => formatDateOnly(row.fecha),
                      },
                      {
                        header: 'Estado',
                        render: (row: CompraListItem) => (
                          <span className={`badge ${ESTADO_COMPRA_BADGE[row.estado]}`}>
                            {ESTADO_COMPRA_LABELS[row.estado]}
                          </span>
                        ),
                        className: 'text-center',
                      },
                      {
                        header: 'Recepción',
                        render: (row: CompraListItem) =>
                          row.fechaRecepcion ? formatDate(row.fechaRecepcion) : '—',
                      },
                      {
                        header: 'Total',
                        render: (row: CompraListItem) => (
                          <span className="font-monospace">{formatMoney(row.total)}</span>
                        ),
                        className: 'text-end',
                      },
                    ]}
                    rows={comprasFiltradas}
                    rowKey={(row) => row.id}
                    actions={(row) =>
                      puedeVerCompras ? (
                        <button
                          type="button"
                          className="btn btn-outline-secondary btn-sm"
                          title="Ver detalle de la compra"
                          onClick={() => setDetailCompraId(row.id)}
                        >
                          <i className="bi bi-eye" aria-hidden="true" />
                        </button>
                      ) : null
                    }
                  />
                )}
              </PanelCard>
            </>
          ) : null}

          {puedeVerPagos && cuenta ? (
            <>
              <div className="mt-4">
                <PanelCard
                  title="Pagos y cuenta corriente"
                  actions={
                    <div className="d-flex flex-wrap gap-2">
                      <select
                        className="form-select form-select-sm"
                        style={{ width: '9.5rem' }}
                        value={pagoFilter === '' ? '' : String(pagoFilter)}
                        aria-label="Filtrar pagos por estado"
                        onChange={(event) =>
                          setPagoFilter(
                            event.target.value === ''
                              ? ''
                              : (Number(event.target.value) as EstadoPagoProveedor)
                          )
                        }
                      >
                        <option value="">Todos los pagos</option>
                        {ESTADOS_PAGO.map((estado) => (
                          <option key={estado} value={estado}>
                            {ESTADO_PAGO_PROVEEDOR_LABELS[estado]}
                          </option>
                        ))}
                      </select>
                      {puedeRegistrarPago ? (
                        <AppButton
                          variant="success"
                          icon={<i className="bi bi-cash-coin me-1" aria-hidden="true" />}
                          onClick={() => setPaymentOpen(true)}
                        >
                          Registrar pago
                        </AppButton>
                      ) : null}
                    </div>
                  }
                >
                  {pagosFiltrados.length === 0 ? (
                    <EmptyState
                      icon="bi-cash-stack"
                      title="Sin pagos"
                      description={
                        pagoFilter === ''
                          ? 'El proveedor todavía no tiene pagos registrados.'
                          : 'Ningún pago coincide con el estado seleccionado.'
                      }
                    />
                  ) : (
                    <DataTable
                      columns={[
                        {
                          header: 'Fecha',
                          render: (row: PagoProveedorItem) => formatDateTime(row.fechaPago),
                        },
                        {
                          header: 'Imputación',
                          render: (row: PagoProveedorItem) =>
                            row.compraNumero ? (
                              <span className="font-monospace small">{row.compraNumero}</span>
                            ) : (
                              <span className="small">A cuenta</span>
                            ),
                        },
                        {
                          header: 'Importe',
                          render: (row: PagoProveedorItem) => (
                            <span className="font-monospace">{formatMoney(row.importe)}</span>
                          ),
                          className: 'text-end',
                        },
                        {
                          header: 'Método',
                          render: (row: PagoProveedorItem) => METODO_PAGO_LABELS[row.metodo],
                        },
                        {
                          header: 'Referencia',
                          render: (row: PagoProveedorItem) => row.referencia ?? '—',
                        },
                        {
                          header: 'Estado',
                          render: (row: PagoProveedorItem) => (
                            <div>
                              <span
                                className={`badge ${ESTADO_PAGO_PROVEEDOR_BADGE[row.estado]}`}
                              >
                                {ESTADO_PAGO_PROVEEDOR_LABELS[row.estado]}
                              </span>
                              {row.estado === 1 && row.motivoAnulacion ? (
                                <div className="small text-muted mt-1">{row.motivoAnulacion}</div>
                              ) : null}
                            </div>
                          ),
                        },
                        {
                          header: 'Registrado por',
                          render: (row: PagoProveedorItem) => row.usuarioNombre ?? '—',
                        },
                      ]}
                      rows={pagosFiltrados}
                      rowKey={(row) => row.id}
                      actions={(row) =>
                        row.estado === 0 && puedeAnularPago ? (
                          <button
                            type="button"
                            className="btn btn-outline-danger btn-sm"
                            title="Anular pago"
                            onClick={() => setCancelTarget(row)}
                          >
                            <i className="bi bi-slash-circle" aria-hidden="true" />
                          </button>
                        ) : null
                      }
                    />
                  )}
                </PanelCard>
              </div>

              <div className="mt-4">
                <PanelCard title="Historial cronológico de la cuenta">
                  {cuenta.historial.length === 0 ? (
                    <EmptyState
                      icon="bi-clock-history"
                      title="Sin movimientos"
                      description="Las compras recibidas y los pagos válidos aparecerán aquí."
                    />
                  ) : (
                    <DataTable
                      columns={[
                        {
                          header: 'Fecha',
                          render: (row: MovimientoCuentaProveedor) => formatDateTime(row.fecha),
                        },
                        {
                          header: 'Tipo',
                          render: (row: MovimientoCuentaProveedor) => (
                            <span
                              className={`badge ${
                                row.tipo === 'Compra' ? 'text-bg-primary' : 'text-bg-success'
                              }`}
                            >
                              {row.tipo}
                            </span>
                          ),
                        },
                        {
                          header: 'Descripción',
                          render: (row: MovimientoCuentaProveedor) => (
                            <div>
                              <div>{row.descripcion}</div>
                              {row.referencia ? (
                                <div className="small text-muted font-monospace">{row.referencia}</div>
                              ) : null}
                            </div>
                          ),
                        },
                        {
                          header: 'Debe',
                          render: (row: MovimientoCuentaProveedor) =>
                            row.debe > 0 ? (
                              <span className="font-monospace text-danger">
                                {formatMoney(row.debe)}
                              </span>
                            ) : (
                              '—'
                            ),
                          className: 'text-end',
                        },
                        {
                          header: 'Haber',
                          render: (row: MovimientoCuentaProveedor) =>
                            row.haber > 0 ? (
                              <span className="font-monospace text-success">
                                {formatMoney(row.haber)}
                              </span>
                            ) : (
                              '—'
                            ),
                          className: 'text-end',
                        },
                        {
                          header: 'Saldo',
                          render: (row: MovimientoCuentaProveedor) => (
                            <span
                              className={`font-monospace fw-semibold ${
                                row.saldoAcumulado > 0 ? 'text-danger' : 'text-success'
                              }`}
                            >
                              {formatMoney(row.saldoAcumulado)}
                            </span>
                          ),
                          className: 'text-end',
                        },
                      ]}
                      rows={cuenta.historial}
                      rowKey={(_row, index) => index}
                    />
                  )}
                </PanelCard>
              </div>
            </>
          ) : null}
        </>
      ) : null}

      {proveedor ? (
        <ProveedorFormModal
          open={editOpen}
          proveedor={proveedor}
          onClose={() => setEditOpen(false)}
          onSaved={() => {
            setEditOpen(false);
            recargar();
          }}
        />
      ) : null}

      {puedeVerPagos && cuenta ? (
        <>
          {paymentOpen ? (
            <PagoProveedorFormModal
              open
              proveedorId={proveedorId}
              compras={comprasParaImputar}
              onClose={() => setPaymentOpen(false)}
              onSaved={() => {
                setPaymentOpen(false);
                recargar();
              }}
            />
          ) : null}

          <AnularPagoProveedorModal
            open={cancelTarget !== null}
            proveedorId={proveedorId}
            pago={cancelTarget}
            onClose={() => setCancelTarget(null)}
            onSaved={() => {
              setCancelTarget(null);
              recargar();
            }}
          />
        </>
      ) : null}

      {detailCompraId !== null && puedeVerCompras ? (
        <CompraDetailModal
          open
          compraId={detailCompraId}
          onClose={() => setDetailCompraId(null)}
          onChanged={recargar}
        />
      ) : null}
    </>
  );
}
