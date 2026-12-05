import type { ReactNode } from "react";
import Link from "next/link";
import { CartProvider } from "@/features/carrito/cart-provider";
import { CartDrawer } from "@/features/carrito/cart-drawer";
import { PublicNav } from "@/components/layout/public-nav";
import { Brand } from "@/components/brand/brand";

/**
 * Layout de áreas públicas (functional-spec §9, roadmap §13.4):
 * catálogo anónimo con barra de navegación hacia el ingreso y el portal.
 * No requiere sesión: los endpoints del catálogo no llevan token. Incluye
 * el carrito de la vidriera (localStorage) y su panel lateral.
 */
export default function PublicLayout({ children }: { children: ReactNode }) {
  const whatsapp = process.env.NEXT_PUBLIC_WHATSAPP_NUMBER;

  return (
    <CartProvider>
      <div className="min-vh-100 d-flex flex-column">
        <PublicNav />

        <main className="flex-grow-1">
          <div className="container pb-4">{children}</div>
        </main>

        <footer className="site-footer">
          <div className="container">
            <div className="site-footer-grid">
              <div className="site-footer-brand">
                <Brand href="/catalogo" />
                <p>
                  Carpintería contemporánea. Diseñamos, fabricamos y
                  acompañamos cada proyecto con materiales nobles y un
                  trabajo cuidado.
                </p>
              </div>

              <div>
                <div className="site-footer-title">Explorar</div>
                <div className="site-footer-links">
                  <Link href="/catalogo">Catálogo</Link>
                  <Link href="/showroom">Trabajos realizados</Link>
                  <Link href="/portal">Mi portal</Link>
                </div>
              </div>

              <div>
                <div className="site-footer-title">Contacto</div>
                <div className="site-footer-links">
                  {whatsapp ? (
                    <a
                      href={`https://wa.me/${whatsapp}`}
                      target="_blank"
                      rel="noreferrer"
                    >
                      WhatsApp
                    </a>
                  ) : (
                    <span className="small text-muted">
                      Escribinos desde el portal
                    </span>
                  )}
                  <Link href="/login">Ingresar</Link>
                </div>
              </div>
            </div>

            <div className="site-footer-bottom">
              © {new Date().getFullYear()} Mueblería Corradi · Catálogo y
              showroom
            </div>
          </div>
        </footer>

        <CartDrawer />
      </div>
    </CartProvider>
  );
}
