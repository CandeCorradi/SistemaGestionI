'use client';

/**
 * Compras a proveedor (Fase 3, functional-spec §7A): listado con filtros de
 * proveedor/estado/fechas, alta y edición sólo en Borrador, y detalle con
 * transiciones Confirmar/Recibir/Cancelar. La autorización real es del
 * backend (COMPRAS_*); la UI sólo oculta acciones sin permiso.
 */

import { useCallback, useEffect, useState } from 'react';
import { useAuth } from '@/features/auth/auth-provider';
import { CompraDetailModal } from '@/features/compras/compra-detail-modal';
import { CompraFormModal } from '@/features/compras/compra-form-modal';
import { getCompra, listCompras } from '@/services/compras';
import { listProveedores } from '@/services/proveedores';
import { usePagedList, type PagedQuery } from '@/hooks/usePagedList';
import { formatDate, formatDateOnly, formatMoney } from '@/lib/format';
import {
  ESTADO_COMPRA_BADGE,
  ESTADO_COMPRA_LABELS,
  type Compra,
  type CompraListItem,
  type EstadoCompra,
  type ProveedorList,
} from '@/types/api';
import { PanelCard } from '@/components/ui/cards';
import { DataTable } from '@/components/ui/data-table';
import { AppAlert } from '@/components/ui/app-alert';
import { AppButton } from '@/components/ui/app-button';
import { EmptyState } from '@/components/ui/empty-state';
import { LoadingSpinner } from '@/components/ui/loading-spinner';
import { Pagination } from '@/components/ui/pagination';

const ESTADOS: EstadoCompra[] = [0, 1, 2, 3];

