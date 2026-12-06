"use client";

/**
 * Detalle de la vidriera pública (AGENTS.md §23): ficha de la obra con
 * galería desde el storage (BR-100), materiales y medidas. Sólo las
 * obras publicadas responden 200 (BR-190); el nombre del cliente se
 * muestra sólo si la obra lo publica (BR-191).
 */

import { useEffect, useState } from "react";
import Link from "next/link";
import { useParams } from "next/navigation";
import { ApiError } from "@/services/api-client";
import { getShowroom } from "@/services/showroom";
import { useCartEntry } from "@/features/carrito/use-cart-entry";
import type { ShowroomTrabajo } from "@/types/api";
import { AppAlert } from "@/components/ui/app-alert";
import { LoadingSpinner } from "@/components/ui/loading-spinner";
import { StorageImage } from "@/components/ui/storage-image";
import { ImageLightbox } from "@/components/ui/image-lightbox";

export default function ShowroomDetailPage() {
  const params = useParams<{ id: string }>();
  const id = Number(params.id);

  const [trabajo, setTrabajo] = useState<ShowroomTrabajo | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [mainIndex, setMainIndex] = useState(0);
  const [lightboxIndex, setLightboxIndex] = useState<number | null>(null);
  const { add } = useCartEntry();

  const validId = Number.isInteger(id) && id > 0;

  // Cambio de obra en la misma ruta: recorrer la galería al inicio
  // y no mostrar la ficha anterior mientras carga la nueva.
  const [prevId, setPrevId] = useState(id);
  if (prevId !== id) {
    setPrevId(id);
    setMainIndex(0);
    setLightboxIndex(null);
    setTrabajo(null);
    setError(null);
  }

  useEffect(() => {
    if (!validId) {
      return;
    }
    let cancelled = false;
    const controller = new AbortController();

    const load = async () => {
      try {
        const result = await getShowroom(id, controller.signal);
        if (!cancelled) {
          setTrabajo(result);
          setError(null);
        }
      } catch (err) {
        if (!cancelled && (err as { name?: string }).name !== "AbortError") {
          setError(
            err instanceof ApiError && err.isNotFound
              ? "Esta obra no existe o no está publicada."
              : err instanceof Error
                ? err.message
                : "No se pudo cargar la obra."
          );
        }
      }
    };

    void load();
    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [id, validId]);

  if (!validId) {
    return (
      <AppAlert variant="danger" title="Obra inexistente">
        El identificador de la obra no es válido.{" "}
        <Link href="/showroom">Volver a la vidriera</Link>.
      </AppAlert>
    );
  }

  if (error) {
    return (
      <AppAlert variant="danger" title="No se pudo cargar">
        {error}
        <div className="mt-2">
          <Link href="/showroom">Volver a la vidriera</Link>
        </div>
      </AppAlert>
    );
  }

  if (!trabajo) {
    return <LoadingSpinner label="Cargando obra..." />;
  }

  const imagenes = trabajo.imagenes;
  const imagenPrincipal =
    imagenes.length > 0 ? imagenes[Math.min(mainIndex, imagenes.length - 1)] : null;

  function handleAdd(openAfter: boolean) {
    if (!trabajo) {
      return;
    }
    add(
      {
        id: trabajo.id,
        nombre: trabajo.nombre,
        categoria: trabajo.categoria,
        tipoMueble: trabajo.tipoMueble,
        imagenUrl: trabajo.imagenes[0]?.url ?? null,
      },
      { openAfter }
    );
  }

  return (
    <>
      <nav aria-label="breadcrumb" className="pt-4 mb-3">
        <ol className="breadcrumb small mb-0">
          <li className="breadcrumb-item">
            <Link href="/showroom">Trabajos realizados</Link>
          </li>
          <li className="breadcrumb-item active" aria-current="page">
            {trabajo.nombre}
          </li>
        </ol>
      </nav>

      <div className="row g-4 g-lg-5 pb-2">
        <div className="col-lg-7">
          <div className="detail-gallery">
            <div className="detail-main-image">
              <button
                type="button"
                className="image-zoom-trigger"
                title={imagenPrincipal ? "Ampliar imagen" : "Sin imágenes"}
                aria-label={imagenPrincipal ? "Ampliar imagen" : "Sin imágenes"}
                disabled={!imagenPrincipal}
                onClick={() => setLightboxIndex(mainIndex)}
              >
                <StorageImage
                  src={imagenPrincipal?.url}
                  alt={
                    imagenPrincipal
                      ? `${trabajo.nombre} · imagen ${imagenPrincipal.orden + 1}`
                      : trabajo.nombre
                  }
                  className="h-100 w-100 object-fit-cover"
                  style={{ height: "100%" }}
                  loading="eager"
                  fallback={
                    <div className="image-placeholder">
                      <i className="bi bi-image" aria-hidden="true" />
                      <span>Sin imágenes</span>
                    </div>
                  }
                />
                {imagenPrincipal ? (
                  <span className="image-zoom-trigger__hint">
                    <i className="bi bi-arrows-fullscreen" aria-hidden="true" />
                    Ampliar
                  </span>
                ) : null}
              </button>
            </div>
          </div>

          {imagenes.length > 1 ? (
            <div className="detail-thumbs">
              {imagenes.map((imagen, index) => (
                <button
                  key={imagen.id}
                  type="button"
                  className={`detail-thumb${index === mainIndex ? " active" : ""}`}
                  title={`Imagen ${index + 1}`}
                  aria-label={`Ver imagen ${index + 1}`}
                  onClick={() => setMainIndex(index)}
                >
                  <StorageImage
                    src={imagen.url}
                    alt={`Miniatura ${index + 1}`}
                    className="h-100 w-100 object-fit-cover"
                    style={{ height: "100%" }}
                    fallback={
                      <div className="image-placeholder">
                        <i className="bi bi-image" aria-hidden="true" />
                      </div>
                    }
                  />
                </button>
              ))}
            </div>
          ) : null}
        </div>

        <div className="col-lg-5">
          <div className="detail-summary">
            <span className="detail-kicker">Trabajo realizado</span>
            <h1 className="detail-title">{trabajo.nombre}</h1>

            <div className="detail-tags">
              {trabajo.tipoMueble ? (
                <span className="detail-tag">{trabajo.tipoMueble}</span>
              ) : null}
              {trabajo.categoria && trabajo.categoria !== trabajo.tipoMueble ? (
                <span className="detail-tag">{trabajo.categoria}</span>
              ) : null}
              {trabajo.destacado ? (
                <span className="featured-flag">
                  <i className="bi bi-star-fill" aria-hidden="true" />
                  Destacado
                </span>
              ) : null}
            </div>

            {trabajo.descripcion ? (
              <p className="detail-description">{trabajo.descripcion}</p>
            ) : null}

            <dl className="spec-list">
              {trabajo.fecha ? (
                <div className="spec-row">
                  <dt>Fecha</dt>
                  <dd>{trabajo.fecha}</dd>
                </div>
              ) : null}
              {trabajo.medidas ? (
                <div className="spec-row">
                  <dt>Medidas</dt>
                  <dd>{trabajo.medidas}</dd>
                </div>
              ) : null}
              {trabajo.melamina ? (
                <div className="spec-row">
                  <dt>Melamina</dt>
                  <dd>{trabajo.melamina}</dd>
                </div>
              ) : null}
              {trabajo.accesorios ? (
                <div className="spec-row">
                  <dt>Accesorios</dt>
                  <dd>{trabajo.accesorios}</dd>
                </div>
              ) : null}
            </dl>

            {trabajo.tags.length > 0 ? (
              <div className="detail-tags mt-3">
                {trabajo.tags.map((tag) => (
                  <span key={tag} className="detail-tag">
                    {tag}
                  </span>
                ))}
              </div>
            ) : null}

            <div className="detail-actions">
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => handleAdd(true)}
              >
                <i className="bi bi-bag-check me-1" aria-hidden="true" />
                Comprar ahora
              </button>
              <button
                type="button"
                className="btn btn-outline-primary"
                onClick={() => handleAdd(false)}
              >
                <i className="bi bi-cart-plus me-1" aria-hidden="true" />
                Agregar al carrito
              </button>
            </div>

            <div className="detail-note">
              ¿Te gusta este trabajo? Mirá el catálogo o solicitá un presupuesto
              desde tu cuenta.
            </div>
          </div>
        </div>
      </div>

      {lightboxIndex !== null ? (
        <ImageLightbox
          open
          images={imagenes.map((imagen) => ({
            id: imagen.id,
            url: imagen.url,
            alt: `${trabajo.nombre} · imagen ${imagen.orden + 1}`,
          }))}
          initialIndex={lightboxIndex}
          onClose={() => setLightboxIndex(null)}
        />
      ) : null}
    </>
  );
}
