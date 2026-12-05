"use client";

/**
 * Vidriera pública de trabajos realizados (AGENTS.md §23, roadmap §13):
 * listado paginado de obras publicadas con búsqueda, filtro por
 * categoría e imagen de portada desde el storage (BR-100). Sólo muestra
 * obras publicadas (BR-190) y nunca expone el nombre del cliente sin
 * consentimiento (BR-191).
 */

import Link from "next/link";
import { useCallback, useEffect, useState } from "react";
import { listShowroom } from "@/services/showroom";
import { usePagedList, type PagedQuery } from "@/hooks/usePagedList";
import { useCart } from "@/features/carrito/cart-provider";
import { useCartEntry } from "@/features/carrito/use-cart-entry";
import type { ShowroomItem } from "@/types/api";
import { AppAlert } from "@/components/ui/app-alert";
import { EmptyState } from "@/components/ui/empty-state";
import { LoadingSpinner } from "@/components/ui/loading-spinner";
import { Pagination } from "@/components/ui/pagination";
import { StorageImage } from "@/components/ui/storage-image";
import { PublicPageHeader } from "@/components/layout/public-page-header";

export default function ShowroomPage() {
  const [categoria, setCategoria] = useState("");
  const [addedId, setAddedId] = useState<number | null>(null);
  const { openCart } = useCart();
  const { add } = useCartEntry();

  // Al volver del login con ?cart=1 se reabre el carrito para completar la
  // compra sin que el visitante tenga que buscarlo de nuevo. El parámetro se
  // quita de la URL para que un refresco posterior no vuelva a abrirlo.
  useEffect(() => {
    const params = new URLSearchParams(window.location.search);
    if (params.get("cart") !== "1") {
      return;
    }
    openCart();
    params.delete("cart");
    const query = params.toString();
    window.history.replaceState(
      null,
      "",
      `${window.location.pathname}${query ? `?${query}` : ""}`
    );
  }, [openCart]);

  function handleAdd(item: ShowroomItem) {
    const result = add({
      id: item.id,
      nombre: item.nombre,
      categoria: item.categoria,
      tipoMueble: item.tipoMueble,
      imagenUrl: item.imagenUrl,
    });
    if (result !== "added") {
      return;
    }
    setAddedId(item.id);
    window.setTimeout(
      () => setAddedId((current) => (current === item.id ? null : current)),
      1500
    );
  }

  const fetcher = useCallback(
    (query: PagedQuery, signal?: AbortSignal) =>
      listShowroom(
        {
          page: query.page,
          pageSize: query.pageSize,
          search: query.search,
          category: categoria || undefined,
        },
        signal
      ),
    [categoria]
  );

  const list = usePagedList<ShowroomItem>({
    fetcher,
    fetcherKey: categoria,
  });

  return (
    <>
      <PublicPageHeader
        title="Trabajos realizados"
        subtitle="Proyectos reales, materiales nobles y detalles que hacen la diferencia. Un recorrido por nuestra vidriera."
      />

      <section aria-label="Trabajos realizados">
        <div className="catalog-toolbar">
          <span className="catalog-count">
            {list.totalItems} obra{list.totalItems === 1 ? "" : "s"}
          </span>

          <div className="catalog-filters">
            <div className="input-group input-group-sm filter-search">
              <span className="input-group-text">
                <i className="bi bi-search" aria-hidden="true" />
              </span>
              <input
                type="search"
                className="form-control"
                placeholder="Buscar por nombre, categoría..."
                value={list.search}
                onChange={(event) => list.setSearch(event.target.value)}
                aria-label="Buscar trabajos"
              />
            </div>
            <input
              type="search"
              className="form-control form-control-sm filter-select"
              placeholder="Categoría"
              value={categoria}
              onChange={(event) => setCategoria(event.target.value)}
              aria-label="Filtrar por categoría"
            />
          </div>
        </div>

        {list.loading ? (
          <LoadingSpinner label="Cargando trabajos..." />
        ) : list.error ? (
          <AppAlert variant="danger" title="Error al cargar">
            {list.error}
          </AppAlert>
        ) : list.items.length === 0 ? (
          <EmptyState
            icon="bi-hammer"
            title="Sin resultados"
            description={
              list.search || categoria
                ? "Ninguna obra coincide con los filtros."
                : "Pronto vas a encontrar nuestros trabajos acá."
            }
          />
        ) : (
          <>
            <div className="catalog-grid">
              {list.items.map((item) => (
                <article className="showroom-card" key={item.id}>
                  <Link
                    href={`/showroom/${item.id}`}
                    className="showroom-card-media d-block"
                    aria-label={item.nombre}
                  >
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
                    {item.destacado ? (
                      <span className="featured-flag">
                        <i className="bi bi-star-fill" aria-hidden="true" />
                        Destacado
                      </span>
                    ) : null}
                  </Link>

                  <div className="showroom-card-body">
                    <Link
                      href={`/showroom/${item.id}`}
                      className="text-decoration-none"
                    >
                      <h2 className="showroom-card-title">{item.nombre}</h2>
                      <div className="showroom-card-meta">
                        {item.tipoMueble ?? "Trabajo a medida"}
                        {item.categoria && item.categoria !== item.tipoMueble
                          ? ` · ${item.categoria}`
                          : ""}
                      </div>
                      <div className="showroom-card-meta d-flex align-items-center gap-1">
                        {item.fecha ? (
                          <>
                            <i className="bi bi-calendar3" aria-hidden="true" />
                            {item.fecha}
                          </>
                        ) : null}
                        {item.clienteNombre ? ` · ${item.clienteNombre}` : null}
                      </div>
                    </Link>

                    <div className="showroom-card-footer">
                      <button
                        type="button"
                        className={`btn btn-sm ${
                          addedId === item.id
                            ? "btn-success"
                            : "btn-outline-primary"
                        }`}
                        onClick={() => handleAdd(item)}
                        title="Agregar al carrito"
                      >
                        <i
                          className={`bi ${
                            addedId === item.id ? "bi-check-lg" : "bi-cart-plus"
                          } me-1`}
                          aria-hidden="true"
                        />
                        {addedId === item.id ? "Agregado" : "Agregar al carrito"}
                      </button>
                    </div>
                  </div>
                </article>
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
