# Mueblería Corradi — Frontend

Aplicación Next.js 16 (App Router) del sistema de gestión y del catálogo
público de Mueblería Corradi.

## Desarrollo

```bash
npm install
npm run dev        # http://localhost:3000
```

La API se configura con `NEXT_PUBLIC_API_URL` en `.env.local` (por defecto
`http://localhost:7100`). Firebase se configura con las variables
`NEXT_PUBLIC_FIREBASE_*`.

## Calidad

```bash
npm run lint
npm run build
npm run test:e2e
```

Los tests E2E requieren API y frontend levantados (ver
`playwright.config.ts`).

## Identidad visual

La identidad, la paleta, la tipografía (Manrope + Inter) y el modo
nocturno están documentados en [`../docs/design-system.md`](../docs/design-system.md).

- Tokens y estilos: `src/app/globals.css`.
- Tema persistente: `src/lib/theme.ts` y `src/components/theme/theme-toggle.tsx`.
- Marca: `src/components/brand/brand.tsx`.
