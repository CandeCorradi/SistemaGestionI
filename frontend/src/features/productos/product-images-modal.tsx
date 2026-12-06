'use client';

/**
 * Galería de imágenes de un producto (api-spec §13, AGENTS.md §24):
 * vista previa, subida múltiple al storage (JPG/PNG/WEBP/GIF validados en
 * backend, ≤ 5 MB) con optimización automática en cliente a ≤ 900 KB
 * (AGENTS.md §63), reordenamiento, portada, reemplazo y baja con
 * confirmación. `Orden = 0` es siempre la portada. Los binarios viven en
 * Supabase Storage; la API sólo guarda la referencia (BR-100/BR-101).
 */

import { useEffect, useState, type ChangeEvent } from 'react';
import { ApiError } from '@/services/api-client';
import {
  eliminarImagen,
  listImagenes,
  marcarPortada,
  reemplazarImagen,
  reordenarImagenes,
  subirImagen,
} from '@/services/productos';
import type { ProductoImagen, ProductoList } from '@/types/api';
import { compressImageForUpload } from '@/lib/image-compress';
import { Modal } from '@/components/ui/modal';
import { AppAlert } from '@/components/ui/app-alert';
import { AppButton } from '@/components/ui/app-button';
import { ConfirmDialog } from '@/components/ui/confirm-dialog';
import { LoadingSpinner } from '@/components/ui/loading-spinner';
import { StorageImage } from '@/components/ui/storage-image';
import { ImageLightbox } from '@/components/ui/image-lightbox';

interface ProductImagesModalProps {
  open: boolean;
  producto: ProductoList;
  /** Oculta la edición cuando el usuario sólo tiene PRODUCTOS_VIEW. */
  canUpload: boolean;
  onClose: () => void;
  /** Notifica cambios para recargar el listado (portada del catálogo). */
  onChanged?: () => void;
}

const ALLOWED_TYPES = ['image/jpeg', 'image/png', 'image/webp', 'image/gif'];
const MAX_BYTES = 5 * 1024 * 1024;

function sortByOrder(imagenes: ProductoImagen[]): ProductoImagen[] {
  return [...imagenes].sort((a, b) => a.orden - b.orden || a.id - b.id);
}

function validateFile(file: File): string | null {
  if (!ALLOWED_TYPES.includes(file.type)) {
    return 'Formato no permitido. Usá JPG, PNG, WEBP o GIF.';
  }
  if (file.size > MAX_BYTES) {
    return 'La imagen no puede superar 5 MB.';
  }
  return null;
}

