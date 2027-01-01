# DFU-Multiplayer — Backlog & TODO

Este archivo registra las funcionalidades, mejoras estéticas y optimizaciones planificadas para fases posteriores.

---

## 1. Animaciones y Sprites de Jugador

- [x] **Animaciones de Caminar Agachado (Crouch-Walk) y Sentado (Sit):**
  - Generados 204 sprites pixel-art a partir de los archivos reales de `arena2` para los **17 arquetipos de clase/género** (`TEXTURE.399`, `TEXTURE.475`..`TEXTURE.490`) con vistas Frente, Espalda y Costado (espejado Izq/Der): `25-0..25-8` (agachado + ciclo de pasos crouch-walk) y `26-0..26-2` (sentado).
  - Mecánica de sentarse con tecla **`X`** o **`/sit`** (baja suave de cámara local y levantado automático al moverse/saltar/atacar) sincronizada en red vía `MsgPlayerTransform.isSitting` y `NativePlayerPuppet`.

prompt:"La creacion de personajes cuando se quiere hacer en multiplayer, no esta andando
  bien. aparecen las  etapas de cada seccion y cuesta avanzar en las selecciones, uno
  apreta ok para finalizar el personaje y no locrea, retrocede al paso anterior,
  despues de varios intentos se logra crear el personaje.
  
  Al finalizar la creacion de personaje arranca el juego directamente en ese personaje
  y no permite marcar que esta listo para sincronizar con el HOST. Deberia volver al
  lobby.
  
  Tal vez podriamos refactorizar la creacion de personaje con el nuevo estilo del menu
  y asi que sea mas intuitivo y siguiendo la estetica.
  
  Quiero que terminado cada personaje neuvo se retorne al lobby y cuando el DM, vea
  todas las marcas ready, permita lanzar la partida.
  
  Por otro lado, estaria bueno que el DM permita a todos los personajes, nuevos y
  viejos o ya creados. al iniciar una partida o campaña nueva, seleccionar el lugar de
  inicio de cada personaje, individualmente. En las afueras de las ciudades o pueblos
  o que todos salgan del mismo lugar.
  
  Campañas ya iniciadas, simplemente se inicia con los personajes en el ultimo
  guardado de cada uno.
  
  Tenes alguna pregunta al respecto?"

v1.0.0
- [ ] **Menu de DM para crear Histoprias de Rol**
  - Menu de dialogos de NPCs
  - Menu de Spawn de enemigos ampliado a todos los mosntruos y NPCs posibles de DF
  - Menu de teletransporte
  - Menu de Loot mas completo pudiendo elegir items y caracteristicas del item
  - Menu de Quest creator, como crear quest, objetivo, textos, recompensa
  - DM NPC controler, como poseer a un NPC de los que se mueven. DEsde un mosntruo/enemigo a un NPC de ciudad.
  - Menu de eventos
  - Comandos para generar dinero o evitar cobros como personaje. No es parte de la party de los jugadores pero si esta conectado al mismo servidor. 
    Es parte de la party pero con un rol especial de DM.
- [ ] **Chats**
- [ ] **Lenguajes**
- [ ] Modding (climates & Calories)
- [ ] Mods catcher, un sistema de verificacion de mods. El host es el que define la configuracion de los mods, se toma la configuracion de el host y se replica para esa partida.
- [ ] **God fly**
  - Teletransportarse
  - Volar y tener una vista aerea, tambien una vista cenital
- [ ] Mejorar y parametrizar como ver los nombres de los personajes
- [ ] Tutorial de instalacion con los mods

- Refactorizar el menu viejo con la nueva estetica, agregando tambien los controles del DM y el keymap.
v1.1.0
- [ ] **Army Sys**
  - Crear la posibilidad de contratar mercenarios para tener mini ejercitos
  - Sistema de contratacion
  - Mecanica de seguimiento
  - Mecanica de control y ordenes de batalla (listar todas las ordenes de batalla)
  - Sistema de equipos dentro del ejercito (colores/nombres)
  - Mapa de batalla
  - Menu de ejercito
- [ ] Estilo de menus mas lindos estilo pixelart
- [ ] Mejorar el mapa con rutas y trazos, zoom y mas amigable.
- [ ] Crear campamentos
- [ ] Visualizar tiradas
- [ ] Mascotas
---

## 2. Audio & Efectos

- [ ] **Efectos de Hechizos en Tercera Persona:**
  - Replicar partículas y luces de lanzamiento de magia (`EntityEffectManager`) en los avatares remotos cuando disparan o lanzan conjuros.

---

## 3. Optimización & Red

