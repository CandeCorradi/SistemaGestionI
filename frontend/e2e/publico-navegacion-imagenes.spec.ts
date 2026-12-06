import { expect, test, type Page } from '@playwright/test';

/**
 * Catálogo y Showroom públicos (AGENTS.md §9/§23, BR-100).
 *
 * Cubre las regresiones de la entrada pública:
 *  1. Una imagen del storage que responde 404 no debe dejar el ícono roto
 *     del navegador: cae al placeholder de la sección.
 *  2. La raíz lleva al catálogo y el encabezado ofrece «Ingresar» al
 *     visitante anónimo (nunca un acceso directo al panel).
 *  3. Agregar al carrito sin sesión redirige al login y conserva la
 *     intención para retomarla después del ingreso.
 *
 * La API se intercepta con `page.route`, así el test no depende de
 * PostgreSQL ni de que el proyecto de Supabase tenga objetos cargados.
 */

const STORAGE_BASE =
  'https://qwhjpddlvfyzhmzpiwbm.supabase.co/storage/v1/object/public/productos/productos/1';
const IMAGE_OK = `${STORAGE_BASE}/imagen-ok.png`;
const IMAGE_OK_2 = `${STORAGE_BASE}/imagen-ok-2.png`;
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
  await page.route(IMAGE_OK_2, (route) =>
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

const CATALOGO_DETALLE = {
  id: 1,
  nombre: 'Mesa de roble',
  descripcion: 'Mesa artesanal de roble macizo.',
  tipo: 0,
  categoria: 'Living',
  precio: 150000,
  material: 'Roble',
  acabado: 'Natural',
  color: null,
  dimensiones: '1800 x 900 x 750 mm',
  esPersonalizado: false,
  showroom: true,
  disponible: true,
  imagenes: [
    { id: 1, url: IMAGE_OK, orden: 0 },
    { id: 2, url: IMAGE_OK_2, orden: 1 },
  ],
};

const SHOWROOM_DETALLE = {
  id: 1,
  nombre: 'Placard a medida',
  tipoMueble: 'Placard',
  clienteNombre: null,
  fecha: '2026-03-01',
  descripcion: 'Placard de piso a techo.',
  medidas: '2400 x 600 x 2600 mm',
  melamina: 'Blanco mate',
  accesorios: 'Cajones DTC',
  categoria: 'Dormitorio',
  tags: ['placard', 'melamina'],
  destacado: true,
  imagenes: [
    { id: 1, url: IMAGE_OK, orden: 0 },
    { id: 2, url: IMAGE_OK_2, orden: 1 },
  ],
};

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

  test('la raíz lleva al catálogo público sin pasar por el login', async ({ page }) => {
    await page.goto('/');

    await expect(page).toHaveURL(/\/catalogo$/);
    await expect(
      page.getByRole('heading', { level: 1, name: 'Catálogo' })
    ).toBeVisible();
  });

  test('el encabezado público ofrece Ingresar al visitante anónimo', async ({ page }) => {
    await page.goto('/catalogo');

    await expect(
      page.getByRole('heading', { level: 1, name: 'Catálogo' })
    ).toBeVisible();
    await expect(page.getByRole('link', { name: 'Volver al inicio' })).toHaveAttribute(
      'href',
      '/'
    );

    const ingresar = page.getByRole('link', { name: 'Ingresar' }).first();
    await expect(ingresar).toBeVisible();
    await expect(ingresar).toHaveAttribute('href', '/login');

    // El visitante anónimo no recibe un acceso directo al panel.
    await expect(page.getByRole('link', { name: /Ir al panel/ })).toHaveCount(0);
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

  test('muestra la portada y el encabezado público', async ({ page }) => {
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

    await expect(page.getByRole('link', { name: 'Volver al inicio' })).toHaveAttribute(
      'href',
      '/'
    );
    await expect(
      page.getByRole('link', { name: 'Ingresar' }).first()
    ).toHaveAttribute('href', '/login');
  });

  test('agregar al carrito sin sesión redirige al login y conserva la intención', async ({
    page,
  }) => {
    await page.goto('/showroom');

    // Espera a que Firebase resuelva la sesión: el CTA sólo aparece después.
    await expect(page.getByRole('link', { name: 'Ingresar' }).first()).toBeVisible();

    await page.getByRole('button', { name: 'Agregar al carrito' }).first().click();

    await expect(page).toHaveURL(/\/login\?redirect=%2Fshowroom/);

    const pending = await page.evaluate(() =>
      window.localStorage.getItem('sg-cart-pending-v1')
    );
    expect(pending).toContain('Placard a medida');

    // La selección confirmada sigue vacía hasta completar el ingreso.
    expect(await page.evaluate(() => window.localStorage.getItem('sg-cart-v1'))).toBeNull();
  });
});

test.describe('Visor de imágenes', () => {
  test('catálogo: amplía, navega y cierra con Escape', async ({ page }) => {
    await mockStorageImages(page);
    await page.route('**/api/v1/catalog/products/1', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(CATALOGO_DETALLE),
      })
    );

    await page.goto('/catalogo/1');
    await page.getByRole('button', { name: 'Ampliar imagen' }).click();

    const dialog = page.getByRole('dialog', { name: 'Imagen ampliada' });
    await expect(dialog).toBeVisible();
    await expect(dialog.locator('img')).toHaveAttribute('src', IMAGE_OK);
    await expect(dialog.getByText('1 / 2')).toBeVisible();

    await page.keyboard.press('ArrowRight');
    await expect(dialog.locator('img')).toHaveAttribute('src', IMAGE_OK_2);
    await expect(dialog.getByText('2 / 2')).toBeVisible();

    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
  });

  test('showroom: amplía y cierra con el botón', async ({ page }) => {
    await mockStorageImages(page);
    await page.route('**/api/v1/showroom/works/1', (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(SHOWROOM_DETALLE),
      })
    );

    await page.goto('/showroom/1');
    await page.getByRole('button', { name: 'Ampliar imagen' }).click();

    const dialog = page.getByRole('dialog', { name: 'Imagen ampliada' });
    await expect(dialog).toBeVisible();
    await expect(dialog.locator('img')).toHaveAttribute('src', IMAGE_OK);

    await dialog.getByRole('button', { name: 'Cerrar imagen ampliada' }).click();
    await expect(dialog).toHaveCount(0);
  });
});
