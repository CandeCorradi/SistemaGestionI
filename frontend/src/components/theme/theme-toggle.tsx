"use client";

import { THEME_STORAGE_KEY, type Theme } from "@/lib/theme";

function readTheme(): Theme {
  if (typeof document === "undefined") {
    return "light";
  }
  return document.documentElement.getAttribute("data-bs-theme") === "dark"
    ? "dark"
    : "light";
}

/**
 * Botón sol/luna del encabezado. Cambia `data-bs-theme` en <html> para que
 * todo Bootstrap (formularios, tablas, modales, menús) use la paleta
 * nocturna propia. La elección se recuerda entre visitas.
 *
 * El icono visible lo decide el CSS según `data-bs-theme`; así el primer
 * render del servidor y el cliente coinciden y no hay parpadeo.
 */
export function ThemeToggle({ className = "" }: { className?: string }) {
  function toggle() {
    const next: Theme = readTheme() === "dark" ? "light" : "dark";
    const root = document.documentElement;

    root.setAttribute("data-bs-theme", next);
    root.style.colorScheme = next;

    try {
      window.localStorage.setItem(THEME_STORAGE_KEY, next);
    } catch {
      // El modo sigue funcionando durante la sesión aunque no se pueda
      // persistir (navegación privada con almacenamiento bloqueado).
    }
  }

  return (
    <button
      type="button"
      className={`theme-toggle ${className}`.trim()}
      onClick={toggle}
      aria-label="Cambiar entre modo claro y nocturno"
      title="Cambiar entre modo claro y nocturno"
    >
      <i className="bi bi-sun theme-icon-sun" aria-hidden="true" />
      <i className="bi bi-moon-stars theme-icon-moon" aria-hidden="true" />
    </button>
  );
}