- [ ] **Interpolación de Rotación Suavizada (Head / Pitch Look):**
  - Añadir inclinación vertical o cabeceo a los carteles de nombre y proyectiles en base al pitch del jugador remoto.

---

## 4. Hoja de Ruta de Mods por Tiers de Riesgo

### 🟢 Tier 1 — v1.1.1-TTRPG (Cosméticos, UI, Audio y Cámara: Cliente Puro) — VERIFICADO E INTEGRADO
> **Riesgo Netcode: Cero.** No afectan simulación, física de red ni spawns. Se ejecutan 100% en el cliente local. Ver créditos completos en [MOD_CREDITS.md](MOD_CREDITS.md).

- [x] **Vanilla Enhanced:** Mejora visual preservando el pixel art original (Masked Roads, Snowless Swamps and Jungles, Villagers).
- [x] **Daggerfall Expanded Textures:** Prerrequisito de texturas y assets base.
- [x] **Diverse Weapons:** Modelos y sprites visuales para armas.
- [x] **Real Grass:** Hierba y vegetación procedural en terreno.
- [x] **Dynamic Skies:** Cielos procedurales con nubes, lunas y estrellas.
- [x] **Convenient Questlog:** Interfaz de misiones mejorada y más legible.
- [x] **Daggerstats:** Pantalla de estadísticas detalladas y progreso.
- [x] **Shield Widget:** Icono/widget de escudo equipado en primera persona.
- [x] **Paperdoll Overhaul:** Correcciones a la interfaz visual del inventario/muñeco.
- [x] **Atlas of the Iliac Bay:** Ajustes de nombres y etiquetas en mapas/interfaz.
- [x] **Better Ambience:** Efectos de audio ambiental inmersivo.
- [x] **Drafty Secret Doors:** Pistas de audio (viento) cerca de puertas secretas.
- [x] **Dramatic Deaths:** Animaciones de muerte más orgánicas en clientes.
- [x] **Bloodfall:** Efectos visuales de sangre y partículas de combate.
- [x] **Readied Spellcasting Hands:** Gráficos de manos preparadas al lanzar hechizos.
- [x] **Eye of the Beholder:** Perspectiva de cámara en tercera persona local (`Tier1_Windows`).
- [ ] **Selfie Cam:** Cámara libre para fotos del personaje.
- [x] **Falling Down:** Protección local contra caídas al vacío por bugs de colisión.

---

### 🟡 Tier 2 — v1.1.1-TTRPG (Mundo, Ciudades y Caminos: Geometría Determinista) — VERIFICADO E INTEGRADO
> **Riesgo Netcode: Medio.** Requieren paridad 1:1 en el manifest de red (SHA-256) para evitar que los jugadores caminen sobre paredes o choquen con terreno invisible. Ver créditos completos en [MOD_CREDITS.md](MOD_CREDITS.md).

- [x] **Basic Roads:** Conexión de ciudades y pueblos mediante caminos transitables.
- [x] **Beautiful Cities / Villages of Daggerfall:** Transformación visual y arquitectónica completa de poblados.
- [x] **World of Daggerfall Project:** Campamentos, ruinas, biomas y topografía en la naturaleza.
- [x] **Finding My Religion:** Rediseño interior de templos según su deidad.
- [x] **Windmills of Daggerfall:** Molinos detallados en exteriores.
- [x] **Village of Fishguard:** Nueva aldea costera y mazmorra propia.
- [x] **Fixed Desert Architecture:** Variantes arquitectónicas en regiones desérticas.
- [x] **Fixed Dungeon Exteriors:** Exteriores de mazmorras adaptados a su temática.
- [x] **Seat of the Direnni:** Rediseño histórico y visual de la Torre Direnni.
- [x] **Orsinium Belongs to the Orcs!:** Modificación visual y poblacional de Orsinium.
- [x] **Harvestable Crops (+ DET Harvestable Crops):** Cultivos cosechables en granjas del mapa.
- [x] **Detailed Ships:** Rediseño interior y exterior de embarcaciones.
- [x] **Dependencias y extras Tier 2 verificados:** Location Loader, RMB Resource Pack, Lively Cities, Flat Replacer, New Paintings, DIEP (Families, Rosy's Residences, Rosy's Resources), Elves & Beastfolk (Replaces & Resources).

---

### 🔴 Tier 3 — v0.9.24 (Simulación, Spawns, Supervivencia y Mecánicas Complejas)
> **Riesgo Netcode: Alto.** Requieren componentes de sincronización (`DFUBridgeComponent`), autoridad del Host y/o integración con la suite del DM.

