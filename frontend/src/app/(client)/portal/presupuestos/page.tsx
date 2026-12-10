'use client';

/**
 * Presupuestos del Portal Cliente (functional-spec §23): listado propio
 * paginado con filtro de estado, solicitud de presupuesto describiendo el
 * trabajo (ítem sin precio que cotiza el equipo) y acceso al detalle para
 * aceptar (BR-064/BR-065).
 */

import { useCallback, useEffect, useState } from 'react';
import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { ApiError } from '@/services/api-client';
import { getCatalogo } from '@/services/catalogo';
import { getShowroom } from '@/services/showroom';
import { listMyQuotes, requestQuote } from '@/services/portal';
import { usePagedList, type PagedQuery } from '@/hooks/usePagedList';
import { formatDate, formatMoney } from '@/lib/format';
import {
  ESTADO_PRESUPUESTO_BADGE,
  ESTADO_PRESUPUESTO_LABELS,
  type CatalogoProducto,
  type EstadoPresupuesto,
  type QuoteListItem,
  type ShowroomTrabajo,
} from '@/types/api';
import { PanelCard } from '@/components/ui/cards';
import { DataTable } from '@/components/ui/data-table';
import { AppAlert } from '@/components/ui/app-alert';
import { AppButton } from '@/components/ui/app-button';
import { AppInput, AppTextarea } from '@/components/ui/form-fields';
import { EmptyState } from '@/components/ui/empty-state';
import { LoadingSpinner } from '@/components/ui/loading-spinner';
import { Modal } from '@/components/ui/modal';
import { Pagination } from '@/components/ui/pagination';
import { StorageImage } from '@/components/ui/storage-image';

const ESTADOS: EstadoPresupuesto[] = [0, 1, 2, 3, 4, 5];

/** Descripción inicial de la solicitud a partir del mueble del catálogo. */
function buildQuoteDescription(producto: CatalogoProducto): string {
  const lines = [producto.nombre];
  lines.push(`Producto del catálogo #${producto.id}`);
  lines.push(`Precio de referencia: ${formatMoney(producto.precio)}`);

  const descripcion = producto.descripcion?.trim();
  if (descripcion) {
    lines.push(
      `Descripción: ${descripcion.length > 140 ? `${descripcion.slice(0, 137)}...` : descripcion}`
    );
  }
  if (producto.categoria) {
    lines.push(`Categoría: ${producto.categoria}`);
  }
  if (producto.material) {
    lines.push(`Material: ${producto.material}`);
  }
  if (producto.acabado) {
    lines.push(`Acabado: ${producto.acabado}`);
  }
  if (producto.color) {
    lines.push(`Color: ${producto.color}`);
  }
  if (producto.dimensiones) {
    lines.push(`Medidas: ${producto.dimensiones}`);
  }
  if (producto.esPersonalizado) {
    lines.push('Pieza a medida');
  }
  return lines.join('\n').slice(0, 500);
}

type QuoteOrigin =
  | { kind: 'product'; product: CatalogoProducto }
  | { kind: 'work'; work: ShowroomTrabajo };

/** Descripción inicial de la solicitud a partir de un trabajo del showroom. */
function buildWorkQuoteDescription(trabajo: ShowroomTrabajo): string {
  const lines = [`Quiero algo similar a: ${trabajo.nombre}`];
  lines.push(`Trabajo realizado del showroom #${trabajo.id}`);

  const descripcion = trabajo.descripcion?.trim();
  if (descripcion) {
    lines.push(
      `Descripción: ${descripcion.length > 140 ? `${descripcion.slice(0, 137)}...` : descripcion}`
    );
  }
  if (trabajo.tipoMueble) {
    lines.push(`Tipo de mueble: ${trabajo.tipoMueble}`);
  }
  if (trabajo.categoria) {
    lines.push(`Categoría: ${trabajo.categoria}`);
  }
  if (trabajo.medidas) {
    lines.push(`Medidas: ${trabajo.medidas}`);
  }
  if (trabajo.melamina) {
    lines.push(`Melamina: ${trabajo.melamina}`);
  }
  if (trabajo.accesorios) {
    lines.push(`Accesorios: ${trabajo.accesorios}`);
  }
  if (trabajo.tags.length > 0) {
    lines.push(`Etiquetas: ${trabajo.tags.join(', ')}`);
  }
  lines.push('Sin precio de referencia: cotizar a medida.');
  return lines.join('\n').slice(0, 500);
}

