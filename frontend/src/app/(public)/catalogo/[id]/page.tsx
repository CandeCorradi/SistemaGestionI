"use client";

/**
 * Detalle del catálogo público (functional-spec §9): ficha del producto
 * con galería de imágenes desde el storage (BR-100), especificaciones y
 * disponibilidad. Los productos inactivos responden 404 en la API y aquí
 * se muestran como inexistentes.
 */

import { useEffect, useState } from "react";
import Link from "next/link";
import { useParams } from "next/navigation";
import { ApiError } from "@/services/api-client";
import { getCatalogo } from "@/services/catalogo";
import { formatMoney } from "@/lib/format";
import { TIPO_PRODUCTO_LABELS, type CatalogoProducto } from "@/types/api";
import { AppAlert } from "@/components/ui/app-alert";
import { LoadingSpinner } from "@/components/ui/loading-spinner";
import { StorageImage } from "@/components/ui/storage-image";
import { ImageLightbox } from "@/components/ui/image-lightbox";

export default function CatalogoDetailPage() {
  const params = useParams<{ id: string }>();
  const id = Number(params.id);

  const [producto, setProducto] = useState<CatalogoProducto | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [mainIndex, setMainIndex] = useState(0);
  const [lightboxIndex, setLightboxIndex] = useState<number | null>(null);

  const validId = Number.isInteger(id) && id > 0;

  // Cambio de producto en la misma ruta: recorrer la galería al inicio
  // y no mostrar la ficha anterior mientras carga la nueva.
  const [prevId, setPrevId] = useState(id);
  if (prevId !== id) {
    setPrevId(id);
    setMainIndex(0);
    setLightboxIndex(null);
    setProducto(null);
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
        const result = await getCatalogo(id, controller.signal);
        if (!cancelled) {
          setProducto(result);
          setError(null);
        }
      } catch (err) {
        if (!cancelled && (err as { name?: string }).name !== "AbortError") {
          setError(
            err instanceof ApiError && err.isNotFound
              ? "Este producto no existe o no está disponible."
              : err instanceof Error
                ? err.message
                : "No se pudo cargar el producto."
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
      <AppAlert variant="danger" title="Producto inexistente">
        El identificador del producto no es válido.{" "}
        <Link href="/catalogo">Volver al catálogo</Link>.
      </AppAlert>
    );
  }

  if (error) {
    return (
      <AppAlert variant="danger" title="No se pudo cargar">
        {error}
        <div className="mt-2">
          <Link href="/catalogo">Volver al catálogo</Link>
        </div>
      </AppAlert>
    );
  }

  if (!producto) {
    return <LoadingSpinner label="Cargando producto..." />;
  }

  const imagenes = producto.imagenes;
  const imagenPrincipal =
    imagenes.length > 0 ? imagenes[Math.min(mainIndex, imagenes.length - 1)] : null;

  return (
    <>
      <nav aria-label="breadcrumb" className="pt-4 mb-3">
        <ol className="breadcrumb small mb-0">
          <li className="breadcrumb-item">
            <Link href="/catalogo">Catálogo</Link>
          </li>
          <li className="breadcrumb-item active" aria-current="page">
            {producto.nombre}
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
                      ? `${producto.nombre} · imagen ${imagenPrincipal.orden + 1}`
                      : producto.nombre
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
            <span className="detail-kicker">
              {producto.esPersonalizado ? "Pieza a medida" : "Catálogo"}
            </span>
            <h1 className="detail-title">{producto.nombre}</h1>

            <div className="detail-tags">
              <span className="detail-tag">{TIPO_PRODUCTO_LABELS[producto.tipo]}</span>
              {producto.categoria ? (
                <span className="detail-tag">{producto.categoria}</span>
              ) : null}
              {producto.esPersonalizado ? (
                <span className="detail-tag">A medida</span>
              ) : null}
            </div>

            <span className="price-reference-label">Precio de referencia</span>
            <p className="detail-price">{formatMoney(producto.precio)}</p>

            <span
              className={`availability${producto.disponible ? "" : " is-off"}`}
            >
              {producto.disponible ? "Disponible" : "A consultar"}
            </span>

            {producto.descripcion ? (
              <p className="detail-description mt-3">{producto.descripcion}</p>
            ) : null}

            <dl className="spec-list">
              {producto.material ? (
                <div className="spec-row">
                  <dt>Material</dt>
                  <dd>{producto.material}</dd>
                </div>
              ) : null}
              {producto.acabado ? (
                <div className="spec-row">
                  <dt>Acabado</dt>
                  <dd>{producto.acabado}</dd>
                </div>
              ) : null}
              {producto.color ? (
                <div className="spec-row">
                  <dt>Color</dt>
                  <dd>{producto.color}</dd>
                </div>
              ) : null}
              {producto.dimensiones ? (
                <div className="spec-row">
                  <dt>Medidas</dt>
                  <dd>{producto.dimensiones}</dd>
                </div>
              ) : null}
            </dl>

            <div className="detail-actions">
              <Link
                href={`/portal/presupuestos?solicitar=1&productoId=${producto.id}`}
                className="btn btn-primary"
              >
                <i className="bi bi-file-earmark-text me-1" aria-hidden="true" />
                Cotizar este mueble
              </Link>
              <Link href="/showroom" className="btn btn-outline-secondary">
                Ver trabajos
              </Link>
            </div>

            <div className="detail-note">
              El precio publicado es orientativo. Cotizamos según medidas,
              materiales y terminación.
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
            alt: `${producto.nombre} · imagen ${imagen.orden + 1}`,
          }))}
          initialIndex={lightboxIndex}
          onClose={() => setLightboxIndex(null)}
        />
      ) : null}
    </>
  );
}
