'use client';

/**
 * Carrito de la vidriera pública (AGENTS.md §23).
 *
 * El carrito vive en el navegador (localStorage), pero agregar una obra
 * exige sesión: el visitante anónimo puede navegar el catálogo y la
 * vidriera libremente y, al intentar agregar o comprar, se lo redirige al
 * login. La intención queda guardada y se aplica al volver autenticado para
 * convertirla en una solicitud de presupuesto (presupuesto → pedido).
 * Nunca se envían precios ni permisos desde acá: el backend es la autoridad.
 *
 * La lectura del storage usa `useSyncExternalStore` para no llamar a
 * setState dentro de un efecto y para que el servidor renderice el carrito
 * vacío sin romper la hidratación.
 */

import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  useSyncExternalStore,
  type ReactNode,
} from 'react';
import { useAuth } from '@/features/auth/auth-provider';

const STORAGE_KEY = 'sg-cart-v1';

/**
 * Intención pendiente de un visitante anónimo: al agregar al carrito se le
 * pide iniciar sesión y, cuando vuelve autenticado, la obra se incorpora
 * automáticamente para que pueda continuar la operación.
 */
const PENDING_KEY = 'sg-cart-pending-v1';

/** Evento interno para notificar cambios hechos en esta misma pestaña. */
const CART_EVENT = 'sg-cart-change';

export interface CartItem {
  /** Id de la obra de la vidriera. */
  id: number;
  nombre: string;
  categoria: string | null;
  tipoMueble: string | null;
  imagenUrl: string | null;
}

interface CartContextValue {
  items: CartItem[];
  count: number;
  open: boolean;
  addItem: (item: CartItem) => void;
  removeItem: (id: number) => void;
  clear: () => void;
  openCart: () => void;
  closeCart: () => void;
}

const CartContext = createContext<CartContextValue | null>(null);

function parseItems(raw: string | null): CartItem[] {
  if (!raw) {
    return [];
  }
  try {
    const parsed = JSON.parse(raw) as unknown;
    if (!Array.isArray(parsed)) {
      return [];
    }
    return parsed.filter(
      (item): item is CartItem =>
        typeof item === 'object' &&
        item !== null &&
        typeof (item as CartItem).id === 'number' &&
        typeof (item as CartItem).nombre === 'string'
    );
  } catch {
    return [];
  }
}

function subscribe(onChange: () => void): () => void {
  // `storage` cubre cambios de otras pestañas; CART_EVENT los de esta.
  window.addEventListener('storage', onChange);
  window.addEventListener(CART_EVENT, onChange);
  return () => {
    window.removeEventListener('storage', onChange);
    window.removeEventListener(CART_EVENT, onChange);
  };
}

function getSnapshot(): string | null {
  try {
    return window.localStorage.getItem(STORAGE_KEY);
  } catch {
    // Sin storage disponible (modo privado): carrito vacío.
    return null;
  }
}

/** En el servidor no hay storage: siempre vacío. */
function getServerSnapshot(): string | null {
  return null;
}

function persist(items: CartItem[]): void {
  try {
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(items));
  } catch {
    // Sin storage disponible: el cambio no se persiste, pero no rompe la UI.
  }
  window.dispatchEvent(new Event(CART_EVENT));
}

/** Guarda la obra que el visitante quiso agregar antes de iniciar sesión. */
export function storePendingCartItem(item: CartItem): void {
  try {
    window.localStorage.setItem(PENDING_KEY, JSON.stringify(item));
  } catch {
    // Sin storage disponible: se pierde la intención, pero no la navegación.
  }
}

/** Recupera y elimina la intención pendiente (se aplica una sola vez). */
export function consumePendingCartItem(): CartItem | null {
  try {
    const raw = window.localStorage.getItem(PENDING_KEY);
    if (!raw) {
      return null;
    }
    window.localStorage.removeItem(PENDING_KEY);
    return parseItems(JSON.stringify([JSON.parse(raw) as unknown]))[0] ?? null;
  } catch {
    return null;
  }
}

export function CartProvider({ children }: { children: ReactNode }) {
  const raw = useSyncExternalStore(subscribe, getSnapshot, getServerSnapshot);
  const items = useMemo(() => parseItems(raw), [raw]);
  const [open, setOpen] = useState(false);
  const { firebaseUser, initializing } = useAuth();

  const addItem = useCallback(
    (item: CartItem) => {
      const current = parseItems(getSnapshot());
      if (current.some((existing) => existing.id === item.id)) {
        return;
      }
      persist([...current, item]);
    },
    []
  );

  // Al volver del login, incorpora la obra pendiente (AGENTS.md §9A). El
  // panel lo abre la propia vidriera con `?cart=1`, no un setState aquí.
  useEffect(() => {
    if (initializing || !firebaseUser) {
      return;
    }
    const pending = consumePendingCartItem();
    if (pending) {
      addItem(pending);
    }
  }, [initializing, firebaseUser, addItem]);

  const removeItem = useCallback((id: number) => {
    persist(parseItems(getSnapshot()).filter((item) => item.id !== id));
  }, []);

  const clear = useCallback(() => persist([]), []);
  const openCart = useCallback(() => setOpen(true), []);
  const closeCart = useCallback(() => setOpen(false), []);

  const value = useMemo<CartContextValue>(
    () => ({
      items,
      count: items.length,
      open,
      addItem,
      removeItem,
      clear,
      openCart,
      closeCart,
    }),
    [items, open, addItem, removeItem, clear, openCart, closeCart]
  );

  return <CartContext.Provider value={value}>{children}</CartContext.Provider>;
}

export function useCart(): CartContextValue {
  const context = useContext(CartContext);
  if (!context) {
    throw new Error('useCart debe usarse dentro de <CartProvider>.');
  }
  return context;
}
