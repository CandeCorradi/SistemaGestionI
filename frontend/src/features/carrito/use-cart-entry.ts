'use client';

/**
 * Punto de entrada único para agregar una obra al carrito (functional-spec
 * §9A). Si no hay sesión, guarda la intención y redirige al login con el
 * destino actual; al volver autenticado, `CartProvider` incorpora la obra.
 *
 * La validación de identidad y permisos sigue siendo del backend: esto sólo
 * evita que un visitante anónimo complete una operación que requiere cuenta.
 */

import { usePathname, useRouter } from 'next/navigation';
import { useAuth } from '@/features/auth/auth-provider';
import {
  storePendingCartItem,
  useCart,
  type CartItem,
} from '@/features/carrito/cart-provider';

export type CartEntryResult = 'added' | 'redirected' | 'wait';

interface AddOptions {
  /** Abre el panel del carrito después de agregar. */
  openAfter?: boolean;
}

export function useCartEntry() {
  const router = useRouter();
  const pathname = usePathname();
  const { firebaseUser, initializing } = useAuth();
  const { addItem, openCart } = useCart();

  function add(item: CartItem, options: AddOptions = {}): CartEntryResult {
    // Mientras Firebase restaura la sesión no se puede decidir: ni agregar
    // ni expulsar al login (se expulsaría a un cliente con sesión).
    if (initializing) {
      return 'wait';
    }

    if (!firebaseUser) {
      storePendingCartItem(item);
      // La vidriera usa `?cart=1` para reabrir el panel al volver; en el
      // detalle se regresa a la misma ficha con la obra ya agregada.
      const target =
        pathname === '/showroom' ? '/showroom?cart=1' : pathname || '/showroom';
      router.push(`/login?redirect=${encodeURIComponent(target)}`);
      return 'redirected';
    }

    addItem(item);
    if (options.openAfter) {
      openCart();
    }
    return 'added';
  }

  return { add };
}
