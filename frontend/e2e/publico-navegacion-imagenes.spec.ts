import { expect, test, type Page } from '@playwright/test';

/**
 * Catálogo y Showroom públicos (AGENTS.md §9/§23, BR-100).
 *
 * Cubre dos regresiones concretas:
 *  1. Una imagen del storage que responde 404 no debe dejar el ícono roto
 *     del navegador: cae al placeholder de la sección.
 *  2. El botón ← y el banner del encabezado navegan al Dashboard con
 *     `next/link` (sin recarga completa) y la guarda de sesión sigue
 *     activa.
 *
 * La API se intercepta con `page.route`, así el test no depende de
 * PostgreSQL ni de que el proyecto de Supabase tenga objetos cargados.
 */

const STORAGE_BASE =
  'https://qwhjpddlvfyzhmzpiwbm.supabase.co/storage/v1/object/public/productos/productos/1';
const IMAGE_OK = `${STORAGE_BASE}/imagen-ok.png`;
const IMAGE_BROKEN = `${STORAGE_BASE}/imagen-rota.png`;

/** PNG 1x1 transparente para no depender de la red en la carga válida. */
const PNG_1X1 = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==',
  'base64'
);

function paged<T>(items: T[]) {
  return {
    items,
    page: 1,
    pageSize: 20,
    totalItems: items.length,
    totalPages: items.length > 0 ? 1 : 0,
  };
}

async function mockStorageImages(page: Page): Promise<void> {
  await page.route(IMAGE_OK, (route) =>
    route.fulfill({ status: 200, contentType: 'image/png', body: PNG_1X1 })
  );
  await page.route(IMAGE_BROKEN, (route) =>
    route.fulfill({ status: 404, contentType: 'text/plain', body: 'NoSuchKey' })
  );
}

const CATALOGO_ITEMS = [
  {
    id: 1,
    nombre: 'Mesa de roble',
    tipo: 0,
    categoria: 'Living',
    precio: 150000,
    esPersonalizado: false,
    showroom: true,
    disponible: true,
    imagenUrl: IMAGE_OK,
  },
  {
    id: 2,
    nombre: 'Silla sin foto',
    tipo: 0,
    categoria: null,
    precio: 45000,
    esPersonalizado: false,
    showroom: true,
    disponible: false,
    imagenUrl: IMAGE_BROKEN,
  },
];

const SHOWROOM_ITEMS = [
  {
    id: 1,
    nombre: 'Placard a medida',
    tipoMueble: 'Placard',
    clienteNombre: null,
    fecha: '2026-03-01',
    categoria: 'Dormitorio',
    tags: [],
    destacado: true,
    imagenUrl: IMAGE_OK,
  },
  {
    id: 2,
    nombre: 'Biblioteca sin foto',
    tipoMueble: 'Biblioteca',
    clienteNombre: null,
    fecha: null,
    categoria: null,
    tags: [],
    destacado: false,
    imagenUrl: null,
  },
];

test.describe('Catálogo público', () => {
  test.beforeEach(async ({ page }) => {
    await mockStorageImages(page);
    await page.route('**/api/v1/catalog/products**', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(paged(CATALOGO_ITEMS)),
      })
    );
  });

  test('muestra la portada y usa el placeholder cuando la imagen no existe', async ({
    page,
  }) => {
    await page.goto('/catalogo');

    const okCard = page.getByRole('link', { name: /Mesa de roble/ });
    const okImage = okCard.locator('img');
    await expect(okImage).toBeVisible();
    await expect
      .poll(() => okImage.evaluate((img: HTMLImageElement) => img.naturalWidth))
      .toBeGreaterThan(0);

    const brokenCard = page.getByRole('link', { name: /Silla sin foto/ });
    await expect(brokenCard.locator('img')).toHaveCount(0);
    await expect(brokenCard.getByRole('img', { name: 'Silla sin foto' })).toBeVisible();
  });

  test('el botón ← y el banner navegan al Dashboard sin recarga completa', async ({
    page,
  }) => {
    await page.goto('/catalogo');

    const back = page.getByRole('link', { name: 'Volver al dashboard' });
    await expect(back).toBeVisible();
    await expect(back).toHaveAttribute('href', '/dashboard');

    const banner = page.getByRole('link', { name: /Catálogo\. Ir al dashboard/ });
    await expect(banner).toBeVisible();
    await expect(banner).toHaveAttribute('href', '/dashboard');
    await expect(
      page.getByRole('heading', { level: 1, name: 'Catálogo' })
    ).toBeVisible();

    // Marca en memoria: si el click recargara el documento, se perdería.
    await page.evaluate(() => {
      (window as unknown as { __sgClientNav?: number }).__sgClientNav = 42;
    });

    await banner.click();
    // La guarda del layout administrativo decide: dashboard o login.
    await expect(page).toHaveURL(/\/(dashboard|login)/, { timeout: 20_000 });

    const marker = await page.evaluate(
      () => (window as unknown as { __sgClientNav?: number }).__sgClientNav
    );
    expect(marker).toBe(42);
  });

  test('el botón ← conserva la protección de rutas del panel', async ({ page }) => {
    await page.goto('/catalogo');
    await page.getByRole('link', { name: 'Volver al dashboard' }).click();
    await expect(page).toHaveURL(/\/(dashboard|login)/, { timeout: 20_000 });
  });
});

test.describe('Showroom público', () => {
  test.beforeEach(async ({ page }) => {
    await mockStorageImages(page);
    await page.route('**/api/v1/showroom/works**', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(paged(SHOWROOM_ITEMS)),
      })
    );
  });

  test('muestra la portada y el encabezado navega al Dashboard', async ({ page }) => {
    await page.goto('/showroom');

    await expect(
      page.getByRole('heading', { level: 1, name: 'Trabajos realizados' })
    ).toBeVisible();

    const okCard = page.getByRole('link', { name: /Placard a medida/ }).first();
    const okImage = okCard.locator('img');
    await expect(okImage).toBeVisible();
    await expect
      .poll(() => okImage.evaluate((img: HTMLImageElement) => img.naturalWidth))
      .toBeGreaterThan(0);

    const sinFoto = page.getByRole('link', { name: /Biblioteca sin foto/ }).first();
    await expect(sinFoto.locator('img')).toHaveCount(0);

    await expect(
      page.getByRole('link', { name: 'Volver al dashboard' })
    ).toHaveAttribute('href', '/dashboard');
    await expect(
      page.getByRole('link', { name: /Trabajos realizados\. Ir al dashboard/ })
    ).toHaveAttribute('href', '/dashboard');
  });
});
