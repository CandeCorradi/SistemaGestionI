"use client";

/**
 * Catálogo público (functional-spec §9, roadmap §13.4): listado paginado
 * de productos activos con búsqueda, filtro por tipo e imagen de portada
 * desde el storage (BR-100). No expone datos internos de costo ni de
 * stock numérico (BR-004).
 */

import Link from "next/link";
import { useCallback, useState } from "react";
import { listCatalogo } from "@/services/catalogo";
import { usePagedList, type PagedQuery } from "@/hooks/usePagedList";
import { formatMoney } from "@/lib/format";
import { TIPO_PRODUCTO_LABELS, type CatalogoItem, type TipoProducto } from "@/types/api";
import { AppAlert } from "@/components/ui/app-alert";
import { EmptyState } from "@/components/ui/empty-state";
import { LoadingSpinner } from "@/components/ui/loading-spinner";
import { Pagination } from "@/components/ui/pagination";
import { StorageImage } from "@/components/ui/storage-image";
import { PublicPageHeader } from "@/components/layout/public-page-header";

export default function CatalogoPage() {
  const [tipo, setTipo] = useState<TipoProducto | undefined>(undefined);

  const fetcher = useCallback(
    (query: PagedQuery, signal?: AbortSignal) =>
      listCatalogo(
        {
          page: query.page,
          pageSize: query.pageSize,
          search: query.search,
          tipo,
        },
        signal
      ),
    [tipo]
  );

  const list = usePagedList<CatalogoItem>({
    fetcher,
    fetcherKey: String(tipo ?? ""),
  });

  return (
    <>
      <PublicPageHeader
        title="Catálogo"
        subtitle="Piezas de autor, muebles a medida y materiales elegidos para durar. Descubrí el catálogo de la carpintería."
      />

      <section aria-label="Productos del catálogo">
        <div className="catalog-toolbar">
          <span className="catalog-count">
            {list.totalItems} resultado{list.totalItems === 1 ? "" : "s"}
          </span>

          <div className="catalog-filters">
            <div className="input-group input-group-sm filter-search">
              <span className="input-group-text">
                <i className="bi bi-search" aria-hidden="true" />
              </span>
              <input
                type="search"
                className="form-control"
                placeholder="Buscar por nombre, descripción..."
                value={list.search}
                onChange={(event) => list.setSearch(event.target.value)}
                aria-label="Buscar productos"
              />
            </div>
            <select
              className="form-select form-select-sm filter-select"
              value={tipo === undefined ? "" : String(tipo)}
              onChange={(event) =>
                setTipo(
                  event.target.value === ""
                    ? undefined
                    : (Number(event.target.value) as TipoProducto)
                )
              }
              aria-label="Filtrar por tipo"
            >
              <option value="">Todos los tipos</option>
              {(Object.keys(TIPO_PRODUCTO_LABELS) as unknown as TipoProducto[]).map(
                (value) => (
                  <option key={value} value={value}>
                    {TIPO_PRODUCTO_LABELS[value]}
                  </option>
                )
              )}
            </select>
          </div>
        </div>

        {list.loading ? (
          <LoadingSpinner label="Cargando catálogo..." />
        ) : list.error ? (
          <AppAlert variant="danger" title="Error al cargar">
            {list.error}
          </AppAlert>
        ) : list.items.length === 0 ? (
          <EmptyState
            icon="bi-grid"
            title="Sin resultados"
            description={
              list.search || tipo !== undefined
                ? "Ningún producto coincide con los filtros."
                : "Pronto vas a encontrar nuestros productos acá."
            }
          />
        ) : (
          <>
            <div className="catalog-grid">
              {list.items.map((item) => (
                <Link
                  href={`/catalogo/${item.id}`}
                  className="catalog-card"
                  key={item.id}
                >
                  <div className="catalog-card-media">
                    <StorageImage
                      src={item.imagenUrl}
                      alt={item.nombre}
                      className="h-100 w-100 object-fit-cover"
                      style={{ height: "100%" }}
                      fallback={
                        <div className="image-placeholder">
                          <i className="bi bi-image" aria-hidden="true" />
                          <span>Sin imagen</span>
                        </div>
                      }
                    />
                  </div>

                  <div className="catalog-card-body">
                    <span className="catalog-card-category">
                      {TIPO_PRODUCTO_LABELS[item.tipo]}
                      {item.categoria ? ` · ${item.categoria}` : ""}
                      {item.esPersonalizado ? " · A medida" : ""}
                    </span>
                    <h2 className="catalog-card-title">{item.nombre}</h2>
                    <div className="catalog-card-footer">
                      <span className="catalog-card-price">
                        {formatMoney(item.precio)}
                      </span>
                      <span
                        className={`availability${item.disponible ? "" : " is-off"}`}
                      >
                        {item.disponible ? "Disponible" : "A consultar"}
                      </span>
                    </div>
                  </div>
                </Link>
              ))}
            </div>

            <div className="results-bar">
              <span>
                Página {list.page} de {Math.max(list.totalPages, 1)} ·{" "}
                {list.totalItems} resultados
              </span>
              <Pagination
                page={list.page}
                totalPages={list.totalPages}
                onPageChange={list.setPage}
              />
            </div>
          </>
        )}
      </section>
    </>
  );
}