export function ProductImagesModal({
  open,
  producto,
  canUpload,
  onClose,
  onChanged,
}: ProductImagesModalProps) {
  const [imagenes, setImagenes] = useState<ProductoImagen[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [uploading, setUploading] = useState(false);
  const [uploadError, setUploadError] = useState<string | null>(null);
  const [confirmTarget, setConfirmTarget] = useState<ProductoImagen | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [mutating, setMutating] = useState(false);
  const [lightboxIndex, setLightboxIndex] = useState<number | null>(null);

  const busy = uploading || deleting || mutating;

  function handleClose() {
    setLightboxIndex(null);
    onClose();
  }

  useEffect(() => {
    if (!open) {
      return;
    }
    let cancelled = false;
    const controller = new AbortController();

    const load = async () => {
      try {
        const result = await listImagenes(producto.id, controller.signal);
        if (!cancelled) {
          setImagenes(sortByOrder(result));
          setError(null);
        }
      } catch (err) {
        if (!cancelled && (err as { name?: string }).name !== 'AbortError') {
          setError(
            err instanceof ApiError && err.isNotFound
              ? 'El producto ya no existe.'
              : err instanceof Error
                ? err.message
                : 'No se pudieron cargar las imágenes.'
          );
        }
      } finally {
        if (!cancelled) {
          setLoading(false);
        }
      }
    };

    void load();
    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [open, producto.id]);

  async function handleUpload(event: ChangeEvent<HTMLInputElement>) {
    const files = Array.from(event.target.files ?? []);
    event.target.value = '';
    if (files.length === 0) {
      return;
    }

    const invalid = files.map(validateFile).find((message) => message !== null);
    if (invalid) {
      setUploadError(invalid);
      return;
    }

    setUploadError(null);
    setUploading(true);
    const creadas: ProductoImagen[] = [];
    try {
      // Secuencial a propósito: cada archivo se optimiza antes de subirse
      // y el servidor asigna el orden max+1 en el mismo orden de subida.
      for (const file of files) {
        const optimizada = await compressImageForUpload(file);
        creadas.push(await subirImagen(producto.id, optimizada));
      }
      setImagenes((prev) => sortByOrder([...prev, ...creadas]));
      onChanged?.();
    } catch (err) {
      if (creadas.length > 0) {
        setImagenes((prev) => sortByOrder([...prev, ...creadas]));
        onChanged?.();
      }
      setUploadError(
        err instanceof ApiError && err.status === 503
          ? 'El almacenamiento de imágenes no está disponible.'
          : err instanceof Error
            ? err.message
            : 'No se pudo subir la imagen.'
      );
    } finally {
      setUploading(false);
    }
  }

  async function confirmDelete() {
    if (!confirmTarget) {
      return;
    }
    setDeleting(true);
    try {
      await eliminarImagen(producto.id, confirmTarget.id);
      setImagenes((prev) => prev.filter((img) => img.id !== confirmTarget.id));
      setConfirmTarget(null);
      onChanged?.();
    } catch (err) {
      setUploadError(
        err instanceof Error ? err.message : 'No se pudo eliminar la imagen.'
      );
      setConfirmTarget(null);
    } finally {
      setDeleting(false);
    }
  }

  async function persistOrder(next: ProductoImagen[]) {
    setMutating(true);
    setUploadError(null);
    try {
      const updated = await reordenarImagenes(
        producto.id,
        next.map((imagen) => imagen.id)
      );
      setImagenes(updated);
      onChanged?.();
    } catch (err) {
      setUploadError(
        err instanceof Error ? err.message : 'No se pudo reordenar la galería.'
      );
    } finally {
      setMutating(false);
    }
  }

  async function move(index: number, delta: number) {
    const target = index + delta;
    if (target < 0 || target >= imagenes.length) {
      return;
    }
    const next = [...imagenes];
    [next[index], next[target]] = [next[target], next[index]];
    await persistOrder(next);
  }

  async function setCover(imagen: ProductoImagen) {
    if (imagen.orden === 0) {
      return;
    }
    setMutating(true);
    setUploadError(null);
    try {
      const updated = await marcarPortada(producto.id, imagen.id);
      setImagenes(updated);
      onChanged?.();
    } catch (err) {
      setUploadError(
        err instanceof Error ? err.message : 'No se pudo marcar la portada.'
      );
    } finally {
      setMutating(false);
    }
  }

  async function handleReplace(
    imagen: ProductoImagen,
    event: ChangeEvent<HTMLInputElement>
  ) {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file) {
      return;
    }

    const invalid = validateFile(file);
    if (invalid) {
      setUploadError(invalid);
      return;
    }

    setMutating(true);
    setUploadError(null);
    try {
      const optimizada = await compressImageForUpload(file);
      const updated = await reemplazarImagen(producto.id, imagen.id, optimizada);
      setImagenes((prev) =>
        sortByOrder(prev.map((item) => (item.id === updated.id ? updated : item)))
      );
      onChanged?.();
    } catch (err) {
      setUploadError(
        err instanceof ApiError && err.status === 503
          ? 'El almacenamiento de imágenes no está disponible.'
          : err instanceof Error
            ? err.message
            : 'No se pudo reemplazar la imagen.'
      );
    } finally {
      setMutating(false);
    }
  }

  return (
    <>
      <Modal
        open={open}
        title={`Imágenes · ${producto.nombre}`}
        onClose={handleClose}
        closeOnEscape={lightboxIndex === null}
        size="modal-lg"
        footer={
          <AppButton variant="secondary" onClick={handleClose} disabled={busy}>
            Cerrar
          </AppButton>
        }
      >
        {uploadError ? (
          <AppAlert variant="danger" onClose={() => setUploadError(null)}>
            {uploadError}
          </AppAlert>
        ) : null}

        {canUpload ? (
          <div className="mb-3">
            <label className="form-label small text-muted mb-1" htmlFor="product-image-input">
              Agregar imágenes (JPG, PNG, WEBP o GIF · hasta 5 MB cada una · se optimizan a ≤ 900 KB)
            </label>
            <input
              id="product-image-input"
              className="form-control"
              type="file"
              multiple
              accept={ALLOWED_TYPES.join(',')}
              disabled={busy || loading}
              onChange={(event) => void handleUpload(event)}
            />
          </div>
        ) : null}

        {loading ? (
          <LoadingSpinner label="Cargando imágenes..." />
        ) : error ? (
          <AppAlert variant="danger" title="Error al cargar">
            {error}
          </AppAlert>
        ) : imagenes.length === 0 ? (
          <div className="text-center text-muted py-4">
            <i className="bi bi-image fs-2 d-block mb-2" aria-hidden="true" />
            <p className="mb-0">Este producto todavía no tiene imágenes.</p>
          </div>
        ) : (
          <div className="row g-3">
            {imagenes.map((imagen, index) => (
              <div className="col-6 col-md-4" key={imagen.id}>
                <div className="card h-100 border">
                  <button
                    type="button"
                    className="image-zoom-trigger image-zoom-trigger--card"
                    title="Ampliar imagen"
                    aria-label={`Ampliar imagen ${index + 1}`}
                    onClick={() => setLightboxIndex(index)}
                  >
                    <StorageImage
                      src={imagen.url}
                      alt={`${producto.nombre} · imagen ${index + 1}`}
                      className="card-img-top object-fit-cover"
                      style={{ height: '10rem' }}
                      fallback={
                        <div
                          className="d-flex align-items-center justify-content-center bg-light text-muted"
                          style={{ height: '10rem' }}
                        >
                          <i className="bi bi-image fs-2" aria-hidden="true" />
                        </div>
                      }
                    />
                    <span className="image-zoom-trigger__hint">
                      <i className="bi bi-arrows-fullscreen" aria-hidden="true" />
                      Ampliar
                    </span>
                  </button>
                  <div className="card-body p-2">
                    <div className="d-flex justify-content-between align-items-center mb-2">
                      <span className="small text-muted">#{index + 1}</span>
                      {imagen.orden === 0 ? (
                        <span className="badge text-bg-success">
                          <i className="bi bi-star-fill me-1" aria-hidden="true" />
                          Portada
                        </span>
                      ) : null}
                    </div>
                    {canUpload ? (
                      <div className="d-flex flex-wrap gap-1">
                        <button
                          type="button"
                          className="btn btn-sm btn-outline-secondary"
                          title="Mover arriba"
                          aria-label="Mover arriba"
                          disabled={busy || index === 0}
                          onClick={() => void move(index, -1)}
                        >
                          <i className="bi bi-arrow-up" aria-hidden="true" />
                        </button>
                        <button
                          type="button"
                          className="btn btn-sm btn-outline-secondary"
                          title="Mover abajo"
                          aria-label="Mover abajo"
                          disabled={busy || index === imagenes.length - 1}
                          onClick={() => void move(index, 1)}
                        >
                          <i className="bi bi-arrow-down" aria-hidden="true" />
                        </button>
                        <button
                          type="button"
                          className="btn btn-sm btn-outline-success"
                          title="Marcar como portada"
                          aria-label="Marcar como portada"
                          disabled={busy || imagen.orden === 0}
                          onClick={() => void setCover(imagen)}
                        >
                          <i className="bi bi-star" aria-hidden="true" />
                        </button>
                        <label
                          className="btn btn-sm btn-outline-secondary mb-0"
                          title="Reemplazar imagen"
                        >
                          <i className="bi bi-arrow-repeat" aria-hidden="true" />
                          <input
                            type="file"
                            hidden
                            accept={ALLOWED_TYPES.join(',')}
                            aria-label="Reemplazar imagen"
                            disabled={busy}
                            onChange={(event) => void handleReplace(imagen, event)}
                          />
                        </label>
                        <button
                          type="button"
                          className="btn btn-sm btn-outline-danger"
                          title="Eliminar imagen"
                          aria-label="Eliminar imagen"
                          disabled={busy}
                          onClick={() => setConfirmTarget(imagen)}
                        >
                          <i className="bi bi-trash" aria-hidden="true" />
                        </button>
                      </div>
                    ) : null}
                  </div>
                </div>
              </div>
            ))}
          </div>
        )}

        {uploading ? (
          <div className="text-center mt-3">
            <LoadingSpinner label="Subiendo imágenes..." />
          </div>
        ) : null}
      </Modal>

      <ConfirmDialog
        open={confirmTarget !== null}
        title="Eliminar imagen"
        message={
          confirmTarget
            ? 'Se eliminará la imagen del almacenamiento y del catálogo. Esta acción no se puede deshacer.'
            : ''
        }
        confirmLabel="Eliminar"
        confirmVariant="danger"
        loading={deleting}
        onConfirm={() => void confirmDelete()}
        onCancel={() => setConfirmTarget(null)}
      />

      {lightboxIndex !== null ? (
        <ImageLightbox
          open
          images={imagenes.map((imagen, index) => ({
            id: imagen.id,
            url: imagen.url,
            alt: `${producto.nombre} · imagen ${index + 1}`,
          }))}
          initialIndex={lightboxIndex}
          onClose={() => setLightboxIndex(null)}
        />
      ) : null}
    </>
  );
}
