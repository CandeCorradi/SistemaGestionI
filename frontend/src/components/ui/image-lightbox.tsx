'use client';

import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';

export interface LightboxImage {
  id: number | string;
  url: string | null;
  alt?: string;
}

interface ImageLightboxProps {
  open: boolean;
  images: LightboxImage[];
  initialIndex?: number;
  onClose: () => void;
}

function isVisibleImage(
  image: LightboxImage
): image is LightboxImage & { url: string } {
  return Boolean(image.url);
}

/**
 * Visor de imágenes a pantalla completa, sin dependencias externas.
 * Se renderiza en un portal para quedar por encima de los modales de
 * Bootstrap. Soporta ESC, flechas izquierda/derecha, botones de cierre y
 * navegación, clic en el fondo y bloqueo del scroll de la página.
 */
export function ImageLightbox({
  open,
  images,
  initialIndex = 0,
  onClose,
}: ImageLightboxProps) {
  const [index, setIndex] = useState(initialIndex);
  const closeButtonRef = useRef<HTMLButtonElement>(null);

  const visibleImages = images.filter(isVisibleImage);
  const total = visibleImages.length;
  const safeIndex = total === 0 ? 0 : Math.min(index, total - 1);
  const current = total > 0 ? visibleImages[safeIndex] : null;

  useEffect(() => {
    if (!open) {
      return;
    }

    closeButtonRef.current?.focus();

    const previousBodyOverflow = document.body.style.overflow;
    const previousHtmlOverflow = document.documentElement.style.overflow;
    document.body.style.overflow = 'hidden';
    document.documentElement.style.overflow = 'hidden';

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault();
        onClose();
        return;
      }

      if (total <= 1) {
        return;
      }

      if (event.key === 'ArrowLeft') {
        event.preventDefault();
        setIndex((currentIndex) => (currentIndex - 1 + total) % total);
      } else if (event.key === 'ArrowRight') {
        event.preventDefault();
        setIndex((currentIndex) => (currentIndex + 1) % total);
      }
    };

    document.addEventListener('keydown', onKeyDown);

    return () => {
      document.body.style.overflow = previousBodyOverflow;
      document.documentElement.style.overflow = previousHtmlOverflow;
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [open, total, onClose]);

  if (!open || typeof document === 'undefined' || !current) {
    return null;
  }

  return createPortal(
    <div
      className="image-lightbox"
      role="dialog"
      aria-modal="true"
      aria-label="Imagen ampliada"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) {
          onClose();
        }
      }}
    >
      <button
        ref={closeButtonRef}
        type="button"
        className="image-lightbox__button image-lightbox__close"
        aria-label="Cerrar imagen ampliada"
        onClick={onClose}
      >
        <i className="bi bi-x-lg" aria-hidden="true" />
      </button>

      {total > 1 ? (
        <>
          <button
            type="button"
            className="image-lightbox__button image-lightbox__nav image-lightbox__nav--prev"
            aria-label="Imagen anterior"
            onClick={() => setIndex((currentIndex) => (currentIndex - 1 + total) % total)}
          >
            <i className="bi bi-chevron-left" aria-hidden="true" />
          </button>
          <button
            type="button"
            className="image-lightbox__button image-lightbox__nav image-lightbox__nav--next"
            aria-label="Imagen siguiente"
            onClick={() => setIndex((currentIndex) => (currentIndex + 1) % total)}
          >
            <i className="bi bi-chevron-right" aria-hidden="true" />
          </button>
        </>
      ) : null}

      <figure className="image-lightbox__figure">
        {/* eslint-disable-next-line @next/next/no-img-element -- URL pública del storage, sin optimización en runtime */}
        <img
          className="image-lightbox__image"
          src={current.url}
          alt={current.alt ?? 'Imagen ampliada'}
          draggable={false}
        />
        {total > 1 ? (
          <figcaption className="image-lightbox__counter">
            {safeIndex + 1} / {total}
          </figcaption>
        ) : null}
      </figure>
    </div>,
    document.body
  );
}
