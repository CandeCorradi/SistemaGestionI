import { redirect } from 'next/navigation';

/**
 * Entrada del sitio: el catálogo público es la primera pantalla que ve un
 * visitante anónimo. El panel administrativo sigue protegido por su propia
 * guarda de sesión (AGENTS.md §9).
 */
export default function Home() {
  redirect('/catalogo');
}
