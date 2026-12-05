import type { MetadataRoute } from 'next';

export default function manifest(): MetadataRoute.Manifest {
  return {
    name: 'Mueblería Corradi',
    short_name: 'Corradi',
    description:
      'Carpintería contemporánea: catálogo, showroom, presupuestos, pedidos y gestión integral.',
    start_url: '/',
    display: 'standalone',
    background_color: '#f3ede2',
    theme_color: '#35281f',
    lang: 'es',
    dir: 'ltr',
    icons: [
      {
        src: '/icons/icon-192.png',
        sizes: '192x192',
        type: 'image/png',
      },
      {
        src: '/icons/icon-512.png',
        sizes: '512x512',
        type: 'image/png',
      },
      {
        src: '/icons/icon-512.png',
        sizes: '512x512',
        type: 'image/png',
        purpose: 'maskable',
      },
    ],
  };
}
