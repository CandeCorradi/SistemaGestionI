import Link from "next/link";

interface BrandProps {
  href?: string;
  className?: string;
}

/**
 * Marca de Mueblería Corradi. El símbolo es una pieza de mobiliario
 * (planta y estantes) dibujada con líneas simples, sin imágenes externas.
 */
export function BrandMark() {
  return (
    <span className="brand-mark" aria-hidden="true">
      <svg viewBox="0 0 40 40" fill="none">
        <path
          d="M10.5 30V10h19v20h-19Z"
          stroke="currentColor"
          strokeWidth="1.7"
          strokeLinejoin="round"
        />
        <path
          d="M16 10v20M24 10v20"
          stroke="currentColor"
          strokeWidth="1.1"
          opacity=".55"
        />
        <path d="M10.5 21h19" stroke="currentColor" strokeWidth="1.7" />
        <path
          d="M27.5 26.5h-4"
          stroke="currentColor"
          strokeWidth="1.4"
          strokeLinecap="round"
        />
      </svg>
    </span>
  );
}

export function Brand({ href = "/catalogo", className = "" }: BrandProps) {
  return (
    <Link
      href={href}
      className={`brand ${className}`.trim()}
      aria-label="Mueblería Corradi — inicio"
    >
      <BrandMark />
      <span className="brand-copy">
        <span className="brand-kicker">Mueblería</span>
        <span className="brand-name">Corradi</span>
      </span>
    </Link>
  );
}