- [x] **Climates & Calories:** Supervivencia, hambre, sed y temperatura (integrado a Fase 18 + provisión dinámica en Equipo Inicial del creador).
- [x] **Daggerfall Enemy Expansion:** 50 enemigos nuevos (integrado al Bestiario/Spawner RTS del DM vía `Mods (DEE)` y `GameObjectHelper.EnemyDict`).
- [x] **Warm Ashes Wilderness Events:** Eventos de asalto y patrullas aleatorias (autoridad del Host vía `GameObjectHelper.CreateEnemy` / `CreateFoeSpawner`).
- [x] **Lives of Raiders:** Batallas y bandidos (autoridad del Host y replicación automática a clientes).
- [x] **Decorator:** Muebles y objetos colocables (sincronizado vía `DFUWorldPropSyncController`).
- [x] **Piece of Chalk:** Marcas de tiza en mazmorras (sincronizado vía `DFUWorldPropSyncController`).
- [x] **Airships:** Naves aéreas pilotables (`Airships.dfmod` + `Airships.txt`, estado sincronizado vía `MsgPlayerTransform.mountState` y badge `[EN AERONAVE]`).
- [x] **Come Sail Away:** Barcos y navegación a vela en tiempo real (estado sincronizado vía `mountState` y badge `[EN BARCO]`).
- [x] **Dragon Rider:** Monturas aéreas (sincronización de estado `mountState` con visual de `Dragonling` volando bajo el jinete en `NativePlayerPuppet` y badge `[EN DRAGÓN]`).
- [x] **Roleplay and Realism Items:** Modificación de loot, pociones y economías de tiendas.
- [x] **Unleveled Loot:** Desactivación de loot escalado (lógica autoritativa).
- [x] **Guaranteed Ingredient Lootdrops:** Fórmulas de botín de ingredientes.
- [x] **Language Skills Overhaul:** Diplomacia y reclutamiento de enemigos pacificados.
- [x] **Skulduggery (+ Skulduggery Fixer):** Habilidades de sigilo, robo y forzado de cerraduras.
- [x] **Killer Instincts:** Tácticas de combate e inteligencia artificial enemiga.
- [x] **Bards and Balladeers:** Facción y mecánicas musicales/actuación (incluyendo `Books` y `QuestPacks/Harbinger451`).
- [x] **Free Rein:** Físicas y control avanzado de caballos (sincronización de montura en `NativePlayerPuppet` con billboard equino y badge `[A CABALLO]`).
- [x] **Arrow Variety:** Flechas con efectos especiales de área/daño.
- [x] **Borrowed Skins (Borrow Skin):** Mod de druida / metamorfosis (`borrowedskins.dfmod`).
- [x] **Astrid's Guide to Necromancy:** Summons y secuaces necrománticos.
- [x] **Astrid's Guide to Vampirism:** Mecánicas ampliadas de vampirismo.
- [x] **Weathermancer:** Control y conjuros meteorológicos (sincronización bidireccional Cliente -> Host -> Todos con guardia anti-eco en `DFUNetworkManager`).
- [x] **Sit and Loiter:** Sentarse e interactuar con mobiliario (integrado con poses de sentado sincronizadas).
- [x] **Paints and Dyes:** Tintes de ropa y armadura.
- [x] **Useful Console Commands:** Comandos de consola útiles para testing y DM.
- [x] **Extras Tier 3 integrados:** **Tome of Battle** (v2.2) y **Monster-University** (v1.0.0).


---

## 5. Plan de Migración Arquitectónica a DFU 1.1.1 (Largo Plazo)

Plan para absorber las mejoras oficiales de Daggerfall Unity 1.1.1 sin desestabilizar el netcode de las 21 fases:

1. **Fase A (Aislamiento de Netcode):** Verificar que los componentes de sincronización (`DFUBridgeComponent`, `DFUNetworkManager`, RPCs y Hooks) tengan límites limpios y desacoplados del código base de DFU.
2. **Fase B (Fork & Rebase en rama experimental):** Crear una rama dedicada (`refactor/dfu-1.1.1-port`) y rebasar sobre la etiqueta oficial `v1.1.1` de DFU.
3. **Fase C (Resolución de Conflictos Core):** Adaptar las inyecciones de red en `PlayerEntity`, `GameManager`, `QuestMachine`, `DaggerfallUI` y el nuevo sistema de localización/CSV de 1.1.1.
4. **Fase D (Testing de Paridad de Fases):** Ejecutar pruebas integrales de las 21 fases de TTRPG y multiplayer para certificar cero regresiones antes de mergear a `master`.
