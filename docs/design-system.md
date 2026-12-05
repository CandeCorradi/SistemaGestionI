# Identidad visual — Mueblería Corradi

Documento de referencia del sistema visual del frontend. Complementa
`AGENTS.md` §3.3/§35 y se aplica a catálogo, showroom, portal del cliente y
panel administrativo.

## Principios

- **Carpintería contemporánea, cálida y profesional.** Superficies crema,
  madera de nogal y verde oliva; terracota solo como acento.
- **Fotografía protagonista en el catálogo.** Tarjetas limpias, imágenes
  grandes, jerarquía tipográfica y poca decoración.
- **Panel compacto y operativo.** Tablas legibles, formularios claros,
  indicadores sobrios y acciones visibles.
- **Sin degradados decorativos, sin azul/violeta de plantilla y sin
  tarjetas excesivamente redondeadas.**
- **Movimiento breve y natural.** Transiciones de 150–480 ms; se respeta
  `prefers-reduced-motion`.

## Paleta

Los tokens viven en `frontend/src/app/globals.css`.

| Rol | Claro | Nocturno |
| --- | --- | --- |
| Fondo general (crema) | `#f3ede2` | `#191713` |
| Superficie / tarjetas | `#fcfaf5` | `#211e19` |
| Superficie secundaria | `#e9e0d0` | `#2a261f` |
| Texto principal | `#2f2a22` | `#efe8db` |
| Títulos (nogal) | `#493324` | `#f0e2cf` |
| Nogal de apoyo | `#5b4030` | `#d8c3a8` |
| Verde oliva (primario) | `#556b48` | `#8fa377` |
| Oliva profundo (hover) | `#3f5135` | `#a6b88f` |
| Terracota (acento) | `#b26045` | `#d18b6f` |
| Terracota suave | `#f2ded3` | `#382722` |
| Ámbar (advertencia) | `#a97a2f` | `#d2a65f` |
| Salvia (información) | `#5f746b` | `#8fa89f` |
| Línea / borde | `#ded3c1` | `#3a342b` |

### Uso

- **Verde oliva:** botones principales, navegación activa, acciones
  destacadas y enlaces.
- **Crema:** fondo general y superficies de sección.
- **Nogal:** títulos, textos importantes, sidebar del panel y detalles
  editoriales.
- **Terracota:** etiquetas, notificaciones, precios de acento y estados de
  atención. No se usa como color dominante.
- **Blanco cálido:** tarjetas, modales, menús y superficies de lectura.

## Tipografía

| Uso | Fuente | Carga |
| --- | --- | --- |
| Títulos y marca | **Manrope** | `next/font/google`, variable `--font-manrope` |
| Textos, formularios, tablas y datos | **Inter** | `next/font/google`, variable `--font-inter` |

Los títulos usan `font-weight` 650–680 y `letter-spacing` negativo leve. Los
datos administrativos usan Inter para mantener legibilidad en tamaños
pequeños.

## Modo claro / nocturno

- El tema se aplica con `data-bs-theme="light|dark"` en `<html>`, por lo que
  **todos** los componentes de Bootstrap 5.3 cambian: formularios, tablas,
  modales, menús, alertas y paginación.
- La paleta nocturna es propia (no una inversión automática): fondo casi
  negro cálido, superficies marrón profundo, oliva claro y terracota suave.
- El botón sol/luna aparece en el encabezado público, portal del cliente,
  panel administrativo y pantallas de acceso (`ThemeToggle`).
- Persistencia: `localStorage["corradi-theme"]`.
- Si no hay preferencia guardada, se usa `prefers-color-scheme`.
- `THEME_SCRIPT` en `frontend/src/lib/theme.ts` se ejecuta antes de la
  hidratación para evitar el destello de tema incorrecto.
- La visibilidad del icono la resuelve CSS a partir de `data-bs-theme`, así
  el primer render no genera diferencias entre servidor y cliente.

### Cómo extender el tema

1. Agregar tokens nuevos en `:root` y en `[data-bs-theme="dark"]`.
2. Mapear el token a la variable de Bootstrap correspondiente
   (`--bs-body-bg`, `--bs-primary-rgb`, `--bs-border-color`, etc.).
3. Usar el token en el componente; evitar colores literales.
4. Verificar contraste en ambos modos y probar formularios, tablas y
   modales, no solo el fondo.

## Componentes y criterios

| Elemento | Criterio |
| --- | --- |
| Bordes | Suaves, discretos (`--corradi-line`) |
| Sombras | Muy sutiles (`--corradi-shadow-sm`) |
| Radios | Botones 7 px, tarjetas 10–14 px; nunca pills decorativas |
| Botones | Simples, sin transformaciones ni efectos exagerados |
| Iconos | Bootstrap Icons lineales y consistentes |
| Tarjetas | Limpias, con jerarquía clara; el catálogo no lleva borde pesado |
| Animaciones | 150–480 ms, respetando movimiento reducido |
| Formularios | Labels visibles, foco oliva y error terracota |
| Tablas | Encabezado en mayúsculas pequeñas, filas compactas y hover cálido |
| Modales | Superficie cálida, borde fino, sombra contenida |
| Menús | Fondo de superficie, borde cálido y radio moderado |

## Catálogo y showroom

- Grilla de 3 columnas en desktop y 2 en móvil.
- Fotografías grandes: catálogo 4:3, showroom 4:5.
- Tarjetas sin borde: la imagen y la tipografía construyen la jerarquía.
- Precio con Manrope, disponibilidad con punto de color y texto breve.
- Filtros simples y visibles; sin paneles laterales recargados.
- Showroom con criterio editorial: materiales, medidas y descripción en
  fichas de lectura.

## Panel administrativo

- Sidebar nogal con estado activo oliva.
- Encabezado compacto y sticky con tema, notificaciones y salida.
- Tablas con padding reducido y tipografía Inter.
- Indicadores con iconos sobre fondos suaves, sin bloques saturados.
- Accesos rápidos con hover de superficie, no con sombras llamativas.
- Formularios y modales reutilizan los mismos tokens que el catálogo.

## Accesibilidad

- Foco visible terracota en controles.
- Contraste de texto revisado en ambos temas.
- El selector de tema tiene `aria-label` y el icono cambia por CSS.
- Las imágenes del storage mantienen su `alt` y un placeholder con
  `role="img"` cuando faltan.
- El estado activo de navegación usa `aria-current="page"`.
- `prefers-reduced-motion` desactiva animaciones.

## Archivos principales

- `frontend/src/app/globals.css` — tokens y estilos de componentes.
- `frontend/src/app/layout.tsx` — fuentes, metadata y script de tema.
- `frontend/src/lib/theme.ts` — clave y script de inicialización.
- `frontend/src/components/theme/theme-toggle.tsx` — botón sol/luna.
- `frontend/src/components/brand/brand.tsx` — marca y símbolo.
- `frontend/src/app/icon.svg` — favicon de la marca.
- `frontend/public/icons/` — iconos PWA 192 y 512.
- `frontend/src/components/ui/` — tarjetas, tablas, formularios, modales.
- `frontend/src/components/layout/` — navegación pública, sidebar y
  encabezados.