export default function ComprasPage() {
  const { can } = useAuth();
  const puedeVerProveedores = can('PROVEEDORES_VIEW');

  const [estadoFilter, setEstadoFilter] = useState<EstadoCompra | ''>('');
  const [proveedorFilter, setProveedorFilter] = useState('');
  const [dateFrom, setDateFrom] = useState('');
  const [dateTo, setDateTo] = useState('');
  const [proveedores, setProveedores] = useState<ProveedorList[]>([]);

  useEffect(() => {
    if (!puedeVerProveedores) {
      return;
    }
    const controller = new AbortController();
    listProveedores({ pageSize: 100 }, controller.signal)
      .then((page) => setProveedores(page.items))
      .catch(() => setProveedores([]));
    return () => controller.abort();
  }, [puedeVerProveedores]);

  const fetcher = useCallback(
    (query: PagedQuery, signal?: AbortSignal) =>
      listCompras(
        {
          page: query.page,
          pageSize: query.pageSize,
          search: query.search,
          estado: estadoFilter === '' ? undefined : estadoFilter,
          proveedorId: proveedorFilter === '' ? undefined : Number(proveedorFilter),
          dateFrom: dateFrom || undefined,
          dateTo: dateTo || undefined,
        },
        signal
      ),
    [estadoFilter, proveedorFilter, dateFrom, dateTo]
  );

  const list = usePagedList<CompraListItem>({
    fetcher,
    fetcherKey: `${estadoFilter}|${proveedorFilter}|${dateFrom}|${dateTo}`,
  });

  const [detailId, setDetailId] = useState<number | null>(null);
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<Compra | null>(null);
  const [editError, setEditError] = useState<string | null>(null);

  if (!can('COMPRAS_VIEW')) {
    return (
      <AppAlert variant="warning" title="Sin permiso">
        No tenés permiso para ver las compras (<code>COMPRAS_VIEW</code>).
      </AppAlert>
    );
  }

  function openCreate() {
    setEditing(null);
    setEditError(null);
    setFormOpen(true);
  }

  async function openEdit(row: CompraListItem) {
    setEditError(null);
    try {
      const compra = await getCompra(row.id);
      setEditing(compra);
      setFormOpen(true);
    } catch (err) {
      setEditError(err instanceof Error ? err.message : 'No se pudo cargar la compra.');
    }
  }

  function onSaved() {
    setFormOpen(false);
    list.reload();
  }

  const hayFiltros =
    list.search !== '' ||
    estadoFilter !== '' ||
    proveedorFilter !== '' ||
    dateFrom !== '' ||
    dateTo !== '';

  return (
    <>
      <div className="d-flex flex-wrap justify-content-between align-items-center mb-4 gap-2">
        <div>
          <h1 className="h4 mb-1">Compras</h1>
          <p className="text-muted mb-0 small">
            {list.totalItems} compra{list.totalItems === 1 ? '' : 's'} · el stock y la deuda se
            generan al recibir la mercadería
          </p>
        </div>
        {can('COMPRAS_CREATE') ? (
          <AppButton
            onClick={openCreate}
            icon={<i className="bi bi-bag-plus me-1" aria-hidden="true" />}
          >
            Nueva compra
          </AppButton>
        ) : null}
      </div>

      {editError ? (
        <AppAlert variant="danger" onClose={() => setEditError(null)}>
          {editError}
        </AppAlert>
      ) : null}

      <PanelCard
        title="Listado"
        actions={
          <div className="d-flex flex-wrap gap-2 align-items-center">
            <div className="input-group input-group-sm" style={{ width: '14rem' }}>
              <span className="input-group-text bg-white">
                <i className="bi bi-search" aria-hidden="true" />
              </span>
              <input
                type="search"
                className="form-control"
                placeholder="Número o proveedor..."
                value={list.search}
                onChange={(event) => list.setSearch(event.target.value)}
                aria-label="Buscar compras por número o proveedor"
              />
            </div>
            {puedeVerProveedores ? (
              <select
                className="form-select form-select-sm"
                style={{ width: '11rem' }}
                value={proveedorFilter}
                aria-label="Filtrar por proveedor"
                onChange={(event) => setProveedorFilter(event.target.value)}
              >
                <option value="">Todos los proveedores</option>
                {proveedores.map((proveedor) => (
                  <option key={proveedor.id} value={proveedor.id}>
                    {proveedor.nombre}
                  </option>
                ))}
              </select>
            ) : null}
            <select
              className="form-select form-select-sm"
              style={{ width: '9.5rem' }}
              value={estadoFilter === '' ? '' : String(estadoFilter)}
              aria-label="Filtrar por estado"
              onChange={(event) =>
                setEstadoFilter(
                  event.target.value === '' ? '' : (Number(event.target.value) as EstadoCompra)
                )
              }
            >
              <option value="">Todos</option>
              {ESTADOS.map((value) => (
                <option key={value} value={value}>
                  {ESTADO_COMPRA_LABELS[value]}
                </option>
              ))}
            </select>
            <input
              type="date"
              className="form-control form-control-sm"
              style={{ width: '9.5rem' }}
              value={dateFrom}
              aria-label="Filtrar compras desde fecha"
              onChange={(event) => setDateFrom(event.target.value)}
            />
            <input
              type="date"
              className="form-control form-control-sm"
              style={{ width: '9.5rem' }}
              value={dateTo}
              aria-label="Filtrar compras hasta fecha"
              onChange={(event) => setDateTo(event.target.value)}
            />
          </div>
        }
      >
        {list.loading ? (
          <LoadingSpinner label="Cargando compras..." />
        ) : list.forbidden ? (
          <div className="p-3">
            <AppAlert variant="warning" title="Sin permiso">
              Tu usuario no tiene permiso para consultar compras.
            </AppAlert>
          </div>
        ) : list.error ? (
          <div className="p-3">
            <AppAlert variant="danger" title="Error al cargar">
              {list.error}
            </AppAlert>
          </div>
        ) : list.items.length === 0 ? (
          <EmptyState
            icon="bi-bag-check"
            title="Sin compras"
            description={
              hayFiltros
                ? 'Ninguna compra coincide con los filtros.'
                : 'Registrá la primera compra a proveedor con el botón "Nueva compra".'
            }
          />
        ) : (
          <>
            <DataTable
              columns={[
                {
                  header: 'Número',
                  render: (row: CompraListItem) => (
                    <span className="font-monospace small">{row.numero}</span>
                  ),
                },
                {
                  header: 'Proveedor',
                  render: (row: CompraListItem) => (
                    <span className="fw-semibold">
                      {row.proveedorNombre ?? `#${row.proveedorId}`}
                    </span>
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
              rows={list.items}
              rowKey={(row) => row.id}
              actions={(row) => (
                <div className="btn-group btn-group-sm">
                  <button
                    type="button"
                    className="btn btn-outline-secondary"
                    title="Ver detalle y acciones"
                    onClick={() => setDetailId(row.id)}
                  >
                    <i className="bi bi-eye" aria-hidden="true" />
                  </button>
                  {can('COMPRAS_UPDATE') && row.estado === 0 ? (
                    <button
                      type="button"
                      className="btn btn-outline-primary"
                      title="Editar (sólo en Borrador)"
                      onClick={() => void openEdit(row)}
                    >
                      <i className="bi bi-pencil" aria-hidden="true" />
                    </button>
                  ) : null}
                </div>
              )}
            />
            <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 border-top p-3">
              <span className="small text-muted">
                Página {list.page} de {Math.max(list.totalPages, 1)} · {list.totalItems} resultados
              </span>
              <Pagination page={list.page} totalPages={list.totalPages} onPageChange={list.setPage} />
            </div>
          </>
        )}
      </PanelCard>

      {detailId !== null ? (
        <CompraDetailModal
          open
          compraId={detailId}
          onClose={() => setDetailId(null)}
          onChanged={() => list.reload()}
        />
      ) : null}

      {formOpen ? (
        <CompraFormModal
          open
          compra={editing}
          onClose={() => setFormOpen(false)}
          onSaved={onSaved}
        />
      ) : null}
    </>
  );
}
