/**
 * Tema visual de Mueblería Corradi.
 *
 * La preferencia se guarda en localStorage. Si todavía no existe, se
 * respeta `prefers-color-scheme` del dispositivo. El script se ejecuta
 * antes de la hidratación para evitar el destello de tema incorrecto.
 */
export type Theme = "light" | "dark";

export const THEME_STORAGE_KEY = "corradi-theme";

export const THEME_SCRIPT = `(function(){try{var k="${THEME_STORAGE_KEY}";var s=localStorage.getItem(k);var t=s==="light"||s==="dark"?s:(window.matchMedia("(prefers-color-scheme: dark)").matches?"dark":"light");var r=document.documentElement;r.setAttribute("data-bs-theme",t);r.style.colorScheme=t;}catch(e){}})();`;
