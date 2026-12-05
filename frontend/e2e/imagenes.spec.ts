import { expect, test } from '@playwright/test';
import { ADMIN, login, uniqueSuffix } from './helpers';

/**
 * Regresión de la Fase 2: subida múltiple, vista previa, portada,
 * reordenamiento, reemplazo y baja de imágenes de producto. `Orden = 0`
 * es siempre la portada y la galería se normaliza al reordenar.
 */

const PNG = {
  name: 'imagen.png',
  mimeType: 'image/png',
  // El backend valida extensión/MIME/tamaño; el contenido no se decodifica
  // porque el archivo pesa menos de 900 KB y se sube sin recomprimir.
  buffer: Buffer.from([137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 0]),
};

test.describe('Gestión de imágenes de producto', () => {
  test('sube varias, marca portada, reordena, reemplaza y elimina', async ({ page }) => {
    test.setTimeout(300_000);
    const suffix = uniqueSuffix();
    const sku = `E2E-IMG-${suffix}`;
    const nombre = `Producto imágenes ${suffix}`;

    await login(page, ADMIN, '/dashboard');
    await page.goto('/productos');

    // Producto descartable para no tocar las imágenes de datos demo.
    await page.getByRole('button', { name: 'Nuevo producto' }).click();
    const formDialog = page.getByRole('dialog');
    await formDialog.getByLabel('Nombre').fill(nombre);
    await formDialog.getByLabel('Código SKU').fill(sku);
    await formDialog.getByLabel('Precio de venta').fill('1000');
    await formDialog.getByRole('button', { name: 'Crear producto' }).click();
    await expect(formDialog).toBeHidden({ timeout: 30_000 });

    await page.getByLabel('Buscar productos').fill(sku);
    const row = page.locator('tr', { hasText: sku }).first();
    await expect(row).toBeVisible();
    await row.getByTitle('Imágenes').click();

    const dialog = page.getByRole('dialog');
    await expect(dialog.getByText(/todavía no tiene imágenes/i)).toBeVisible();

    // Subida múltiple: dos archivos en una sola selección.
    await dialog.locator('#product-image-input').setInputFiles([
      { ...PNG, name: 'primera.png' },
      { ...PNG, name: 'segunda.png' },
    ]);

    const cards = dialog.locator('.card');
    await expect(cards).toHaveCount(2, { timeout: 30_000 });
    await expect(cards.first().getByText('Portada')).toBeVisible();

    // La segunda pasa a ser portada.
    await cards.nth(1).getByTitle('Marcar como portada').click();
    await expect(cards.first().getByText('Portada')).toBeVisible({ timeout: 30_000 });

    // Reordenar con las flechas (normaliza 0..n-1).
    await cards.nth(1).getByTitle('Mover arriba').click();
    await expect(cards).toHaveCount(2, { timeout: 30_000 });

    // Reemplazo en un paso conservando Id y posición.
    await cards.first().getByLabel('Reemplazar imagen').setInputFiles({
      ...PNG,
      name: 'reemplazo.png',
    });
    await expect(cards).toHaveCount(2, { timeout: 30_000 });

    // Baja con confirmación.
    await cards.nth(1).getByTitle('Eliminar imagen').click();
    const confirm = page.getByRole('dialog').last();
    await confirm.getByRole('button', { name: 'Eliminar' }).click();
    await expect(cards).toHaveCount(1, { timeout: 30_000 });

    await dialog.locator('.modal-footer').getByRole('button', { name: 'Cerrar' }).click();
    await expect(dialog).toBeHidden();

    // Limpieza: baja lógica del producto E2E.
    await page.getByLabel('Buscar productos').fill(sku);
    const cleanupRow = page.locator('tr', { hasText: sku }).first();
    await expect(cleanupRow).toBeVisible();
    await cleanupRow.getByTitle('Desactivar').click();
    const deactivate = page.getByRole('dialog');
    await deactivate.getByRole('button', { name: 'Desactivar' }).click();
    await expect(deactivate).toBeHidden({ timeout: 15_000 });
  });
});
