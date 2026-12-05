import { expect, test } from '@playwright/test';
import { ADMIN, login, uniqueSuffix } from './helpers';

/**
 * Regresión de la Fase 1: la baja es lógica y el registro puede volver a
 * activarse desde el listado con el permiso de edición (nunca con el de
 * eliminación). No se borra historial ni se crea un registro nuevo.
 */
test.describe('Reactivación de registros', () => {
  test('un cliente inactivo se reactiva desde el filtro de inactivos', async ({ page }) => {
    test.setTimeout(300_000);
    const suffix = uniqueSuffix();
    const clienteEmail = `e2e-reactivar-${suffix}@test.local`;

    await login(page, ADMIN, '/dashboard');
    await page.goto('/clientes');

    await page.getByRole('button', { name: 'Nuevo cliente' }).click();
    const clienteDialog = page.getByRole('dialog');
    await clienteDialog.getByLabel('Nombre').fill('E2E');
    await clienteDialog.getByLabel('Apellido').fill(`Reactivar ${suffix}`);
    await clienteDialog.getByLabel('Email').fill(clienteEmail);
    await clienteDialog.getByRole('button', { name: 'Crear cliente' }).click();
    await expect(clienteDialog).toBeHidden({ timeout: 30_000 });

    // Desactivar (baja lógica).
    await page.getByLabel('Buscar clientes').fill(clienteEmail);
    const row = page.locator('tr', { hasText: clienteEmail }).first();
    await expect(row).toBeVisible();
    await row.getByTitle('Desactivar').click();
    const deactivateDialog = page.getByRole('dialog');
    await deactivateDialog.getByRole('button', { name: 'Desactivar' }).click();
    await expect(deactivateDialog).toBeHidden({ timeout: 15_000 });

    // El filtro de inactivos lo muestra con el estado correcto.
    await page.getByLabel('Filtrar por estado').selectOption('false');
    const inactiveRow = page.locator('tr', { hasText: clienteEmail }).first();
    await expect(inactiveRow).toBeVisible();
    await expect(inactiveRow.getByText('Inactivo')).toBeVisible();

    // La reactivación pide confirmación y exige el permiso de edición.
    await inactiveRow.getByTitle('Reactivar').click();
    const reactivateDialog = page.getByRole('dialog');
    await expect(reactivateDialog.getByText(/volverá a estar activo/i)).toBeVisible();
    await reactivateDialog.getByRole('button', { name: 'Reactivar' }).click();
    await expect(reactivateDialog).toBeHidden({ timeout: 15_000 });

    // Vuelve a aparecer entre los activos.
    await page.getByLabel('Filtrar por estado').selectOption('true');
    const activeRow = page.locator('tr', { hasText: clienteEmail }).first();
    await expect(activeRow).toBeVisible();
    await expect(activeRow.getByText('Activo')).toBeVisible();

    // Limpieza: se deja inactivo como el resto de los datos de prueba.
    await activeRow.getByTitle('Desactivar').click();
    const cleanupDialog = page.getByRole('dialog');
    await cleanupDialog.getByRole('button', { name: 'Desactivar' }).click();
    await expect(cleanupDialog).toBeHidden({ timeout: 15_000 });
  });
});
