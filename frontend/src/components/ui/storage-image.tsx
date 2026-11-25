'use client';

/**
 * Imagen servida desde el storage público (BR-100). Centraliza el
 * comportamiento de respaldo: si no hay URL o el objeto ya no existe en el
 * bucket, se muestra el placeholder propio de cada sección en lugar del
 * ícono de imagen rota del navegador.
 *
 * Se usa `<img>` a propósito: las URLs públicas de Supabase no necesitan
 * el optimizador de `next/image` y así no hay que declarar `remotePatterns`
 * por cada proyecto de Supabase.
 */

import {
  cloneElement,
  isValidElement,
  useState,
  type CSSProperties,
  type ReactNode,
} from 'react';

interface StorageImageProps {
  /** URL pública absoluta; `null`, `undefined` o vacía muestran el fallback. */
  src?: string | null;
  /** Texto alternativo; también nombra el placeholder para lectores de pantalla. */
  alt: string;
  className?: string;
  style?: CSSProperties;
  loading?: 'lazy' | 'eager';
  decoding?: 'async' | 'sync' | 'auto';
  /** Contenido a mostrar cuando no hay imagen o falla la carga. */
  fallback: ReactNode;
}

export function StorageImage({
  src,
  alt,
  className,
  style,
  loading = 'lazy',
  decoding = 'async',
  fallback,
}: StorageImageProps) {
  // Se guarda la URL que falló (y no un simple booleano) para que un cambio
  // de `src` reintente la carga sin necesitar un efecto de reseteo.
  const [failedSrc, setFailedSrc] = useState<string | null>(null);

  if (!src || failedSrc === src) {
    const placeholder = isValidElement<{ role?: string; 'aria-label'?: string }>(fallback)
      ? cloneElement(fallback, { role: 'img', 'aria-label': alt })
      : fallback;

    return <>{placeholder}</>;
  }

  return (
    // eslint-disable-next-line @next/next/no-img-element -- URL pública del storage
    <img
      src={src}
      alt={alt}
      className={className}
      style={style}
      loading={loading}
      decoding={decoding}
      onError={() => setFailedSrc(src)}
    />
  );
}
