-- =============================================================================
-- Verificación READ-ONLY de la Fase 3 (compras y pagos a proveedores)
-- =============================================================================
-- Seguro para ejecutar en Supabase SQL Editor o psql.
-- No crea, modifica ni elimina nada.
--
-- Valores esperados:
--   migracion_fase3      = 1
--   permisos_42_50       = 9
--   rolpermisos_42_50    = 27
--   secuencia_compra     >= 1
--   tablas_fase3         = 4
-- =============================================================================

\pset pager off

SELECT 'migracion_fase3' AS item, count(*)::text AS valor
FROM "__EFMigrationsHistory"
WHERE "MigrationId" = '20261203224912_AddComprasYPagosProveedores'
UNION ALL
SELECT 'permisos_42_50', count(*)::text
FROM "Permisos"
WHERE "Id" BETWEEN 42 AND 50
UNION ALL
SELECT 'rolpermisos_42_50', count(*)::text
FROM "RolPermisos"
WHERE "PermisoId" BETWEEN 42 AND 50
UNION ALL
SELECT 'secuencia_compra', last_value::text
FROM "CompraNumeroSeq"
UNION ALL
SELECT 'tablas_fase3', count(*)::text
FROM information_schema.tables
WHERE table_schema = 'public'
  AND table_name IN ('Compras', 'CompraDetalles', 'CompraHistoriales', 'PagosProveedor');

-- Detalle de permisos y asignaciones (opcional, para auditoría)
SELECT p."Id", p."Codigo", p."Nombre"
FROM "Permisos" p
WHERE p."Id" BETWEEN 42 AND 50
ORDER BY p."Id";

SELECT rp."PermisoId", r."Codigo" AS "Rol"
FROM "RolPermisos" rp
INNER JOIN "Roles" r ON r."Id" = rp."RolId"
WHERE rp."PermisoId" BETWEEN 42 AND 50
ORDER BY rp."PermisoId", r."Codigo";