export default function PortalQuotesPage() {
  const router = useRouter();
  const [statusFilter, setStatusFilter] = useState<EstadoPresupuesto | ''>('');
  const [requestOpen, setRequestOpen] = useState(false);
  const [description, setDescription] = useState('');
  const [cantidad, setCantidad] = useState('1');
  const [fieldError, setFieldError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [requestOk, setRequestOk] = useState<string | null>(null);
  const [origin, setOrigin] = useState<QuoteOrigin | null>(null);

  const fetcher = useCallback(
    (query: PagedQuery, signal?: AbortSignal) =>
      listMyQuotes(
        {
          page: query.page,
          pageSize: query.pageSize,
          search: query.search,
          status: statusFilter === '' ? undefined : statusFilter,
        },
        signal
      ),
    [statusFilter]
  );

  const list = usePagedList<QuoteListItem>({
    fetcher,
    fetcherKey: String(statusFilter),
  });

  useEffect(() => {
    const params = new URLSearchParams(window.location.search);
    if (params.get('solicitar') !== '1') {
      return;
    }

    const productoId = Number(params.get('productoId'));
    const trabajoId = Number(params.get('trabajoId'));
    const fromProduct = Number.isInteger(productoId) && productoId > 0;
    const fromWork = Number.isInteger(trabajoId) && trabajoId > 0;

    if (!fromProduct && !fromWork) {
      return;
    }

    let cancelled = false;
    const controller = new AbortController();

    const load = async () => {
      try {
        if (fromProduct) {
          const producto = await getCatalogo(productoId, controller.signal);
          if (cancelled) {
            return;
          }
          setOrigin({ kind: 'product', product: producto });
          setDescription(buildQuoteDescription(producto));
        } else {
          const trabajo = await getShowroom(trabajoId, controller.signal);
          if (cancelled) {
            return;
          }
          setOrigin({ kind: 'work', work: trabajo });
          setDescription(buildWorkQuoteDescription(trabajo));
        }
        setCantidad('1');
        setFieldError(null);
        setFormError(null);
        setRequestOk(null);
        setRequestOpen(true);
      } catch (err) {
        if (!cancelled) {
          const notFound = err instanceof ApiError && err.isNotFound;
          setFormError(
            fromProduct
              ? notFound
                ? 'El mueble seleccionado ya no está disponible. Podés describir la solicitud manualmente.'
                : 'No pudimos cargar el mueble seleccionado. Podés describir la solicitud manualmente.'
              : notFound
                ? 'El trabajo seleccionado ya no está disponible. Podés describir la solicitud manualmente.'
                : 'No pudimos cargar el trabajo seleccionado. Podés describir la solicitud manualmente.'
          );
          setRequestOpen(true);
        }
      } finally {
        if (!cancelled) {
          router.replace('/portal/presupuestos', { scroll: false });
        }
      }
    };

    void load();
    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [router]);

  function openRequest() {
    setOrigin(null);
    setDescription('');
    setCantidad('1');
    setFieldError(null);
    setFormError(null);
    setRequestOk(null);
    setRequestOpen(true);
  }

  async function submitRequest() {
    setFieldError(null);
    setFormError(null);

    if (!description.trim()) {
      setFieldError('Contanos qué necesitás cotizar.');
      return;
    }

    const quantity = Number(cantidad);
    if (!Number.isInteger(quantity) || quantity <= 0) {
      setFieldError('La cantidad debe ser un número mayor que cero.');
      return;
    }

    setSubmitting(true);
    try {
      const quote = await requestQuote({ description: description.trim(), cantidad: quantity });
      setRequestOpen(false);
      setOrigin(null);
      setRequestOk(
        `Solicitud #${quote.id} enviada. El equipo la cotiza y te la deja disponible acá.`
      );
      list.reload();
    } catch (err) {
      setFormError(
        err instanceof ApiError
          ? err.message
          : err instanceof Error
            ? err.message
            : 'No se pudo enviar la solicitud.'
      );
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <>
      <div className="d-flex flex-wrap justify-content-between align-items-center mb-4 gap-2">
        <div>
          <h1 className="h4 mb-1">Mis presupuestos</h1>
          <p className="text-muted mb-0 small">
            {list.totalItems} presupuesto{list.totalItems === 1 ? '' : 's'} · los totales los
            calcula el backend
          </p>
        </div>
        <AppButton
          onClick={openRequest}
          icon={<i className="bi bi-file-earmark-plus me-1" aria-hidden="true" />}
        >
          Solicitar presupuesto
        </AppButton>
      </div>

      {requestOk ? (
        <AppAlert
          variant="success"
          title="Solicitud enviada"
          onClose={() => setRequestOk(null)}
        >
          {requestOk}
        </AppAlert>
      ) : null}

      <PanelCard
        title="Listado"
        actions={
          <div className="d-flex flex-wrap gap-2 align-items-center">
            <div className="input-group input-group-sm" style={{ width: '15rem' }}>
              <span className="input-group-text bg-white">
                <i className="bi bi-search" aria-hidden="true" />
              </span>
              <input
                type="search"
                className="form-control"
                placeholder="Buscar..."
                value={list.search}
                onChange={(event) => list.setSearch(event.target.value)}
                aria-label="Buscar presupuestos"
              />
            </div>
            <select
              className="form-select form-select-sm"
              style={{ width: '10rem' }}
              value={statusFilter === '' ? '' : String(statusFilter)}
              aria-label="Filtrar por estado"
              onChange={(event) =>
                setStatusFilter(
                  event.target.value === '' ? '' : (Number(event.target.value) as EstadoPresupuesto)
                )
              }
            >
              <option value="">Todos</option>
              {ESTADOS.map((value) => (
                <option key={value} value={value}>
                  {ESTADO_PRESUPUESTO_LABELS[value]}
                </option>
              ))}
            </select>
          </div>
        }
      >
        {list.loading ? (
          <LoadingSpinner label="Cargando presupuestos..." />
        ) : list.error ? (
          <div className="p-3">
            <AppAlert variant="danger" title="Error al cargar">
              {list.error}
            </AppAlert>
          </div>
        ) : list.items.length === 0 ? (
          <EmptyState
            icon="bi-file-earmark-text"
            title="Sin presupuestos"
            description={
              list.search || statusFilter !== ''
                ? 'Ningún presupuesto coincide con los filtros.'
                : 'Solicitá tu primer presupuesto describiendo el trabajo que necesitás.'
            }
            action={
              !list.search && statusFilter === '' ? (
                <AppButton onClick={openRequest}>Solicitar presupuesto</AppButton>
              ) : null
            }
          />
        ) : (
          <>
            <DataTable
              columns={[
                {
                  header: '#',
                  render: (row: QuoteListItem) => (
                    <span className="font-monospace small">#{row.id}</span>
                  ),
                  className: 'text-center',
                },
                {
                  header: 'Solicitado',
                  render: (row: QuoteListItem) => formatDate(row.creationDate),
                },
                {
                  header: 'Estado',
                  render: (row: QuoteListItem) => (
                    <span className={`badge ${ESTADO_PRESUPUESTO_BADGE[row.status]}`}>
                      {ESTADO_PRESUPUESTO_LABELS[row.status]}
                    </span>
                  ),
                  className: 'text-center',
                },
                {
                  header: 'Ítems',
                  render: (row: QuoteListItem) => row.itemsCount,
                  className: 'text-center',
                },
                {
                  header: 'Total',
                  render: (row: QuoteListItem) => (
                    <span className="font-monospace">{formatMoney(row.total)}</span>
                  ),
                  className: 'text-end',
                },
              ]}
              rows={list.items}
              rowKey={(row) => row.id}
              actions={(row) => (
                <Link
                  href={`/portal/presupuestos/${row.id}`}
                  className="btn btn-outline-secondary btn-sm"
                  title="Ver detalle"
                >
                  <i className="bi bi-eye" aria-hidden="true" />
                </Link>
              )}
            />
            <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 border-top p-3">
              <span className="small text-muted">
                Página {list.page} de {Math.max(list.totalPages, 1)} · {list.totalItems} resultados
              </span>
              <Pagination
                page={list.page}
                totalPages={list.totalPages}
                onPageChange={list.setPage}
              />
            </div>
          </>
        )}
      </PanelCard>

      <Modal
        open={requestOpen}
        title="Solicitar presupuesto"
        onClose={() => setRequestOpen(false)}
        footer={
          <>
            <AppButton
              variant="secondary"
              onClick={() => setRequestOpen(false)}
              disabled={submitting}
            >
              Cancelar
            </AppButton>
            <AppButton onClick={() => void submitRequest()} loading={submitting}>
              Enviar solicitud
            </AppButton>
          </>
        }
      >
        {formError ? <AppAlert variant="danger">{formError}</AppAlert> : null}
        {origin ? (
          <div className="border rounded-3 p-3 mb-3 d-flex gap-3 align-items-center">
            <StorageImage
              src={
                origin.kind === 'product'
                  ? origin.product.imagenes[0]?.url
                  : origin.work.imagenes[0]?.url
              }
              alt={origin.kind === 'product' ? origin.product.nombre : origin.work.nombre}
              className="rounded object-fit-cover"
              style={{ width: '4.5rem', height: '4.5rem' }}
              fallback={
                <div
                  className="d-flex align-items-center justify-content-center bg-light text-muted rounded"
                  style={{ width: '4.5rem', height: '4.5rem' }}
                >
                  <i className="bi bi-image" aria-hidden="true" />
                </div>
              }
            />
            {origin.kind === 'product' ? (
              <div>
                <div className="fw-semibold">{origin.product.nombre}</div>
                <div className="small text-muted">
                  {[origin.product.categoria, origin.product.material, origin.product.dimensiones]
                    .filter(Boolean)
                    .join(' · ')}
                </div>
                <div className="small text-muted">
                  Producto del catálogo #{origin.product.id}
                </div>
                <div className="small text-muted">
                  Precio de referencia: {formatMoney(origin.product.precio)}
                </div>
              </div>
            ) : (
              <div>
                <div className="fw-semibold">{origin.work.nombre}</div>
                <div className="small text-muted">
                  {[origin.work.tipoMueble, origin.work.categoria, origin.work.medidas]
                    .filter(Boolean)
                    .join(' · ')}
                </div>
                <div className="small text-muted">
                  Trabajo realizado del showroom #{origin.work.id}
                </div>
                <div className="small text-muted">Sin precio: se cotiza a medida.</div>
              </div>
            )}
          </div>
        ) : null}
        <p className="small text-muted">
          Contanos qué necesitás: el equipo cotiza el trabajo y te lo deja disponible acá. No hace
          falta que cargues precios.
        </p>
        <form
          onSubmit={(event) => {
            event.preventDefault();
            void submitRequest();
          }}
        >
          <AppTextarea
            label="¿Qué necesitás cotizar?"
            name="description"
            rows={4}
            maxLength={500}
            required
            placeholder="Ej.: ropero a medida 2x2,10 m, melamina blanca con cajones"
            hint="Máximo 500 caracteres. Podés editar la descripción."
            value={description}
            error={fieldError && !description.trim() ? fieldError : null}
            onChange={(event) => setDescription(event.target.value)}
          />
          <AppInput
            label="Cantidad"
            name="cantidad"
            type="number"
            min={1}
            required
            value={cantidad}
            error={fieldError && description.trim() ? fieldError : null}
            onChange={(event) => setCantidad(event.target.value)}
          />
          <button type="submit" className="d-none" aria-hidden="true" />
        </form>
      </Modal>
    </>
  );
}
