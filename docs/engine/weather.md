# Weather and motes

Rain, storms, snow, blizzards, and the motes in the air.

## Snow (`Weather`, `SnowRenderer`)

Key 7 toggles snow (rain and snow stop each other); `Weather.Snow` eases like the rain, and `Weather.SnowCover` grows while it snows (full in ~75 s) and melts afterwards (~3 min, faster in rain); both go out with the sky uniforms (`uSnow`, `uSnowCover`). `snowOn(pos, up)` in `SkyRenderer.Glsl` says how much snow lies on a surface: a snow line that starts on the heights and creeps down to the shores as the cover grows, only on up-facing surfaces, in noise drifts; the terrain, grass, tree and object fragment shaders mix their albedo toward `SnowColor` (0.72, 0.75, 0.82; it was 0.9, 0.93, 1.0 until 24 October 2026, blinding by day) with it (not emissive parts). On the mountains `snowCover` also lays snow from `SnowLine` 150 m up (24 October 2026: "in cima alle montagne più alte deve essere innevato"): a ragged edge `SnowRagged` 25 m up or down (cloud noise at 0.004 across, 0.01 up), full `SnowDepth` 30 m higher, and only where the surface faces up enough (`smoothstep(0.5, 0.75, up)`: steep faces stay rock). Shader only: the simulation knows nothing of it. Snow closes the clouds and turns the sky pale blue-grey; `PostProcess.Finish(night, cold)` drains colour toward a cold blue-grey. `SnowRenderer`: 9000 point-sprite flakes, no vertex data, drifting and swaying in a box round the camera, premultiplied blending. `ALONE_SNOW=1` starts with the snow already lying. Pressing 3 twice within `WeatherDoubleTap` (0.4 s) starts a blizzard (`Weather.Blizzard` → `uBlizzard`): up to 22000 flakes (`SnowRenderer` draws a share of its `Count`), larger and blown nearly sideways, the snow settling twice as fast, pale clouds and sky, and a whiteout in `finishColor` that hides the distance within tens of metres (`ALONE_BLIZZARD=1`).

## Storms

Pressing 2 twice quickly starts a storm (`Weather.Storm` → `uStorm`): up to 36000 faster, wind-slanted drops, a darker sky, and lightning every 3–12 s (`Weather.Lightning`, a double flash; `LightningAzimuth`/`LightningSeed` → `uLightningBolt`): the sky, the clouds (`marchClouds`) and the world ambient light up, and `lightningBolt` draws a jagged bolt from the clouds to the horizon (`ALONE_STORM=1`). Auroras hide in storms and blizzards.

## Rain (`Weather`, `RainRenderer`)

Key 6 toggles rain; `Weather.Rain` eases in (~8 s) and out (~12 s) and is published as `SkyRenderer.Rain` → `uRain` with the sky uniforms. It lowers the cloud coverage threshold (overcast, and more cloud shadow), dims the sky toward a glowing indigo, veils the sunlight (×0.55) and thickens the mist (×3.5), hides most motes, and on the water adds ring ripples (`rainRings`, one layer of cells, computed once per pixel for both the normal and the glow) that bend the normal and glow faintly. `RainRenderer` draws 20000 drops with no vertex data (like the motes): very thin camera-facing quads along a slanted fall in a box following the camera, additive, faint uncoloured silver (the user did not want coloured rain), never thinner than ~0.7 px (fainter instead, so they do not flicker); drops appear one by one as the rain thickens; not drawn under water. Keep the magic, cosmic tone in the sky and water (no dull greys), but the drops themselves stay colourless.

## Motes (`MoteRenderer`)

1800 additive point sprites with no vertex data: each derives position, drift and colour from `gl_VertexID`, wrapped in a box that follows the camera; golden sparkles by day, lilac spores at dusk, blinking fireflies at night, fading out when flying high.

The game starts at ten in the morning (`DayCycle.TimeOfDay` = 10/24; the user's wish of 14 October 2026: it used to start at the real local time). `ALONE_TIME` still sets it.
