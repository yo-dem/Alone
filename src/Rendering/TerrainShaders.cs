namespace Alone.Rendering;

/// <summary>
/// GLSL for the world: terrain, grass, trees and objects. They share <see cref="Materials"/>
/// (ground colours, so grass grows exactly where the ground is painted green) and
/// <see cref="Lighting"/> (sun, shadows, point lights, halos, haze and fog), so everything
/// sits in the same light and air, and <see cref="Wind"/>, so plants sway in the same gusts.
/// </summary>
public static class TerrainShaders
{
    /// <summary>Most lights the shaders take at once (the nearest ones are sent).</summary>
    public const int MaxPointLights = 32; // (16 until 3 November 2026: a hamlet has some twenty torches, and those past the nearest few lit nothing; keep MAX_POINT_LIGHTS the same)

    /// <summary>
    /// Wind displacement for something rooted at <c>p</c>: a few travelling waves plus slow gusts
    /// sweeping across the land. Horizontal only.
    /// </summary>
    public const string Wind = """
        vec3 windOffset(vec3 p, float t)
        {
            float gust = 0.55 + 0.45 * sin(t * 0.35 + p.x * 0.045 + p.z * 0.03);
            float wave = sin(t * 1.6 + p.x * 0.35 + p.z * 0.22)
                       + 0.5 * sin(t * 2.7 + p.x * 0.8 - p.z * 0.6)
                       + 0.25 * sin(t * 4.3 - p.x * 1.3 + p.z * 1.1);
            return vec3(0.8, 0.0, 0.5) * wave * gust;
        }
        """;

    /// <summary>
    /// Places a tree vertex: scaled, turned by the instance yaw and moved to the instance position,
    /// then swayed by the wind (more the higher <c>sway</c> is); leaves (sway 1) also shiver.
    /// Shared by the tree shader and the shadow pass, so shadows move with the trees.
    /// </summary>
    public const string TreeTransform = Wind + """
        vec3 treeRotate(vec3 v, float yaw)
        {
            float c = cos(yaw), s = sin(yaw);
            return vec3(c * v.x - s * v.z, v.y, s * v.x + c * v.z);
        }

        // shiver 0 drops the leaves' quick trembling (the shadow pass: it made shadows flicker).
        vec3 treeWorld(vec3 pos, float sway, vec4 instance, float scale, float time, float shiver)
        {
            vec3 world = instance.xyz + treeRotate(pos * scale, instance.w);
            world += windOffset(instance.xyz, time) * 0.1 * sway * scale;
            float leaf = step(0.99, sway) * shiver;
            world += vec3(sin(time * 5.3 + dot(world, vec3(1.7, 2.1, 1.3))), 0.0,
                          cos(time * 4.7 + dot(world, vec3(1.1, 1.9, 2.3)))) * 0.03 * leaf;
            return world;
        }
        """;

    /// <summary>Noise and ground materials; paste after <see cref="SkyRenderer.Hash"/> (or the full sky GLSL, which includes it).</summary>
    private const string Materials = """
        // 2D value noise on a whole-numbered layer of the 3D hash (GroundMaterials.Noise2: keep in sync).
        float noise2(vec2 p, float layer)
        {
            vec2 i = floor(p), f = p - i;
            vec2 u = f * f * (3.0 - 2.0 * f);
            float a = mix(hash13(vec3(i, layer)), hash13(vec3(i + vec2(1, 0), layer)), u.x);
            float b = mix(hash13(vec3(i + vec2(0, 1), layer)), hash13(vec3(i + vec2(1, 1), layer)), u.x);
            return mix(a, b, u.y);
        }

        // The climate (GroundMaterials: TemperatureAt, Desert, Snow): hot in the deserts, cold in the
        // snowy lands, mild in between. Keep in sync.
        const float HotLow = 0.61, HotHigh = 0.69, ColdHigh = 0.39, ColdLow = 0.31;

        float temperature(vec2 xz) { return noise2(xz * 0.0004, 41.0) * 0.75 + noise2(xz * 0.0016, 42.0) * 0.25; }
        float desertWeight(vec2 xz) { return smoothstep(HotLow, HotHigh, temperature(xz)); }
        float snowWeight(vec2 xz) { return smoothstep(ColdHigh, ColdLow, temperature(xz)); }

        // The colour families (indigo, pink and turquoise woods, desert), weights summing to 1, given
        // the desert's and the snowy lands' shares; the snowy lands count as indigo.
        // Mirrored in C# by GroundMaterials.Biome: keep the two in sync.
        vec4 biomeWeightsFor(vec2 xz, float desert, float snow)
        {
            float flavour = noise2(xz * 0.0011, 21.0) * 0.7 + noise2(xz * 0.004, 22.0) * 0.3;
            float pink = smoothstep(0.58, 0.64, flavour), teal = smoothstep(0.47, 0.41, flavour);
            float mild = 1.0 - desert - snow;
            return vec4((1.0 - pink - teal) * mild + snow, pink * mild, teal * mild, desert);
        }

        vec4 biomeWeights(vec2 xz)
        {
            float t = temperature(xz);
            return biomeWeightsFor(xz, smoothstep(HotLow, HotHigh, t), smoothstep(ColdHigh, ColdLow, t));
        }

        // Exact CPU/GPU mirror for colour-island placement and palette selection.
        float grassCellRandom(ivec2 cell, uint salt)
        {
            uint h = uint(cell.x) * 0x8da6b343u ^ uint(cell.y) * 0xd8163841u ^ salt * 0xcb1ab31fu;
            h ^= h >> 16;
            h *= 0x7feb352du;
            h ^= h >> 15;
            h *= 0x846ca68bu;
            h ^= h >> 16;
            return float(h >> 8) * (1.0 / 16777216.0);
        }

        float grassNoise(vec2 p, uint salt)
        {
            ivec2 i = ivec2(floor(p));
            vec2 f = p - vec2(i), u = f * f * (3.0 - 2.0 * f);
            float a = mix(grassCellRandom(i, salt), grassCellRandom(i + ivec2(1, 0), salt), u.x);
            float b = mix(grassCellRandom(i + ivec2(0, 1), salt), grassCellRandom(i + ivec2(1, 1), salt), u.x);
            return mix(a, b, u.y);
        }

        // Hay and green meadows, with isolated cosmic colour islands. Mirrored in C#.
        // (The islands' colour is off for now, the user's choice: GroundMaterials.AccentColour.)
        const float AccentColour = 0.0;
        vec3 grassColorFor(vec2 xz)
        {
            float hue = grassNoise(xz * 0.012, 11u) * 0.75 + grassNoise(xz * 0.04, 12u) * 0.25;
            float shade = grassNoise(xz * 0.09, 13u);
            vec3 hay = mix(vec3(0.41, 0.34, 0.27), vec3(0.52, 0.45, 0.32), grassNoise(xz * 0.025, 14u));
            vec3 c = mix(hay, vec3(0.29, 0.35, 0.23), smoothstep(0.50, 0.60, hue));
            ivec2 cell = ivec2(floor(xz / 160.0));
            float pick = grassCellRandom(cell, 51u);
            vec2 center = (vec2(cell) + 0.3 + 0.4 * vec2(grassCellRandom(cell, 52u), grassCellRandom(cell, 53u))) * 160.0;
            float radius = 26.0 + 18.0 * grassCellRandom(cell, 54u);
            float edge = distance(xz, center) / radius + 0.12 * (hue - 0.5);
            float island = pick < 0.2 ? 0.0 : 1.0 - smoothstep(0.65, 0.94, edge);
            vec3 accent = pick < 0.4 ? vec3(0.34, 0.22, 0.54)
                : pick < 0.6 ? vec3(0.56, 0.20, 0.46)
                : pick < 0.8 ? vec3(0.14, 0.34, 0.38)
                : vec3(0.16, 0.32, 0.58);
            c = mix(c, accent, island * AccentColour);
            return c * (0.85 + 0.3 * shade);
        }

        vec3 grassColor(vec2 xz) { return grassColorFor(xz); }

        // How much of the ground is rock (x, steep slopes) and sand (y, lowlands); the rest is grass.
        // mid: noise2(p.xz * 0.045, 2.0) and desert: desertWeight(p.xz), when already known.
        vec2 rockSandFor(vec3 p, float normalY, float mid, float desert)
        {
            float rockW = smoothstep(0.30, 0.46, 1.0 - normalY + (mid - 0.5) * 0.12);
            // Sand on the shores: from a few metres above the water (TerrainField.WaterLevel = 15) down.
            // ...and over the deserts, frayed at their edges.
            float desertSand = smoothstep(0.25, 0.7, desert + (mid - 0.5) * 0.3);
            float sandW = max(smoothstep(19.5, 14.0, p.y + (mid - 0.5) * 4.0), desertSand) * (1.0 - rockW);
            return vec2(rockW, sandW);
        }

        // Mirrored in GroundMaterials.ShoreDamp; neutral darkening preserves ground/blade hue.
        float shoreDamp(float height) { return 1.0 - smoothstep(15.1, 19.0, height); }

        vec2 rockSand(vec3 p, float normalY) { return rockSandFor(p, normalY, noise2(p.xz * 0.045, 2.0), desertWeight(p.xz)); }

        // The ground map (GroundMap): grass colour (rgb) and the desert's share minus the snowy
        // lands' (a: they never meet), drawn per 2 m around the camera; computed past its edge.
        uniform sampler2D uGroundMap;
        uniform vec2 uGroundMapOrigin;
        uniform float uGroundMapExtent;

        bool inGroundMap(vec2 xz, out vec2 uv)
        {
            uv = (xz - uGroundMapOrigin) / uGroundMapExtent;
            return all(greaterThan(uv, vec2(0.001))) && all(lessThan(uv, vec2(0.999)));
        }

        """;

    /// <summary>
    /// Scene lighting shared by every world fragment shader; paste after <see cref="Materials"/>.
    /// <c>litColor</c> lights an albedo; <c>finishColor</c> adds haze, halos and fog and tone-maps.
    /// </summary>
    private const string Lighting = """
        // The snowy lands' share at xz (from the ground map where it reaches).
        float groundSnow(vec2 xz)
        {
            vec2 uv;
            if (inGroundMap(xz, uv)) return max(-texture(uGroundMap, uv).a, 0.0);
            return snowWeight(xz);
        }

        // How much snow lies on a surface facing `up`: what snowfall has laid (snowOn), in the
        // snowy lands always, in drifts, on everything facing up, and on the mountains from SnowLine up
        // (24 October 2026: "in cima alle montagne più alte deve essere innevato"), with a ragged edge
        // SnowRagged high, fuller over SnowDepth metres, on all but the steepest faces (bare rock).
        const float SnowLine = 150.0, SnowRagged = 25.0, SnowDepth = 30.0;
        float snowCover(vec3 pos, float up)
        {
            float lands = groundSnow(pos.xz);
            float fallen = snowOn(pos, up);
            float peaks = 0.0;
            if (pos.y > SnowLine - SnowRagged)
            {
                float ragged = texture(uCloudNoise, pos * vec3(0.004, 0.01, 0.004)).r;
                peaks = smoothstep(SnowLine + (ragged - 0.5) * SnowRagged * 2.0, SnowLine + SnowDepth + (ragged - 0.5) * SnowRagged * 2.0, pos.y)
                    * smoothstep(0.5, 0.75, up);
            }
            if (lands <= 0.001) return max(fallen, peaks);
            float drift = texture(uCloudNoise, pos * 0.02).r;
            return max(max(fallen, peaks), smoothstep(0.3, 0.7, lands + (drift - 0.5) * 0.35) * smoothstep(0.45, 0.8, up));
        }

        uniform vec3 uCameraPos;
        uniform vec3 uAmbient;
        uniform vec3 uFlash;      // the light of a lightning bolt (none reaches indoors)
        uniform vec3 uLightColor;
        uniform vec3 uLightDir;
        uniform sampler2DShadow uShadowMap;
        uniform mat4 uLightViewProj;
        uniform float uShadowTexel;
        uniform float uShadowBias;
        uniform float uFogStart;
        uniform float uFogEnd;
        uniform float uMistDensity; // soft aerial haze, per metre of distance
        uniform float uVeil;        // far veil toward the sky colour: strength at the view's end (0 = none)
        uniform float uVeilStart;   // where it begins (metres)
        uniform float uUnderwater;  // 1 while the camera is below the water surface

        #define MAX_POINT_LIGHTS 32
        uniform int uPointCount;
        uniform vec3 uPointPos[MAX_POINT_LIGHTS];
        uniform vec3 uPointColor[MAX_POINT_LIGHTS]; // colour times intensity
        uniform float uPointRadius[MAX_POINT_LIGHTS];
        uniform vec3 uPointMin[MAX_POINT_LIGHTS]; // the box a light stays in (WorldScene.CollectLights)
        uniform vec3 uPointMax[MAX_POINT_LIGHTS];

        // 1 = fully lit, 0 = in shadow; 3x3 PCF taps for soft edges, fading out
        // toward the border of the area covered by the shadow map.
        float shadowAt(vec3 pos, vec3 n)
        {
            vec4 lightSpace = uLightViewProj * vec4(pos + n * 0.08, 1.0);
            vec3 p = lightSpace.xyz / lightSpace.w * 0.5 + 0.5;
            float border = max(abs(p.x - 0.5), abs(p.y - 0.5)) * 2.0;
            if (border > 1.0 || p.z > 1.0) return 1.0;
        #ifdef CHEAP
            return mix(texture(uShadowMap, vec3(p.xy, p.z - uShadowBias)), 1.0, smoothstep(0.8, 1.0, border));
        #endif

            // Clear daylight: the hardware 2x2 filter keeps an attached, crisp edge.
            if (uNight < 0.5)
                return mix(texture(uShadowMap, vec3(p.xy, p.z - uShadowBias)), 1.0, smoothstep(0.8, 1.0, border));

            float sum = 0.0;
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
                sum += texture(uShadowMap, vec3(p.xy + vec2(x, y) * uShadowTexel * 3.75, p.z - uShadowBias));
            return mix(sum / 9.0, 1.0, smoothstep(0.8, 1.0, border));
        }

        // A room (the tower's: WorldScene.SetShelter), a world box: inside it the sky's light hardly
        // reaches ("l'interno delle costruzioni deve essere poco illuminato. Sembra che invece sia solo
        // un ambiente in ombra. Soprattutto la notte", 26 October 2026), but by the open door; the sun
        // still comes in where the shadow map lets it (through the doorway), and lanterns count in full.
        uniform vec3 uShelterMin;
        uniform vec3 uShelterMax;   // none when it is no bigger than uShelterMin
        uniform vec3 uShelterDoor;  // the doorway's middle
        uniform float uShelterOpen; // how far the door is open, 0..1
        const float ShelterSky = 0.1; // of the sky's light, deep in the room
        // 0 outside, 1 in the room (its walls' inner faces lie well inside the box, their outer faces out of it).
        float sheltered(vec3 p)
        {
            vec3 inside = min(p - uShelterMin, uShelterMax - p);
            return smoothstep(0.0, 0.15, min(min(inside.x, inside.y), inside.z));
        }
        // How much of the sky's light reaches p.
        float shelterSky(vec3 p)
        {
            float s = sheltered(p);
            if (s <= 0.0) return 1.0;
            float spill = uShelterOpen * 0.6 * exp(-distance(p, uShelterDoor) * 0.8);
            return mix(1.0, ShelterSky + spill, s);
        }

        // Point lights are weaker in daylight, where the sun would drown them out anyway (not in a room).
        float pointLightScale() { return mix(0.35, 1.0, uNight); }

        // (Min over Max: the box turned inside out, the light stays out of it: a torch out of the room behind its wall.)
        bool inLightBox(int i, vec3 pos)
        {
            vec3 low = uPointMin[i], high = uPointMax[i];
            bool inside = all(greaterThan(pos, min(low, high))) && all(lessThan(pos, max(low, high)));
            return inside != (low.x > high.x);
        }

        // Light from lanterns, torches and crystals: smooth falloff to zero at the radius,
        // slightly wrapped so it spills softly over the shapes it touches.
        vec3 pointLighting(vec3 pos, vec3 n)
        {
            vec3 sum = vec3(0.0), brightest = vec3(0.0);
            for (int i = 0; i < uPointCount; i++)
            {
                vec3 toLight = uPointPos[i] - pos;
                float d2 = dot(toLight, toLight), r2 = uPointRadius[i] * uPointRadius[i];
                if (d2 >= r2 || !inLightBox(i, pos)) continue; // out of reach: no light at all
                float d = sqrt(d2);
                float edge = 1.0 - d2 / r2;
                float falloff = edge * edge / (1.0 + d * d * 0.15);
                float facing = max(dot(n, toLight / max(d, 1e-3)) * 0.8 + 0.2, 0.0);
                vec3 one = uPointColor[i] * falloff * facing;
                sum += one;
                if (dot(one, vec3(0.3, 0.59, 0.11)) > dot(brightest, vec3(0.3, 0.59, 0.11))) brightest = one;
            }
            // Lights near one another do not simply add up (2 November 2026, the lantern and a torch in the hands, or the lantern
            // by a skeleton's fire: "la luce si moltiplica troppo, rendendo accecante la scena"): the brightest whole, the others
            // a share, PointOverlap, of theirs.
            const float PointOverlap = 0.3;
            sum = brightest + (sum - brightest) * PointOverlap;
            return sum * mix(pointLightScale(), 1.0, sheltered(pos));
        }

        // Glowing halos in the air around the lights: how close the view ray passes to each one.
        vec3 lightHalos(vec3 ro, vec3 rd, float dist)
        {
            vec3 sum = vec3(0.0), brightest = vec3(0.0);
            for (int i = 0; i < uPointCount; i++)
            {
                vec3 toLight = uPointPos[i] - ro;
                float t = clamp(dot(toLight, rd), 0.0, dist);
                vec3 missed = toLight - rd * t;
                float miss2 = dot(missed, missed);
                // Past 8 m the glow is a few ten-thousandths: skipped, and lowered by its value
                // there so it still fades smoothly to nothing.
                if (miss2 >= 64.0 || !inLightBox(i, ro)) continue;
                float glow = 0.05 / (1.0 + miss2 * 1.2) + 0.06 / (1.0 + miss2 * 30.0) - 0.00067;
                float fade = 1.0 / (1.0 + length(toLight) * 0.04);
                vec3 one = uPointColor[i] * glow * fade;
                sum += one;
                if (dot(one, vec3(0.3, 0.59, 0.11)) > dot(brightest, vec3(0.3, 0.59, 0.11))) brightest = one;
            }
            return (brightest + (sum - brightest) * 0.3) * mix(0.25, 1.0, uNight); // (as pointLighting's PointOverlap)
        }

        // Shade of the clouds drifting between the surface and the sun (or the moon).
        float cloudShadow(vec3 pos)
        {
            float t = ((CloudBottom + CloudTop) * 0.5 - pos.y) / max(uLightDir.y, 0.15);
            float d = cloudDensity(pos + uLightDir * t, false, 1.5);
            return 1.0 - mix(0.45, 0.7, uNight) * smoothstep(0.0, 0.6, d);
        }

        // The sky light a surface facing n picks up (see litColorSky).
        vec3 skyFill(vec3 n) { return skyGradient(normalize(n + vec3(0.0, 0.6, 0.0))); }

        // wrap > 0 lets light bend around soft shapes (foliage, grass) instead of cutting off at 90 degrees.
        // skyLight is skyFill(n) and shadow shadowAt(pos, n), passed in (the grass computes the
        // sky light per vertex, and reuses the shadow).
        vec3 litColorSky(vec3 albedo, vec3 pos, vec3 n, float wrap, vec3 skyLight, float shadow)
        {
            float diffuse = max((dot(n, uLightDir) + wrap) / (1.0 + wrap), 0.0);
            // Sky light: surfaces pick up the colour of the sky they face; generous, so slopes
            // turned away from the sun stay readable and colourful.
            // By day, warm the sky's fill: the bright blue-violet overhead would cool everything down.
            skyLight = mix(skyLight, dot(skyLight, vec3(0.3, 0.59, 0.11)) * vec3(1.15, 0.95, 0.8), 0.5 * (1.0 - uNight));
            vec3 ambient = mix(uAmbient + uFlash * (1.0 - indoors(pos)), skyLight, 0.35) * (0.9 + 0.2 * n.y) * 1.25 * shelterSky(pos);
            vec3 direct = uLightColor * diffuse * shadow * cloudShadow(pos);
            return albedo * (ambient + direct + pointLighting(pos, n));
        }

        vec3 litColor(vec3 albedo, vec3 pos, vec3 n, float wrap)
        {
            return litColorSky(albedo, pos, n, wrap, skyFill(n), shadowAt(pos, n));
        }

        vec3 groundDayColor(vec3 albedo)
        {
            float luma = dot(albedo, vec3(0.3, 0.59, 0.11));
            return mix(vec3(luma), albedo, mix(0.85, 1.0, uNight));
        }

        // Gentle aerial haze with a faint, slowly drifting variation.
        float mist(vec3 ro, vec3 rd, float dist)
        {
        #ifdef CHEAP
            return 1.0 - exp(-uMistDensity * dist);
        #endif
            vec3 p = ro + rd * dist * 0.5;
            // Its density drifts a little, over about a hundred metres (one look-up in the cloud
            // noise: the value noise it was, eight hashes a pixel, was a large share of the water's cost).
            float drift = 0.85 + 0.3 * texture(uCloudNoise, p * 0.0025 + vec3(uTime * 0.005, 0.0, uTime * 0.004)).r;
            return 1.0 - exp(-uMistDensity * dist * drift);
        }

        // cutThrough < 1 lets glowing things shine through the haze and fog. The result is HDR:
        // tone mapping happens in the post-process pass. sky is skyGradient toward the point,
        // passed in (the grass computes it per vertex).
        vec4 finishColorSky(vec3 color, vec3 pos, float cutThrough, vec3 sky)
        {
            vec3 toFragment = pos - uCameraPos;
            float dist = length(toFragment);
            vec3 rd = toFragment / dist;

            // Soft haze: tints distance with the hue of the air but keeps brightness.
            const vec3 luma = vec3(0.3, 0.59, 0.11);
            vec3 airHue = sky / max(dot(sky, luma), 1e-3);
            float brightness = dot(color, luma);
            vec3 hazeTarget = mix(airHue * brightness, vec3(brightness), 0.4);
            color = mix(color, hazeTarget, mist(uCameraPos, rd, dist) * cutThrough);
        #ifndef CHEAP
            color += lightHalos(uCameraPos, rd, dist);
        #endif

            // The far veil: distance melts into the sky's colour.
            color = mix(color, sky, uVeil * smoothstep(uVeilStart, uFogEnd, dist) * cutThrough);

            // Edge fog: only the last stretch before the end of the view fades into the sky.
            float edge = smoothstep(uFogStart, uFogEnd, dist) * cutThrough;
            color = mix(color, sky, edge);

            // A blizzard: blowing snow whites out the distance within a few tens of metres.
            if (uBlizzard > 0.001)
            {
                vec3 whiteout = vec3(0.74, 0.78, 0.86) * mix(1.0, 0.18, uNight);
                color = mix(color, whiteout, (1.0 - exp(-dist * 0.018 * uBlizzard)) * (0.4 + 0.6 * cutThrough));
            }

            // Under water: a deep indigo murk that thickens quickly with distance, lit faintly
            // from above; glowing things still shine through it.
            if (uUnderwater > 0.5)
            {
                vec3 murk = vec3(0.03, 0.06, 0.2) + uAmbient * 0.15 + vec3(0.02, 0.08, 0.12) * (1.0 - uNight);
                color = mix(color * vec3(0.7, 0.9, 1.1), murk, (1.0 - exp(-dist * 0.07)) * (1.0 - 0.5 * (1.0 - cutThrough)));
            }
            return vec4(color, 1.0);
        }

        vec4 finishColor(vec3 color, vec3 pos, float cutThrough)
        {
            return finishColorSky(color, pos, cutThrough, skyGradient(normalize(pos - uCameraPos)));
        }

        // Clear glass (blocks of glass, the seed jar), premultiplied alpha:
        // a faint tint lit like anything else, the sky mirrored more strongly toward the edges
        // (Fresnel), a sharp glint of the sun or moon; `glow` makes it shine and more opaque (the
        // edges of a block, streaks of light, a crystal's tip).
        vec4 glassColor(vec3 pos, vec3 n, vec3 tint, float glow)
        {
            vec3 v = normalize(uCameraPos - pos);
            if (dot(n, v) < 0.0) n = -n; // the far side, seen through the near one
            float facing = clamp(dot(n, v), 0.0, 1.0);
            float fresnel = pow(1.0 - facing, 3.0);
            vec3 mirrored = skyColor(reflect(-v, n), false);
            float glint = pow(max(dot(n, normalize(uLightDir + v)), 0.0), 90.0);
            float alpha = clamp(mix(0.12, 0.7, fresnel) + 0.5 * glow, 0.0, 1.0);
            vec3 body = litColor(tint, pos, n, 0.0) * 0.35;
            vec3 color = body * alpha + mirrored * (0.15 + 0.6 * fresnel) + uLightColor * glint * 2.0
                + tint * glow * mix(0.6, 1.2, uNight);
            // Far away it fades into the fog like everything else.
            float fog = smoothstep(uFogStart, uFogEnd, length(pos - uCameraPos));
            return vec4(color, alpha) * (1.0 - fog);
        }
        """;

    private const string FragmentHeader = "#version 330 core\n" + SkyRenderer.Glsl + IndoorMap.Glsl + Materials + Lighting;

    // ---- Terrain -------------------------------------------------------------------------

    /// <summary>Draws <see cref="GroundMap"/>: per texel, the ground's grass colour (rgb) and the desert's share minus the snowy lands' (a).</summary>
    public const string GroundMapFragment = "#version 330 core\n" + SkyRenderer.Hash + Materials + """

        uniform vec2 uOrigin; // world xz of the map's corner
        uniform float uStep;  // metres per texel

        out vec4 FragColor;

        void main()
        {
            vec2 xz = uOrigin + gl_FragCoord.xy * uStep; // gl_FragCoord is at the texel's centre
            float t = temperature(xz);
            float desert = smoothstep(HotLow, HotHigh, t), snow = smoothstep(ColdHigh, ColdLow, t);
            FragColor = vec4(grassColorFor(xz), desert - snow);
        }
        """;

    public const string TerrainVertex = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in float aSlope; // normal.y of the smooth land: picks the material
        layout(location = 3) in float aAo;    // ambient occlusion (1 everywhere since the land is smooth)

        uniform mat4 uViewProj;

        out vec3 vWorldPos;
        out vec3 vNormal;
        out float vSlope;
        out float vAo;

        void main()
        {
            vWorldPos = aPos;
            vNormal = aNormal;
            vSlope = aSlope;
            vAo = aAo;
            gl_Position = uViewProj * vec4(aPos, 1.0);
        }
        """;

    /// <summary>
    /// Materials are painted from slope and height: grass on gentle ground, warm sandstone with
    /// faint strata on steep flanks, pale sand in the lowlands, and fine grain that fades with distance.
    /// </summary>
    public const string TerrainFragment = FragmentHeader + """

        in vec3 vWorldPos;
        in vec3 vNormal;
        in float vSlope;
        in float vAo;

        uniform float uWaterLevel;
        uniform sampler2D uGroundHay;
        uniform float uGroundHayMetres;
        uniform sampler2D uTrail;    // how worn the ground is along the footpath (TrailMap)
        uniform vec2 uTrailOrigin;   // the map's corner (world xz)
        uniform vec2 uTrailSize;     // and how much it covers (metres)
        // The path's ground: one pale yellow everywhere, greenish here and there in broad patches (darker by
        // 15% since 24 October 2026: at noon it was blinding; it was 0.60, 0.52, 0.34 and 0.50, 0.53, 0.33).
        const vec3 TrailYellow = vec3(0.51, 0.44, 0.29), TrailGreen = vec3(0.43, 0.45, 0.28), TrailDark = vec3(0.7, 0.63, 0.55);
        out vec4 FragColor;

        // Light from the floors under the water: along some of the lines where the floor crosses
        // a half metre of height (contour lines, thin where it is steep, gone where it is flat)
        // light seeps out, as if from cracks; pink, blue or gold, by broad patches, pulsing slowly,
        // broken here and there. Seen from the surface, even through the mirrored sky at night
        // (its light passes through the water: the water's glowBelow), it gives the water depth.
        // (Until 15 October 2026 it lit the rims and walls of the floor's 2 m tiles, when the land
        // was cut into half-metre layers.)
        vec3 rockLight(vec3 p, vec3 n, float dist)
        {
            if (uWaterLevel - p.y < 0.4 || dist > 180.0 || n.y < 0.4) return vec3(0.0);
            float chance = smoothstep(0.55, 0.72, noise2(p.xz * 0.055, 12.0));
            if (chance <= 0.0) return vec3(0.0);
            // How far, across the ground, from the nearest contour line below.
            float over = fract(p.y / 0.5) * 0.5;
            float steep = sqrt(max(1.0 - n.y * n.y, 0.0)) / n.y;
            float across = over / max(steep, 0.02);
            float light = exp(-across / 0.1) * 1.3 + exp(-across / 0.35) * 0.3;
            if (light < 0.01) return vec3(0.0);
            float seep = 0.35 + 0.65 * smoothstep(0.3, 0.7, noise2(vec2(p.x * 1.4 + p.z * 0.9, p.y * 2.0 + p.x * 0.3), 13.0));
            vec3 pink = vec3(1.0, 0.35, 0.75), blue = vec3(0.2, 0.5, 1.0), gold = vec3(1.0, 0.75, 0.25);
            float hue = noise2(p.xz * 0.018, 14.0);
            vec3 tint = hue < 0.4 ? pink : hue < 0.62 ? blue : gold;
            float pulse = 0.75 + 0.25 * sin(uTime * 0.35 + noise2(p.xz * 0.04, 15.0) * 30.0);
            return tint * light * seep * pulse * chance * 1.8 * smoothstep(180.0, 110.0, dist) * mix(0.35, 1.0, uNight);
        }

        // Each noise is computed once and handed to the material functions (they were computed up
        // to four times a pixel: the terrain's shading was mostly noise), and the slow ones come
        // from the ground map where it reaches. sandy: rockSand's y, for glitter.
        // The paving inside the hamlet's walls (3 November 2026, from a picture of a town paved in fans of setts): fans FanCell across
        // on a staggered lattice, each over the ones below it, rings of setts about FanSett deep round its middle, each ring cut into setts
        // about as long, every other ring shifted. Then ("troppo ordinato e troppo poco in rilievo"): the ground warped under it so the rings
        // wander, each fan's setts their own size, each sett its own joint and rounded corners, standing up (gSett, for the light: main).
        // Gives how far into its sett the point is (metres from its edge; under 0 in the joint) and the sett's own hash.
        const float FanCell = 1.5, FanSett = 0.15, SettRise = 0.035;
        float gSett = 0.0; // (how high the sett here stands, 0 to 1: set by terrainAlbedo, read by main for the light)
        vec2 fanSett(vec2 xz)
        {
            xz += 0.5 * (vec2(noise2(xz * 0.45, 63.0), noise2(xz * 0.45 + 17.3, 64.0)) - 0.5);
            vec2 q = xz / FanCell, best = vec2(0.0);
            float row = floor(q.y * 2.0), top = -1e9;
            for (int dj = -1; dj <= 2; dj++)
            {
                float j = row + float(dj), shift = 0.5 * mod(j, 2.0);
                for (int di = -1; di <= 1; di++)
                {
                    vec2 c = vec2(floor(q.x - shift) + float(di) + shift, j * 0.5);
                    if (c.y > top && length(q - c) < 0.75) { top = c.y; best = c; }
                }
            }
            vec2 d = (q - best) * FanCell;
            float size = FanSett * (0.8 + 0.4 * hash13(vec3(best, 65.0)));
            float r = length(d), ring = r / size, k = floor(ring);
            float count = max(floor(6.2832 * (k + 0.5) / (0.9 + 0.5 * hash13(vec3(best, k + 66.0)))), 3.0);
            float around = (atan(d.y, d.x) / 6.2832 + 0.5) * count + hash13(vec3(best, k + 67.0));
            float h = hash13(vec3(best * 7.3 + vec2(k, floor(mod(around, count))) * 0.913, 61.0));
            float jr = min(fract(ring), 1.0 - fract(ring)) * size;
            float ja = min(fract(around), 1.0 - fract(around)) * 6.2832 * max(r, 0.05) / count;
            return vec2(jr * ja * inversesqrt(jr * jr + ja * ja + 1e-6) - (0.006 + 0.02 * fract(h * 17.31)), h);
        }

        vec3 terrainAlbedo(vec3 p, float slope, float dist, out float sandy)
        {
            vec2 xz = p.xz;
            vec2 uv;
            float desert;
            vec3 grass;
            if (inGroundMap(xz, uv))
            {
                vec4 ground = texture(uGroundMap, uv);
                grass = ground.rgb;
                desert = max(ground.a, 0.0);
            }
            else
            {
                float t = temperature(xz);
                desert = smoothstep(HotLow, HotHigh, t);
                grass = grassColorFor(xz);
            }
            float broad = noise2(xz * 0.0035, 0.0);
            float mid = noise2(xz * 0.045, 2.0);
            // Fine grain in three octaves, fading out with distance where it would only shimmer
            // (and not computed at all past that).
            float fine = 0.5;
            if (dist < 140.0)
            {
                float grain = noise2(xz * 0.7, 3.0) * 0.5 + noise2(xz * 2.9, 4.0) * 0.3 + noise2(xz * 9.0, 5.0) * 0.2;
                fine = mix(grain, 0.5, smoothstep(30.0, 140.0, dist));
            }

            float strata = 0.5 + 0.5 * sin(p.y * 0.45 + mid * 6.0 + broad * 4.0);
            vec3 rock = mix(vec3(0.30, 0.23, 0.36), vec3(0.46, 0.35, 0.50), 0.5 + (strata - 0.5) * 0.45);
            vec3 sand = vec3(0.62, 0.48, 0.68);
            // Desert sand is warmer, peach and gold under the violet sky, with faint wind ripples.
            float ripples = 0.5 + 0.5 * sin(dot(xz, vec2(0.9, 0.45)) + mid * 9.0);
            sand = mix(sand, vec3(0.78, 0.56, 0.52) * (0.93 + 0.07 * ripples * smoothstep(80.0, 20.0, dist)), desert);

            vec2 w = rockSandFor(p, slope, mid, desert);
            sandy = w.y;
            vec3 albedo = mix(mix(grass, sand, w.y), rock, w.x);
            // Damp shore soil keeps its hue but is darker, with softer pressed-down fibres.
            float damp = shoreDamp(p.y);
            albedo *= 1.0 - 0.32 * damp;
            if (slope > 0.6 && dist < 45.0)
            {
                float detail = texture(uGroundHay, xz / uGroundHayMetres).r * 255.0 / 128.0 - 1.0;
                // Texture the bare shore and dry sand too; rocks retain their own strata.
                float strength = mix(1.0, 0.35, w.y) * mix(1.0, 0.45, damp) * (1.0 - w.x);
                albedo *= 1.0 + detail * strength * (1.0 - smoothstep(15.0, 45.0, dist));
            }
            // The footpath: a set pale yellow, greenish in some patches (the user's choice, from how
            // its start looked in the meadow's colour: no longer taken from the land round it), with
            // the land's hay fibres drawn strongly over it in dark and light streaks (a flat earth
            // colour looked like chocolate, a photograph did not please at all, a darkened brown neither).
            vec2 trailUv = (xz - uTrailOrigin) / uTrailSize;
            if (all(greaterThanEqual(trailUv, vec2(0.0))) && all(lessThan(trailUv, vec2(1.0))))
            {
                vec4 trail = texture(uTrail, trailUv);
                float worn = trail.r;
                // Far away it fades a little into the land, but stays in sight.
                float far = mix(1.0, 0.55, smoothstep(30.0, 150.0, dist));
                if (worn > 0.0)
                {
                    float onPath = smoothstep(0.0, 1.0, worn);
                    vec3 ground = mix(TrailYellow, TrailGreen, smoothstep(0.55, 0.7, noise2(xz * 0.03, 16.0)));
                    // Nearer a building, a darker, browner earth fading out into the pale yard (TrailMap's green).
                    ground = mix(ground, ground * TrailDark, smoothstep(0.0, 1.0, trail.g));
                    albedo = mix(albedo, ground * (0.9 + 0.2 * mid), onPath * far);
                    // The hay fibres in two layers (the second turned and larger), far stronger than
                    // on the land, kept farther: dark streaks and light ones.
                    float weave = (texture(uGroundHay, xz / (uGroundHayMetres * 0.6)).r * 0.6
                                 + texture(uGroundHay, mat2(0.6, 0.8, -0.8, 0.6) * xz / (uGroundHayMetres * 1.1)).r * 0.4) * 255.0 / 128.0 - 1.0;
                    albedo *= max(1.0 + weave * 1.4 * onPath * (1.0 - smoothstep(50.0, 120.0, dist)), 0.25);
                }
                // The bare earth round the paving (TrailMap's alpha): brown, mossy green in places, with a little of the hay's fibres.
                if (trail.a > 0.01)
                {
                    vec3 earth = mix(vec3(0.24, 0.17, 0.1), vec3(0.17, 0.2, 0.08), smoothstep(0.45, 0.75, noise2(xz * 0.35, 68.0)));
                    earth *= 0.85 + 0.3 * noise2(xz * 2.3, 69.0);
                    float fibres = texture(uGroundHay, xz / (uGroundHayMetres * 0.6)).r * 255.0 / 128.0 - 1.0;
                    earth *= max(1.0 + fibres * 0.5 * (1.0 - smoothstep(30.0, 80.0, dist)), 0.4);
                    albedo = mix(albedo, earth, smoothstep(0.0, 1.0, trail.a) * far);
                }
                // The paving (TrailMap's blue): grey setts, each its own size, shade and stain (earth-brown or mossy), lighter on top, set
                // in a joint of earth and moss; where it thins out the setts go one by one and the meadow shows between them, and even where it
                // is whole one in eight is gone, its earth showing. Far off, their mean colour.
                float paved = trail.b;
                if (paved > 0.02)
                {
                    const vec3 Sett = vec3(0.36, 0.355, 0.34);
                    vec3 joint = mix(vec3(0.15, 0.11, 0.07), vec3(0.1, 0.13, 0.05), noise2(xz * 0.9, 66.0));
                    float near = 1.0 - smoothstep(40.0, 70.0, dist), here = smoothstep(0.2, 0.75, paved);
                    vec3 stones = mix(Sett * 0.78, joint, 0.3);
                    if (near > 0.0)
                    {
                        vec2 sett = fanSett(xz);
                        float h = sett.y, laid = step(fract(h * 53.7), here * 1.15 - 0.13);
                        vec3 stain = mix(vec3(1.0), vec3(1.07, 0.96, 0.8), smoothstep(0.55, 1.0, fract(h * 7.13)))
                                   * mix(vec3(1.0), vec3(0.88, 1.0, 0.82), smoothstep(0.7, 1.0, fract(h * 3.71)));
                        float up = smoothstep(0.0, 0.04, sett.x);
                        vec3 stone = mix(joint, Sett * stain * (0.68 + 0.45 * fract(h * 11.3)) * (0.85 + 0.2 * up), smoothstep(-0.004, 0.006, sett.x));
                        vec3 gone = mix(albedo, joint * 1.4, 0.7);
                        stones = mix(stones, laid > 0.5 ? stone : gone, near);
                        here = mix(here, laid > 0.5 ? 1.0 : 0.8 * here, near);
                        gSett = laid * up * near;
                    }
                    albedo = mix(albedo, stones, here);
                }
            }
            return albedo * (0.75 + 0.5 * fine);
        }

        // Glitter: a few tiny grains that catch the light and twinkle, thickest on sand, brightest at
        // night. Which cells hold a grain, and each grain's own pace and phase, come from different
        // hashes: taken from the same one, the grains (all with nearly the same hash) blinked together.
        vec3 glitter(vec3 p, vec3 n, float sandy, float dist)
        {
            if (dist > 70.0 || n.y < 0.5) return vec3(0.0);
            vec3 cell = floor(p * 5.0);
            float h = hash13(cell);
            if (h < 0.997 - sandy * 0.003) return vec3(0.0);
            float r = length(fract(p * 5.0) - 0.5);
            float pace = 0.7 + 1.8 * hash13(cell + 11.7), phase = 6.2832 * hash13(cell - 23.1);
            float twinkle = pow(max(0.5 + 0.5 * sin(uTime * pace + phase), 0.0), 6.0);
            vec3 tint = mix(vec3(0.5, 0.9, 1.0), vec3(0.9, 0.6, 1.0), hash13(cell + 5.0));
            return tint * smoothstep(0.4, 0.0, r) * twinkle * mix(1.0, 2.5, uNight) * smoothstep(70.0, 30.0, dist);
        }

        void main()
        {
            vec3 n = normalize(vNormal);
            float dist = length(vWorldPos - uCameraPos);
            // Seen from above through more than DeepEnough metres of water, the land is not worth
            // shading: the water fades what lies under it to its own deep colour (exp(-0.14 t):
            // under 2% of it is left), and the deep lake floors cost as much as the water itself.
            // Only the light seeping from the rocks is kept: the water lets glowing things through
            // much farther (exp(-0.06 t)).
            const float WaterSurface = 14.8, DeepEnough = 30.0; // TerrainField.WaterLevel
            if (uUnderwater < 0.5 && vWorldPos.y < WaterSurface)
            {
                float through = dist * (WaterSurface - vWorldPos.y) / max(uCameraPos.y - vWorldPos.y, 1e-3);
                if (through > DeepEnough)
                {
                    vec3 deep = vec3(0.03, 0.02, 0.08) + uAmbient * 0.1;
                    if (through < 70.0) deep += rockLight(vWorldPos, n, dist); // (past that, under 2% of it too)
                    FragColor = vec4(deep, 1.0);
                    return;
                }
            }
            float sandy;
            vec3 albedo = terrainAlbedo(vWorldPos, vSlope, dist, sandy);
            // The setts stand up (gSett): the normal bent by how their height changes across the pixel (bump mapping from the screen's
            // derivatives, no tangents needed), near only.
            {
                float h = gSett * SettRise * (1.0 - smoothstep(15.0, 30.0, dist));
                vec3 dpx = dFdx(vWorldPos), dpy = dFdy(vWorldPos), r1 = cross(dpy, n), r2 = cross(n, dpx);
                float det = dot(dpx, r1);
                n = normalize(abs(det) * n - sign(det) * (dFdx(h) * r1 + dFdy(h) * r2));
            }
            albedo = mix(albedo, SnowColor, snowCover(vWorldPos, n.y)) * vAo;
            // Sown ground looks watered: darker and a touch cooler on the tile's top, drying as the grass grows.
            albedo *= mix(vec3(1.0), vec3(0.42, 0.40, 0.48), wetGround(vWorldPos) * step(0.7, n.y));
            albedo = groundDayColor(albedo);
            vec3 color = litColor(albedo, vWorldPos, n, 0.0) + glitter(vWorldPos, n, sandy, dist);
            color += rockLight(vWorldPos, n, dist);
            FragColor = finishColor(color, vWorldPos, 1.0);
        }
        """;

    // ---- Grass ---------------------------------------------------------------------------

    /// <summary>
    /// One instance per blade; colour and grass coverage are worked out on the CPU (GroundMaterials).
    /// Blades thin out with distance (each survivor gets wider) and vanish past <c>uGrassRadius</c>.
    /// </summary>
    public const string GrassVertex = "#version 330 core\n" + Wind + SkyRenderer.SkyGradient + """

        layout(location = 1) in vec4 aBase;  // root position, bend
        layout(location = 2) in vec4 aShape; // facing angle, height, thinning key, colour variation
        layout(location = 3) in vec3 aColor; // ground grass colour at the root
        layout(location = 4) in vec4 aDetail; // species + variety, flexibility, initial growth, growth/second

        uniform mat4 uViewProj;
        uniform vec3 uCameraPos;
        uniform float uGrassRadius;
        uniform float uTime;
        uniform float uGrowthElapsed;
        uniform int uInteractorCount;
        uniform int uPlayerInteractor; // the first interactors are the player and the trail it left
        uniform vec3 uInteractors[16]; // feet; only actors touching this sector are sent
        uniform float uInteractionRadii[16];
        uniform float uInteractionStrength[16]; // 1, or less where the trail is fading
        uniform int uBladeVertices; // 7, 5 or 3: fewer segments for far blades (GrassRenderer.Draw)

        out vec3 vWorldPos;
        out vec3 vNormal;
        out vec3 vColor;
        out float vTip;
        out vec3 vSkyFill; // the sky light of the blade's face (turned toward the camera) and
        out vec3 vFogSky;  // the sky toward the vertex, for the fog: per vertex, as they vary slowly

        void main()
        {
            // The blade as a triangle strip: pairs of vertices across it (x -1 and 1) climbing in
            // equal steps, and the tip (x 0, y 1) last.
            int segments = (uBladeVertices - 1) / 2;
            vec2 blade = gl_VertexID == uBladeVertices - 1
                ? vec2(0.0, 1.0)
                : vec2((gl_VertexID & 1) == 0 ? -1.0 : 1.0, float(gl_VertexID / 2) / float(segments));
            vec3 root = aBase.xyz;
            float dist = distance(root.xz, uCameraPos.xz);
            // The grass is dense: thin it out soon, the survivors growing wider to keep the ground covered.
            // GrassRenderer.Draw uses the same formula to skip the blades no tile could keep.
            float keep = mix(1.0, 0.07, smoothstep(8.0, uGrassRadius * 0.85, dist));

            vWorldPos = root;
            vNormal = vec3(0.0, 1.0, 0.0);
            vColor = vec3(0.0);
            vTip = 0.0;
            vSkyFill = vFogSky = vec3(0.0);
            if (aShape.z > keep || dist > uGrassRadius)
            {
                gl_Position = vec4(2.0, 2.0, 2.0, 1.0); // outside the clip volume: dropped
                return;
            }

            // Collapse rows continuously before changing topology: 7 -> 5 -> 3 vertices.
            // At the switch the extra rows are duplicates, so both strips draw the same surface.
            float t = blade.y;
            if (uBladeVertices == 7 && t > 0.0 && t < 1.0)
                t = mix(t, 0.5, smoothstep(10.0, 16.0, dist));
            else if (uBladeVertices == 5 && t < 1.0)
                t *= 1.0 - smoothstep(26.0, 34.0, dist);
            float growth = clamp(aDetail.z + aDetail.w * uGrowthElapsed, 0.0, 1.0);
            float growing = smoothstep(aShape.z / 1.2, aShape.z / 1.2 + 0.08, growth);
            // Each tuft shrinks before being culled; no whole-height popping or inverted smoothstep.
            float thinning = smoothstep(aShape.z, aShape.z + 0.05, keep);
            float edge = 1.0 - smoothstep(uGrassRadius * 0.88, uGrassRadius, dist);
            float height = aShape.y * (0.2 + 0.8 * growth) * growing * thinning * edge;
            // 0: established meadow blades; 1: broad basal fans; 2: fine curled tussocks.
            float species = floor(aDetail.x);
            float variety = fract(aDetail.x);
            vec3 facing = vec3(cos(aShape.x), 0.0, sin(aShape.x));
            vec3 across = vec3(-facing.z, 0.0, facing.x);
            // Taller blades are also broader, so tall grass reads as thick stalks, not threads.
            // Thin, broad and arching leaves share a strip, with continuous shape variation.
            float broad = smoothstep(0.3, 0.7, variety);
            float arch = smoothstep(0.7, 1.0, variety);
            float width = 0.03 * (1.0 - t * mix(0.9, 0.72, broad)) * mix(0.7, 1.15, broad)
                        * min(inversesqrt(keep), 3.2) * clamp(aShape.y / 0.5, 1.0, 2.6)
                        * growing * thinning * edge;
            float flexibility = aDetail.y * mix(0.65, 1.0, clamp(aShape.y / 1.7, 0.0, 1.0));
            // Keep the shared gust direction; height and stiffness change the individual response.
            vec3 wind = windOffset(root, uTime) * (0.16 + 0.12 * flexibility);
            vec3 lean = facing * (0.15 + aBase.w * 0.45 + arch * 0.18) * height + wind * height;
            float rise = t;
            if (species > 0.5)
            {
                if (species < 1.5)
                {
                    // Broad leaves widen above a narrow base, arch low and spread from one crown.
                    width *= 2.3 * (0.18 + 3.0 * t * (1.0 - t));
                    rise = t * (1.0 - 0.62 * t);
                    lean += facing * height * (0.65 + variety * 0.25);
                }
                else
                {
                    // Fine leaves stand higher, with a recurved tip and a sideways curl.
                    width *= 0.48;
                    rise = t * (1.0 - (0.2 + variety * 0.15) * t * t);
                    lean += across * height * (variety - 0.5) * 0.7;
                }
            }
            vec3 push = vec3(0.0);
            float pressed = 0.0;
            float playerPressed = 0.0;
            for (int i = 0; i < uInteractorCount; i++)
            {
                vec2 delta = root.xz - uInteractors[i].xz;
                float d = length(delta);
                float contact = (1.0 - smoothstep(0.0, uInteractionRadii[i], d))
                              * (1.0 - smoothstep(0.5, 1.5, abs(root.y - uInteractors[i].y)))
                              * uInteractionStrength[i];
                // (The player parts the grass more widely than a chicken does.)
                push.xz += delta / max(d, 0.1) * contact * (i < uPlayerInteractor ? 1.0 : 0.65);
                pressed = max(pressed, contact);
                if (i < uPlayerInteractor) playerPressed = max(playerPressed, contact);
            }
            // Several actors can overlap: bound their combined push and the sector's culling margin.
            push /= max(1.0, length(push) / 1.2);
            float curve = t * t;
            vec3 pos = root + across * blade.x * width
                     + vec3(0.0, height * rise * (1.0 - max(pressed * 0.4, playerPressed * 0.9) * t), 0.0)
                     + (lean + push * min(height, 1.2)) * curve;

            // Roots match the ground, tips are lighter and sometimes sun-bleached.
            vec3 tip = aColor * mix(1.2, 1.35, aShape.w);
            vColor = mix(aColor * 0.9, tip, t);
            vNormal = normalize(facing * 0.6 + vec3(0.0, 0.8, 0.0));
            if (species > 0.5 && species < 1.5)
                vNormal = normalize(facing * (0.35 - 0.55 * t) + vec3(0.0, 0.95, 0.0));
            vWorldPos = pos;
            vTip = t;
            // The same turn toward the camera as the fragment shader's, for the sky light.
            vec3 n = vNormal;
            if (dot(n.xz, uCameraPos.xz - pos.xz) < 0.0) n.xz = -n.xz;
            vSkyFill = skyGradient(normalize(n + vec3(0.0, 0.6, 0.0)));
            vFogSky = skyGradient(normalize(pos - uCameraPos));
            gl_Position = uViewProj * vec4(pos, 1.0);
        }
        """;

    /// <summary>Grass uses the cheap lighting path: one shadow tap, no haze noise, no halos (see Lighting).</summary>
    public const string GrassFragment = "#version 330 core\n#define CHEAP\n" + SkyRenderer.Glsl + IndoorMap.Glsl + Materials + Lighting + """

        in vec3 vWorldPos;
        in vec3 vNormal;
        in vec3 vColor;
        in float vTip;
        in vec3 vSkyFill;
        in vec3 vFogSky;

        out vec4 FragColor;

        void main()
        {
            vec3 toCamera = uCameraPos - vWorldPos;
            vec3 n = normalize(vNormal);
            // Blades are seen from both sides: turn the normal toward the camera, but keep it pointing up.
            if (dot(n.xz, toCamera.xz) < 0.0) n.xz = -n.xz;
            vec3 albedo = mix(vColor, SnowColor, snowCover(vWorldPos, 1.0) * 0.85);
            albedo = groundDayColor(albedo);
            float shadow = shadowAt(vWorldPos, n);
            vec3 color = litColorSky(albedo, vWorldPos, n, 0.6, vSkyFill, shadow);
            // Sunlight shining through the blades when looking toward the sun.
            vec3 rd = normalize(-toCamera);
            float through = pow(max(dot(rd, uLightDir), 0.0), 3.0) * vTip;
            color += vColor * uLightColor * through * 0.6 * shadow;
            FragColor = finishColorSky(color, vWorldPos, 1.0, vFogSky);
        }
        """;

    // ---- Trees ---------------------------------------------------------------------------

    public const string TreeVertex = "#version 330 core\n" + TreeTransform + """

        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in float aEmissive;
        layout(location = 4) in float aSway;     // 0 at the foot of the trunk .. 1 on the leaves
        layout(location = 5) in vec4 aInstance;  // position, yaw
        layout(location = 6) in float aScale;
        layout(location = 7) in vec3 aStem;      // the foot of the vertex's stem (x, z in the mesh) and how far it follows the stem pushed over (TreeModels.Stems); zero for what does not bend

        uniform mat4 uViewProj;
        uniform float uTime;
        uniform float uFloat; // 1 for what floats on the water (lotus): it rides the swell
        uniform float uBend;  // 1 for flowers and reeds: they lean away from who walks through them
        uniform vec3 uWalker; // the player's feet
        uniform vec4 uPath[16]; // where the player just walked, and how far what was pushed over there is still down (1 to 0)
        uniform int uPathCount;
        uniform float uPathSwing[16]; // the same places for what springs back (flowers): a sway that dies away, about nothing
        uniform float uSpring; // 1 for flowers (uPathSwing), 0 for reeds (the strength in uPath)
        uniform vec3 uCameraPos;
        uniform float uWaterLevel;
        uniform sampler2D uSeaFloor;
        uniform vec2 uSeaFloorOrigin;
        uniform float uSeaFloorExtent;

        out vec3 vWorldPos;
        out vec3 vNormal;
        out vec3 vColor;
        out float vEmissive;
        out float vFoliage;

        """ + WaterSwell + """

        void main()
        {
            vec3 world = treeWorld(aPos, aSway, aInstance, aScale, uTime, 1.0);
            if (uBend > 0.5 && aStem.z > 0.0)
            {
                // A stem the walker touches turns round its own foot, away from the walker: the
                // higher up the further (it curves: the mesh has joints along it, TreeModels.Jointed),
                // keeping its length, and what grows on it (leaves, the flower) turns with it whole
                // (TreeModels.Stems gives each vertex its stem's foot and its share of the turn).
                // Not before it is reached, and it takes a moment to rise again: the places just
                // walked on (uPath) still hold it down.
                vec3 foot = aInstance.xyz + treeRotate(vec3(aStem.x, 0.0, aStem.y) * aScale, aInstance.w);
                vec2 away = foot.xz - uWalker.xz;
                if (dot(away, away) < 196.0)
                {
                    float d = length(away);
                    vec2 push = away / max(d, 0.1) * (1.0 - smoothstep(0.15, 0.6, d)) * (1.0 - smoothstep(0.5, 1.5, abs(foot.y - uWalker.y)));
                    for (int i = 0; i < uPathCount; i++)
                    {
                        vec2 from = foot.xz - uPath[i].xz;
                        float gap = length(from);
                        push += from / max(gap, 0.1) * (1.0 - smoothstep(0.15, 0.6, gap)) * (1.0 - smoothstep(0.5, 1.5, abs(foot.y - uPath[i].y))) * mix(uPath[i].w, uPathSwing[i], uSpring);
                    }
                    float pressed = length(push);
                    if (pressed > 0.001)
                    {
                        vec2 dir = push / pressed;
                        float angle = min(pressed, 1.0) * 0.7 * aStem.z;
                        float c = cos(angle), s = sin(angle);
                        vec3 rel = world - foot;
                        float along = dot(rel.xz, dir);
                        rel.xz += dir * (along * c + rel.y * s - along);
                        rel.y = rel.y * c - along * s;
                        world = foot + rel;
                    }
                }
            }
            if (uFloat > 0.5)
            {
                // Rise and fall with the water under it, tilted with its slope (as WaterVertex lifts the water).
                vec3 s = swell(aInstance.xz) * swellFade(aInstance.xz - uCameraPos.xz);
                vec2 local = world.xz - aInstance.xz;
                world.y += s.z + dot(local, s.xy);
            }
            vWorldPos = world;
            vNormal = treeRotate(aNormal, aInstance.w);
            vColor = aColor;
            vEmissive = aEmissive;
            vFoliage = step(0.99, aSway);
            gl_Position = uViewProj * vec4(world, 1.0);
        }
        """;

    public const string TreeFragment = FragmentHeader + """

        in vec3 vWorldPos;
        in vec3 vNormal;
        in vec3 vColor;
        in float vEmissive;
        in float vFoliage;

        out vec4 FragColor;

        void main()
        {
            vec3 n = normalize(vNormal);
            vec3 rd = normalize(vWorldPos - uCameraPos);
            vec3 albedo = mix(vColor, SnowColor, snowCover(vWorldPos, n.y) * (1.0 - vEmissive));
            vec3 color = litColor(albedo, vWorldPos, n, vFoliage * 0.5);
            // Foliage glows at the edges against the sun, and takes a soft rim of sky colour.
            color += vColor * uLightColor * pow(max(dot(rd, uLightDir), 0.0), 4.0) * 0.5 * vFoliage;
            color += skyColor(n, false) * pow(1.0 - max(dot(n, -rd), 0.0), 3.0) * 0.18 * vFoliage;
            // Glowing orbs shine with their own colour, brighter at night.
            color = mix(color, vColor * mix(1.5, 2.4, uNight), vEmissive);
            FragColor = finishColor(color, vWorldPos, 1.0 - 0.8 * vEmissive);
        }
        """;

    // ---- Water ---------------------------------------------------------------------------

    /// <summary>
    /// The swell, shared by the water's vertex shader (which lifts the surface with it) and its
    /// fragment shader (whose normal follows it): SwellCount long waves from SwellLongest metres
    /// down, fanned a little around the wind, at the deep-water speed for their length, with sharp
    /// crests and broad troughs (exp(sin - 1)). Lower in the shallows (from the SeaFloorMap), though
    /// never flat, so the water laps up and down the shores. Needs uTime, uWaterLevel,
    /// uCameraPos and the uSeaFloor uniforms declared before it.
    /// </summary>
    private const string WaterSwell = """
        // The wind's direction over the water, the same as the grass's (windOffset).
        const vec2 WindDir = vec2(0.848, 0.530);

        const int SwellCount = 4;
        const float SwellLongest = 11.0, SwellSteep = 0.22;

        float swellScale(vec2 p)
        {
            vec2 uv = (p - uSeaFloorOrigin) / uSeaFloorExtent;
            float inMap = smoothstep(0.0, 0.08, min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y)));
            float depth = uWaterLevel - textureLod(uSeaFloor, uv, 0.0).r;
            return mix(1.0, mix(0.35, 1.0, smoothstep(0.0, 2.5, depth)), inMap);
        }

        // The swell's slope (xy) and height above the water level (z).
        vec3 swell(vec2 p)
        {
            vec3 sum = vec3(0.0);
            float wavelength = SwellLongest;
            for (int i = 0; i < SwellCount; i++)
            {
                float h = fract(sin(float(i) * 41.17 + 3.1) * 43758.547);
                float angle = (h - 0.5) * 1.0;
                vec2 dir = mat2(cos(angle), sin(angle), -sin(angle), cos(angle)) * WindDir;
                float k = 6.2832 / wavelength;
                float theta = dot(dir, p) * k - sqrt(9.81 * k) * uTime + h * 40.0;
                float e = exp(sin(theta) - 1.0);
                // (0.47 centres it: exp(sin - 1) averages about that.)
                sum.z += SwellSteep / k * (e - 0.47);
                sum.xy += dir * SwellSteep * cos(theta) * e;
                wavelength *= 0.68;
            }
            return sum * swellScale(p);
        }

        // How much of the swell the drawn water shows at an offset from the camera: none far away,
        // where the grid is coarse and the waves too small to see, nor right round the camera
        // when it is at the water level (swimming), so crests never sweep across the eye.
        float swellFade(vec2 offset)
        {
            float d = length(offset);
            return smoothstep(240.0, 120.0, d)
                 * mix(1.0, smoothstep(0.5, 3.0, d), smoothstep(0.8, 0.2, abs(uCameraPos.y - uWaterLevel)));
        }
        """;

    /// <summary>
    /// The water's surface: a grid of rings round the camera (<c>aOffset</c> in metres, see
    /// <see cref="WaterRenderer"/>) lifted by the swell, which fades out far away, where the grid
    /// is coarse and the waves too small to see, and right round the camera when it is at the
    /// water level (swimming), so crests never sweep across the eye.
    /// </summary>
    public const string WaterVertex = """
        #version 330 core
        layout(location = 0) in vec2 aOffset;

        uniform mat4 uViewProj;
        uniform vec3 uCameraPos;
        uniform float uWaterLevel;
        uniform float uTime;
        uniform sampler2D uSeaFloor;
        uniform vec2 uSeaFloorOrigin;
        uniform float uSeaFloorExtent;

        out vec3 vWorldPos;
        out float vSwell;

        """ + WaterSwell + """

        void main()
        {
            vec2 xz = uCameraPos.xz + aOffset;
            float height = swell(xz).z * swellFade(aOffset);
            vec3 p = vec3(xz.x, uWaterLevel + height, xz.y);
            vWorldPos = p;
            vSwell = height;
            gl_Position = uViewProj * vec4(p, 1.0);
        }
        """;

    /// <summary>
    /// Water: normals from the swell and the wind waves, the sky (galaxy and stars included) reflected
    /// with Fresnel, the scene beneath seen through it (from a snapshot) and absorbed with depth,
    /// a glittering path toward the sun or moon, and bioluminescence: soft drifting clouds of
    /// plankton light breathing toward the shore, a gentle line along the shore and the odd sparkle.
    /// </summary>
    public const string WaterFragment = FragmentHeader + SkyRenderer.LayersGlsl + """

        in vec3 vWorldPos;
        in float vSwell;

        uniform sampler2D uUnderColor; // the scene before the water was drawn
        uniform sampler2D uSeaFloor;   // smooth land height around the camera (SeaFloorMap)
        uniform vec2 uSeaFloorOrigin;
        uniform float uSeaFloorExtent;
        uniform float uWaterLevel;
        uniform sampler2D uUnderDepth;
        uniform vec2 uScreenSize;
        uniform float uNear;
        uniform float uFar;
        // The small waves round the player (RippleSim): heights over RippleExtent metres from
        // uRippleOrigin, a cell RippleCell wide.
        uniform sampler2D uRipples;
        uniform vec2 uRippleOrigin;
        const float RippleExtent = 64.0, RippleCell = 0.125; // RippleSim.Extent, Cell

        out vec4 FragColor;

        """ + WaterSwell + """

        // Window depth to view-space distance (System.Numerics projection: NDC depth in [0, 1]).
        float viewDepth(float windowDepth)
        {
            float z = windowDepth * 2.0 - 1.0;
            return uFar * uNear / (uFar - z * (uFar - uNear));
        }

        // Gusts: patches of rougher water drifting downwind (~3 m/s) over calmer, glassier water.
        // Returns how hard the wind blows there, 0.25 (calm) to ~1.4.
        float gusts(vec2 p)
        {
            float a = texture(uCloudNoise, vec3(p * 0.012 - WindDir * uTime * 0.036, 0.42)).r;
            float b = texture(uCloudNoise, vec3(p * 0.03 - WindDir * uTime * 0.07, 0.58)).r;
            return mix(0.25, 1.4, smoothstep(0.38, 0.68, a * 0.7 + b * 0.3));
        }

        const int WaveCount = 10;
        // Each wave's direction, wave number (2 pi / length: from 3.5 m, each 0.68 times the last),
        // deep-water speed (sqrt(g k)), phase, steepness, and how much it reacts to the gusts; and
        // for each, the roughness the waves from it on add once too fine to draw (the sums of
        // steep^2, steep^2 gust, steep^2 gust^2 from it to the last, so a gust's roughness is
        // 0.5 (x + 2 (g - 1) y + (g - 1)^2 z)). Worked out once (they were computed with sin, cos
        // and sqrt for every wave of every pixel).
        const vec2 WaveDir[WaveCount] = vec2[WaveCount](vec2(0.464553, 0.885547), vec2(0.405694, 0.914011), vec2(0.578350, 0.815791), vec2(0.860445, 0.509548), vec2(0.988651, 0.150241), vec2(0.290677, 0.956823), vec2(0.348289, 0.937390), vec2(0.953517, 0.301347), vec2(0.592995, 0.805208), vec2(0.495537, 0.868589));
        const float WaveK[WaveCount] = float[WaveCount](1.795196, 2.639994, 3.882344, 5.709329, 8.396072, 12.347165, 18.157596, 26.702347, 39.268157, 57.747290);
        const float WaveOmega[WaveCount] = float[WaveCount](4.196531, 5.089041, 6.171369, 7.483884, 9.075542, 11.005712, 13.346386, 16.184870, 19.627038, 23.801280);
        const float WavePhase[WaveCount] = float[WaveCount](32.448657, 33.987296, 29.305742, 19.436682, 10.404997, 36.876778, 35.445954, 14.058940, 28.880583, 31.617523);
        const float WaveSteep[WaveCount] = float[WaveCount](0.045000, 0.049444, 0.053889, 0.058333, 0.062778, 0.067222, 0.071667, 0.076111, 0.080556, 0.085000);
        const float WaveGust[WaveCount] = float[WaveCount](0.500000, 0.555556, 0.611111, 0.666667, 0.722222, 0.777778, 0.833333, 0.888889, 0.944444, 1.000000);
        const vec3 WaveRoughRest[WaveCount] = vec3[WaveCount](vec3(0.043880, 0.035558, 0.029804), vec3(0.041855, 0.034545, 0.029298), vec3(0.039410, 0.033187, 0.028543), vec3(0.036506, 0.031413, 0.027459), vec3(0.033103, 0.029144, 0.025946), vec3(0.029162, 0.026298, 0.023891), vec3(0.024643, 0.022783, 0.021157), vec3(0.019507, 0.018503, 0.017590), vec3(0.013714, 0.013354, 0.013013), vec3(0.007225, 0.007225, 0.007225));

        // Wind waves: WaveCount travelling waves from 3.5 metres down to a few centimetres,
        // fanned out around the wind's direction, each running at the deep-water speed for its
        // length with sharp crests and broad troughs (exp(sin)). Returns the surface slope (xy)
        // and, in z, the variance of the slope of the waves too fine for the pixel, which are left
        // out (they would only shimmer) and turned into roughness instead. The waves run from the
        // longest down, so once one is under two pixels the rest are all roughness, added at once
        // from WaveRoughRest: far water computes only its few long waves.
        vec3 windWaves(vec2 p, float footprint, float gust)
        {
            vec3 sum = vec3(0.0);
            float g = gust - 1.0;
            float perPixel = 1.0 / max(footprint, 1e-4);
            for (int i = 0; i < WaveCount; i++)
            {
                float pixels = 6.2831853 / WaveK[i] * perPixel; // the wave's length in pixels
                if (pixels < 2.0)
                {
                    vec3 rest = WaveRoughRest[i];
                    sum.z += 0.5 * (rest.x + 2.0 * g * rest.y + g * g * rest.z);
                    break;
                }
                // Steeper short waves, and those react most to the gusts (long ones only half).
                float steep = WaveSteep[i] * (1.0 + g * WaveGust[i]);
                float theta = dot(WaveDir[i], p) * WaveK[i] - WaveOmega[i] * uTime + WavePhase[i];
                // exp(sin - 1): sharp crests; its slope is steep * cos * exp(sin - 1).
                float slope = steep * cos(theta) * exp(sin(theta) - 1.0);
                // Fade a wave out as it gets shorter than ~4 pixels, its slope going into roughness.
                float keep = smoothstep(2.0, 4.0, pixels);
                sum.xy += WaveDir[i] * slope * keep;
                sum.z += steep * steep * 0.5 * (1.0 - keep);
            }
            return sum;
        }

        // Rain rings: in each cell of a fine grid a drop lands now and then, and a ring spreads and
        // fades. Returns the slope the rings add (xy) and how bright their crests glow (z).
        vec3 rainRings(vec2 p)
        {
            // One layer of cells (a denser grid instead of two layers: a quarter of the work).
            vec3 sum = vec3(0.0);
            vec2 q = p * 2.2;
            vec2 cell = floor(q);
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                vec2 id = cell + vec2(x, y);
                float h = hash13(vec3(id, 31.0));
                float age = fract(uTime * (0.7 + 0.5 * h) + h * 7.0);
                vec2 center = id + vec2(fract(h * 17.31), fract(h * 91.7));
                vec2 off = q - center;
                float r = length(off);
                float ringR = age * 0.6;
                float k = (r - ringR) * 22.0; // (no pow of a negative base: NaN on some GPUs)
                float wave = exp(-k * k) * (1.0 - age) * (1.0 - age);
                sum.xy += off / max(r, 1e-3) * wave;
                sum.z += wave;
            }
            return sum;
        }

        // The surface normal, and in w its roughness (0 glassy .. 1): the slope of the waves too
        // fine to draw, so far water turns satin and sheeny instead of a flat mirror.
        vec4 waterNormal(vec2 p, float dist, vec3 rings)
        {
            vec2 fw = fwidth(p);
            float footprint = max(fw.x, fw.y);
            float gust = gusts(p);
            vec3 w = windWaves(p, footprint, gust);
            w.xy += swell(p).xy;
            vec3 n = vec3(-w.x, 1.0, -w.y);
            n.xz += rings.xy * 0.25 * uRain * smoothstep(60.0, 20.0, dist);
            // Rain roughens the whole surface.
            float rough = clamp(sqrt(w.z) * 4.0 + uRain * 0.3, 0.0, 1.0);
            return vec4(normalize(n), rough);
        }

        // The slope of the small waves round the player (the swimmer's wake, rings round the reeds,
        // lotus and blocks), from the simulation's height field; finer than a few pixels
        // (`footprint`: metres per pixel) they fade out, as they would only shimmer.
        vec2 rippleSlope(vec2 p, float footprint)
        {
            float visible = smoothstep(2.0, 5.0, 3.0 * RippleCell / max(footprint, 1e-4));
            if (visible <= 0.0) return vec2(0.0);
            vec2 uv = (p - uRippleOrigin) / RippleExtent;
            if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) return vec2(0.0);
            const float e = RippleCell / RippleExtent;
            float hx = texture(uRipples, uv + vec2(e, 0.0)).r - texture(uRipples, uv - vec2(e, 0.0)).r;
            float hz = texture(uRipples, uv + vec2(0.0, e)).r - texture(uRipples, uv - vec2(0.0, e)).r;
            return vec2(hx, hz) / (2.0 * RippleCell) * visible;
        }

        // Foam as small white patches broken into bubbles, `amount` 0..1+: the thinner it is the
        // fewer bubbles stay, so it breaks up as it fades away. The bubbles churn slowly.
        float foamBubbles(vec2 p, float amount)
        {
            float bubbles = texture(uCloudNoise, vec3(p * 0.9, 0.33 + uTime * 0.01)).r * 0.65
                          + texture(uCloudNoise, vec3(p * 2.7, 0.77 + uTime * 0.006)).r * 0.35;
            return smoothstep(0.62 - amount * 0.35, 0.7 - amount * 0.35, bubbles) * min(amount * 2.5, 1.0);
        }

        // The foam a swimmer leaves (the simulation's blue).
        float rippleFoam(vec2 p)
        {
            vec2 uv = (p - uRippleOrigin) / RippleExtent;
            if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) return 0.0;
            return texture(uRipples, uv).b;
        }

        // The swash: waves running up the shore and drawing back. Every ShoreWavePeriod seconds
        // (each stretch of shore at its own time) a wave rushes in from ShoreFoamDepth, its front a
        // crisp white line, and leaves a sheet of foam behind it; then the sheet draws back slowly,
        // thinning into patches and fading, until the next wave. Densest at the waterline, where
        // the wave breaks. Returns how white the water is there (0..1).
        const float ShoreFoamDepth = 2.0; // (the banks drop steeply: the water at the visible edge is often a metre deep)
        const float ShoreWavePeriod = 6.0, ShoreRushIn = 0.3; // the share of the period it takes to rush in
        float shoreFoam(vec2 p, float depth, float crest)
        {
            if (depth > ShoreFoamDepth) return 0.0;
            float along = texture(uCloudNoise, vec3(p * 0.02, 0.21)).r;
            float phase = fract(uTime / ShoreWavePeriod + along * 3.0);
            // How far out the water's edge (the foam's outer border) is now, as a depth: rushing in
            // fast, then drawing back slowly.
            float rush = phase < ShoreRushIn ? phase / ShoreRushIn : 1.0;
            float back = phase < ShoreRushIn ? 0.0 : (phase - ShoreRushIn) / (1.0 - ShoreRushIn);
            float front = ShoreFoamDepth * (1.0 - rush);         // the front running in
            float edge = mix(0.0, ShoreFoamDepth * 0.8, back);    // where the sheet has drawn back to... from the shore out
            // Foam lies between the shore and the front while it comes in, then from the drawn-back
            // edge to the shore, thinning.
            float sheet = phase < ShoreRushIn ? 1.0 - smoothstep(front - 0.05, front + 0.15, depth)
                                              : smoothstep(edge + 0.4, edge, depth) * (1.0 - back * 0.85);
            float line = phase < ShoreRushIn ? exp(-(depth - front) * (depth - front) / 0.08) : 0.0;
            float atShore = mix(0.45, 1.0, exp(-depth * 1.6));
            float amount = max(sheet * atShore, line) * (0.85 + 0.3 * crest);
            if (amount < 0.03) return 0.0;
            // Broken into soft patches, more so as it draws back (one gentle noise look-up).
            float patches = texture(uCloudNoise, vec3(p * 0.7 + vec2(back * 0.3), 0.45)).r;
            return min(amount * 1.3, 1.0) * smoothstep(0.2 + 0.45 * back, 0.4 + 0.45 * back, patches + line * 0.6) * 0.95;
        }

        // The primordial soup: broad patches of light in the water, pink, indigo and red, that
        // slowly flow, swirl, stretch, merge and part (domain-warped noise, its warp drifting),
        // grainy like glowing plankton, brighter at night.
        vec3 soupPalette(float hue)
        {
            const vec3 hues[6] = vec3[6](vec3(1.0, 0.3, 0.8), vec3(1.0, 0.15, 0.25), vec3(1.0, 0.65, 0.15),
                                         vec3(0.15, 0.9, 1.0), vec3(0.3, 0.25, 1.0), vec3(0.75, 0.25, 1.0));
            // (Never out of the array, even for a NaN, which fails every comparison: the card stopped on a register out of range, 31 October 2026.)
            float x = hue >= 0.0 && hue < 1.0 ? hue * 6.0 : 0.0;
            int i = clamp(int(floor(x)), 0, 5);
            float f = smoothstep(0.0, 1.0, x - floor(x));
            return mix(hues[i], hues[(i + 1) % 6], f);
        }

        vec3 soup(vec2 p)
        {
            // (Read from the noise's blurred mip levels: broad soft masses, no fine marbling.)
            vec2 q = p * 0.009;
            vec2 warp = vec2(textureLod(uCloudNoise, vec3(q * 0.8 + vec2(uTime * 0.004, 0.0), 0.13), 3.0).r,
                             textureLod(uCloudNoise, vec3(q * 0.8 + vec2(0.0, -uTime * 0.0035), 0.47), 3.0).r) - 0.5;
            vec2 flow = q + warp * 2.4 + vec2(uTime * 0.0025, -uTime * 0.0018);
            float body = textureLod(uCloudNoise, vec3(flow, 0.71), 2.5).r * 0.8 + textureLod(uCloudNoise, vec3(flow * 2.3 - warp, 0.29), 2.0).r * 0.2;
            float patches = smoothstep(0.44, 0.6, body);
            if (patches <= 0.0) return vec3(0.0);
            // Colour: its own slow warped noise, run round a ring of vivid hues (pink, red, gold,
            // cyan, indigo, violet), drifting, so every patch has its own and they blend where they
            // meet. (The blurred noise varies little: stretched so the whole ring comes out.)
            float hue = textureLod(uCloudNoise, vec3(flow * 0.7 + warp * 0.8 + 3.1, 0.88), 2.5).r;
            hue = fract(hue * 4.0 + uTime * 0.004);
            vec3 tint = soupPalette(hue);
            float grain = 0.5 + 1.0 * texture(uCloudNoise, vec3(p * 0.6 + warp * 2.0, 0.55 + uTime * 0.002)).r;
            // Soft and even over the patches; the strong light only in narrow streaks winding
            // through them (where the noise crosses a level), never in whole bright areas.
            float streak = exp(-(body - 0.62) * (body - 0.62) / (0.012 * 0.012)) * smoothstep(0.44, 0.52, body);
            return tint * (patches * 0.55 * grain + streak * 1.4);
        }

        void main()
        {
            vec2 uv = gl_FragCoord.xy / uScreenSize;
            vec3 toFragment = vWorldPos - uCameraPos;
            float dist = length(toFragment);
            vec3 rd = toFragment / dist;
            // Rain rings, computed once for both the ripples and their glow.
            vec3 rings = uRain > 0.01 && dist < 60.0 ? rainRings(vWorldPos.xz) : vec3(0.0);
            vec4 surfaceNormal = waterNormal(vWorldPos.xz, dist, rings);
            // The rings (near only) bend the surface fully, also in the night mirror below.
            vec2 fwRipple = fwidth(vWorldPos.xz);
            vec2 rip = dist < 40.0 && uUnderwater < 0.5 ? rippleSlope(vWorldPos.xz, max(fwRipple.x, fwRipple.y)) : vec2(0.0);
            vec3 waves = surfaceNormal.xyz;
            vec3 n = normalize(waves - vec3(rip.x, 0.0, rip.y));
            float rough = surfaceNormal.w;

            // How much water the view ray crosses before hitting the bottom, and how deep it is there.
            float surface = viewDepth(gl_FragCoord.z);
            float thickness = max(viewDepth(texture(uUnderDepth, uv).r) - surface, 0.0);
            float depth = thickness * max(-rd.y, 0.05);

            // The real depth of the water here (from the sea floor map; past its edge, the depth the
            // view ray measures).
            vec2 mapUv = (vWorldPos.xz - uSeaFloorOrigin) / uSeaFloorExtent;
            float inMap = smoothstep(0.0, 0.08, min(min(mapUv.x, mapUv.y), min(1.0 - mapUv.x, 1.0 - mapUv.y)));
            float seaDepth = uWaterLevel - texture(uSeaFloor, mapUv).r;
            float waterDepth = mix(depth, max(seaDepth, 0.0), inMap);

            // Refraction: the scene beneath, bent by the ripples (unless that would pick up something
            // in front of the water) and fading into deep indigo. The fading goes by the smooth depth
            // where it is known (the layered floor's steps made the shallows a grid of tints), and
            // even the shallows bend what they show a little, softening the tiles' edges.
            vec2 bentUv = uv + n.xz * (0.012 + 0.023 * clamp(thickness * 0.3, 0.0, 1.0));
            if (viewDepth(texture(uUnderDepth, bentUv).r) < surface) bentUv = uv;
            vec3 under = texture(uUnderColor, bentUv).rgb;
            vec3 deep = vec3(0.03, 0.015, 0.1) + uAmbient * 0.12;
            float through = mix(thickness, waterDepth / max(-rd.y, 0.05), inMap);
            // (Clear enough that the floor shows through the mirror.)
            vec3 refracted = mix(under, deep, 1.0 - exp(-through * 0.14));
            // The shallows are a little milky (stirred sand), so the layered floor's steps show
            // softly through them instead of as a sharp staircase.
            vec3 milk = mix(vec3(0.55, 0.62, 0.78), vec3(0.08, 0.1, 0.22), uNight) * (0.6 + 0.4 * uAmbient.b);
            refracted = mix(refracted, milk, 0.72 * smoothstep(0.0, 0.25, waterDepth) * smoothstep(5.0, 2.0, waterDepth) * inMap);

            // Reflection of the whole sky, galaxy and stars included. At night (mirror) the water is
            // a mirror of the sky: the galaxy, the stars and the moon are seen in it, whole. The
            // reflection then follows the waves only a 25th as much (they barely ripple the image
            // instead of breaking it up), and at least MirrorReflectance of the sky is reflected
            // even looking straight down (dark water, really: the bottom is unlit at night). By day
            // the water is a softer mirror (DayReflectance, the waves followed 30%), so the sky is
            // seen in it and the rings round things and the wake show by day too.
            const float MirrorReflectance = 0.8, DayReflectance = 0.35;
            float mirror = smoothstep(0.2, 0.8, uNight);
            float follow = mix(0.3, 0.04, mirror);
            vec3 nr = normalize(vec3(waves.x * follow - rip.x, 1.0, waves.z * follow - rip.y));
            vec3 r = reflect(rd, nr);
            // Rough water, on average, mirrors the sky a little higher than glassy water would.
            r.y = max(abs(r.y), rough * 0.12 * (1.0 - mirror));
            r = normalize(r);
            // (and less of it at grazing angles, where the tiny waves' backs face the viewer).
            float fresnel = 0.02 + 0.98 * pow(1.0 - max(dot(nr, -rd), 0.0), 5.0) * (1.0 - 0.35 * rough * (1.0 - mirror));
            float physicalFresnel = fresnel;
            fresnel = mix(mix(DayReflectance, MirrorReflectance, mirror), 1.0, fresnel);
            // Capped by day, so the sun-lit sky reflected in every ripple does not wash out into
            // white; the night mirror keeps the moon and the galaxy's core bright. Shooting stars
            // are drawn wider in it, or the least ripple would break their hair-thin trail away.
            gStreakSharpness = 4e4;
            vec3 color = mix(refracted, min(mirroredSky(r), vec3(mix(1.6, 6.0, mirror))), fresnel);
            gStreakSharpness = 3e5;
            // What glows under the water (the crystal outcrops on the floor, their light on it)
            // shines through the mirror as real water would let it, dimmed by the water it crosses,
            // so the lake has depths under the mirrored sky.
            vec3 glowBelow = max(under - vec3(0.45), vec3(0.0)) * exp(-thickness * 0.06);
            color += glowBelow * (1.0 - physicalFresnel) * mix(0.6, 1.3, mirror);
            if (uUnderwater > 0.5)
            {
                // Seen from below: the bright, rippled sky through the surface, fading at grazing
                // angles into the silvery mirror of total internal reflection.
                vec3 up = mirroredSky(normalize(vec3(rd.x, abs(rd.y) * 1.5, rd.z)));
                color = mix(vec3(0.08, 0.12, 0.3), min(up, vec3(1.5)) * 0.8, smoothstep(0.05, 0.4, abs(rd.y)));
            }

            // Rain rings glow faintly, as if each drop woke the bioluminescence.
            if (uRain > 0.01 && dist < 60.0)
                color += mix(vec3(0.3, 0.8, 1.0), vec3(0.8, 0.45, 1.0), 0.5 + 0.5 * sin(vWorldPos.x * 0.3 + vWorldPos.z * 0.2))
                    * rings.z * 0.12 * uRain * mix(0.6, 1.5, uNight) * smoothstep(60.0, 20.0, dist);

            // Light through the crests: looking toward the sun or moon, the thin water at the top of
            // each swell glows turquoise, lit from behind; at night the crests glow faintly by
            // themselves, as if the swell stirred the bioluminescence.
            float crest = clamp(vSwell / 0.12, 0.0, 1.0);
            float against = pow(clamp(dot(normalize(rd.xz + 1e-5), normalize(uLightDir.xz + 1e-5)), 0.0, 1.0), 3.0);
            // (Faint under the moon: it lit the night lake in bands.)
            color += vec3(0.25, 0.8, 0.95) * uLightColor * crest * crest * against * (1.0 - fresnel) * 0.6 * mix(1.0, 0.3, uNight);

            // A glittering path toward the sun or the moon.
            // (By day from the full waves, so the sun still glitters in a broad path; at night from
            // the mirror's calmer surface.)
            float toLight = max(dot(reflect(rd, normalize(mix(n, nr, mirror))), uLightDir), 0.0);
            // (Softer under the moon, whose glints would otherwise flood the rippled water.)
            // On rough water the sharp glints widen into a broad, dimmer sheen.
            float sharpness = mix(400.0, 60.0, rough);
            // (Not in the night mirror: the moon is mirrored whole, and its glint was a bright dot
            // in the middle of it.)
            color += uLightColor * (pow(toLight, sharpness) * mix(8.0, 2.0, uNight) * mix(1.0, 0.35, rough) * (1.0 - mirror)
                                  + pow(toLight, mix(40.0, 12.0, rough)) * mix(0.35, 0.12, uNight) * mix(1.0, 0.4, mirror));

            // Bioluminescence, meant to be watched for a long time: soft clouds of glowing plankton,
            // sparse, drifting very slowly, out in the open water, away from the shores (offshore:
            // by the real depth), and never right in front of the viewer, so someone standing on
            // the shore to watch the lake is not dazzled. They breathe in slow waves of light rolling toward the shore (~14 s), and the
            // swell carries the light, brighter on its crests. Within the clouds, faint filaments.
            float cloudA = texture(uCloudNoise, vec3(vWorldPos.xz * 0.015 + vec2(uTime * 0.0025, uTime * 0.0012), 0.9)).r;
            float cloudB = texture(uCloudNoise, vec3(vWorldPos.xz * 0.05 - vec2(uTime * 0.004, -uTime * 0.003), 0.62)).r;
            float plankton = smoothstep(0.45, 0.8, cloudA * 0.65 + cloudB * 0.35);
            float offshore = smoothstep(1.0, 4.0, waterDepth) * smoothstep(6.0, 18.0, dist);
            float breathe = 0.6 + 0.4 * sin(uTime * 0.45 - waterDepth * 1.2 + cloudA * 3.0);
            float carried = 0.7 + 0.6 * crest;
            float filament = pow(max(1.0 - abs(cloudB - 0.5) * 2.0, 0.0), 14.0) * plankton;
            vec3 planktonColor = mix(vec3(0.2, 0.75, 1.0), vec3(0.45, 0.5, 1.0), smoothstep(0.3, 0.7, cloudB));
            vec3 glow = planktonColor * (plankton * 0.55 + filament * 0.3) * breathe * carried * offshore;
            // A soft line of light where the water laps the sand, slowly coming and going.
            float shore = exp(-waterDepth * 8.0) * (0.65 + 0.35 * sin(uTime * 0.7 + vWorldPos.x * 0.15 + vWorldPos.z * 0.1));
            glow += vec3(0.25, 0.65, 1.0) * shore * 0.07;
            glow += vec3(0.3, 0.85, 1.0) * crest * crest * crest * 0.25 * uNight;
            // Now and then a sparkle, like a star fallen in the water, slowly waxing and waning.
            vec2 cell = floor(vWorldPos.xz * 3.0);
            float h = hash13(vec3(cell, 11.0));
            if (h > 0.996 && dist < 90.0)
            {
                float sparkle = smoothstep(0.35, 0.0, length(fract(vWorldPos.xz * 3.0) - 0.5));
                float wax = smoothstep(0.55, 1.0, 0.5 + 0.5 * sin(uTime * 0.9 + h * 70.0));
                glow += mix(vec3(0.6, 0.9, 1.0), vec3(1.0, 0.7, 1.0), hash13(vec3(cell, 3.0)))
                      * sparkle * wax * 1.2 * smoothstep(90.0, 40.0, dist);
            }
            // Foam left behind a swimmer, and where the waves break on the shore: white by day, a
            // softer moonlit white at night.
            if (uUnderwater < 0.5 && dist < 150.0)
            {
                float white = shoreFoam(vWorldPos.xz, waterDepth, crest) * smoothstep(150.0, 90.0, dist);
                if (dist < 40.0)
                {
                    float swum = rippleFoam(vWorldPos.xz);
                    if (swum > 0.02) white = max(white, foamBubbles(vWorldPos.xz, swum) * 0.85);
                }
                if (white > 0.0) color = mix(color, mix(vec3(1.0, 0.97, 1.0), vec3(0.45, 0.5, 0.75), uNight), white);
            }

            // (At night, softer: the mirrored sky is the show.)
            color += glow * mix(0.45, 1.0, uNight) * mix(1.0, 0.5, mirror);
            // The primordial soup of light, brightest at night, fading far away (where it would
            // only be a haze).
            if (uUnderwater < 0.5 && dist < 400.0)
            {
                // Never brighter than SoupCap (its hue kept), so it cannot dazzle.
                const float SoupCap = 0.9;
                // (Away from the shores and from the viewer, like the plankton: offshore.)
                vec3 light = soup(vWorldPos.xz) * mix(0.4, 1.2, uNight) * smoothstep(400.0, 200.0, dist) * offshore;
                float peak = max(max(light.r, light.g), light.b);
                color += light * min(1.0, SoupCap / max(peak, 1e-4));
            }

            FragColor = finishColor(min(color, vec3(8.0)), vWorldPos, 1.0);
        }
        """;

    // ---- Creatures -----------------------------------------------------------------------

    /// <summary>
    /// Butterflies (kind 0) flap both wings up together, birds (1) beat them up and down, fish (2)
    /// and deep fish (3) swing their tail. Butterflies and fish glow in a hue picked by their phase; birds are dark
    /// silhouettes by day that light up pale blue at night.
    /// </summary>
    public const string CreatureVertex = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aColor;
        layout(location = 2) in float aEmissive;
        layout(location = 3) in float aAnim;
        layout(location = 4) in vec4 aInstance; // position, heading
        layout(location = 5) in vec2 aExtra;    // scale, phase

        uniform mat4 uViewProj;
        uniform float uTime;
        uniform float uNight;
        uniform int uKind;

        out vec3 vWorldPos;
        out vec3 vColor;
        out float vEmissive;

        void main()
        {
            vec3 p = aPos;
            float t = uTime + aExtra.y;
            if (uKind == 0 && aAnim != 0.0)
            {
                float fold = 0.15 + 1.15 * abs(sin(t * 13.0));
                p = vec3(p.x, abs(p.z) * sin(fold), p.z * cos(fold));
            }
            else if (uKind == 1 && aAnim != 0.0)
            {
                float beat = sin(t * 4.5) * 0.6 + 0.1;
                p = vec3(p.x, abs(p.z) * sin(beat), p.z * cos(beat));
            }
            else if (uKind == 2)
            {
                p.z += sin(t * 9.0 - p.x * 9.0) * 0.08 * aAnim;
                // The side fins flutter (fins carry aColor.g = 1, and how far out toward the tip in b).
                if (aColor.g > 0.5 && abs(aPos.z) > 0.06) p.y += sin(t * 14.0 + aPos.x * 20.0) * 0.025 * aColor.b;
            }
            else if (uKind == 3)
            {
                p.z += sin(t * 5.0 - p.x * 7.0) * 0.1 * aAnim; // slower, deeper strokes
            }

            float c = cos(aInstance.w), s = sin(aInstance.w);
            p *= aExtra.x;
            vec3 world = aInstance.xyz + vec3(c * p.x - s * p.z, p.y, s * p.x + c * p.z);

            vec3 hue = mix(vec3(0.35, 0.9, 1.0), vec3(0.95, 0.5, 1.0), fract(aExtra.y * 0.37));
            if (uKind == 3)
            {
                // Deep fish: one of four glows per school (Creatures gives a school phases in one band of 20).
                float k = fract(floor(aExtra.y / 20.0) * 0.618);
                hue = k < 0.25 ? vec3(0.3, 1.0, 0.9) : k < 0.5 ? vec3(0.55, 0.45, 1.0) : k < 0.75 ? vec3(1.0, 0.4, 0.8) : vec3(1.0, 0.8, 0.4);
            }
            if (uKind == 1)
            {
                vColor = mix(vec3(0.06, 0.04, 0.12), vec3(0.55, 0.75, 1.0), uNight);
                vEmissive = aEmissive * uNight;
            }
            else if (uKind == 2)
            {
                // Surface fish: a silvery body with a touch of the glow hue, and fins of one colour
                // per fish (red, violet, yellow, orange, cyan or magenta), paler toward their tips.
                float k = fract(aExtra.y * 0.618);
                vec3 fin = k < 0.17 ? vec3(1.0, 0.18, 0.22) : k < 0.33 ? vec3(0.6, 0.25, 1.0) : k < 0.5 ? vec3(1.0, 0.85, 0.2)
                         : k < 0.67 ? vec3(1.0, 0.5, 0.12) : k < 0.83 ? vec3(0.2, 0.9, 1.0) : vec3(1.0, 0.3, 0.8);
                vec3 body = mix(vec3(0.75, 0.85, 1.0), hue, 0.35);
                vColor = mix(body, fin * (0.75 + 0.5 * aColor.b), aColor.g);
                vEmissive = aEmissive;
            }
            else
            {
                vColor = aColor * hue;
                vEmissive = aEmissive;
            }
            if (aEmissive < 0.0) { vColor = vec3(0.01, 0.01, 0.015); vEmissive = 0.0; } // an eye: black
            vWorldPos = world;
            gl_Position = uViewProj * vec4(world, 1.0);
        }
        """;

    public const string CreatureFragment = FragmentHeader + """

        in vec3 vWorldPos;
        in vec3 vColor;
        in float vEmissive;

        out vec4 FragColor;

        void main()
        {
            vec3 color = litColor(vColor, vWorldPos, vec3(0.0, 1.0, 0.0), 0.8);
            color = mix(color, vColor * mix(1.4, 2.4, uNight), vEmissive);
            FragColor = finishColor(color, vWorldPos, 1.0 - 0.6 * vEmissive);
        }
        """;

    // ---- Chickens ------------------------------------------------------------------------

    /// <summary>
    /// The chickens (ChickenRenderer): each part turns about its pivot (in the chicken's own frame:
    /// +X forward, Y up, feet at the origin, ~0.65 m tall at scale 1): the legs swing in turn
    /// while walking, the feet lifted as they come forward; the head bobs with the steps, looks
    /// about when idle, and pecks (the head lowered, jabbing) with the body tipped forward; in a
    /// hop the legs tuck back, the body tips up and the wings flap. Every vertex glows: the
    /// colour's weights take the chicken's two glow colours (picked by its phase) and the eyes'
    /// pale light, pulsing gently. Drawn with <see cref="ObjectFragment"/>.
    /// </summary>
    public const string ChickenVertex = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in float aEmissive;
        layout(location = 4) in float aPart;     // 0 body, 1 head, 2 left leg, 3 right leg, 4 wings, 5/6 the comb (smooth, pointed)
        layout(location = 5) in vec4 aInstance;  // position, heading
        layout(location = 6) in vec4 aState;     // scale, phase, walk, peck
        layout(location = 7) in vec2 aMotion;    // stride (radians stepped), hop (0 on the ground .. 1 at the top)

        uniform mat4 uViewProj;
        uniform float uTime;
        uniform float uNight;

        out vec3 vWorldPos;
        out vec3 vNormal;
        out vec3 vColor;
        out float vEmissive;

        // Pivots of the model drawn (ChickenRenderer: each model its own), in metres at scale 1.
        uniform vec3 uHip;
        uniform vec3 uNeck;
        uniform vec2 uShoulder; // the wings' hinge: height and how far out to the side
        uniform vec3 uPeck;     // a peck: the body tipping forward, the neck turning down, its jab (radians)
        #define Hip uHip
        #define Neck uNeck

        mat2 rot(float a) { float c = cos(a), s = sin(a); return mat2(c, s, -s, c); }
        // Turns about the Z axis (forward toward up), the Y axis or the X axis, round a pivot.
        void turnZ(inout vec3 p, inout vec3 n, vec3 pivot, float a) { mat2 r = rot(a); p.xy = pivot.xy + r * (p.xy - pivot.xy); n.xy = r * n.xy; }
        void turnY(inout vec3 p, inout vec3 n, vec3 pivot, float a) { mat2 r = rot(a); p.xz = pivot.xz + r * (p.xz - pivot.xz); n.xz = r * n.xz; }
        void turnX(inout vec3 p, inout vec3 n, vec3 pivot, float a) { mat2 r = rot(a); p.yz = pivot.yz + r * (p.yz - pivot.yz); n.yz = r * n.yz; }

        void main()
        {
            float t = uTime + aState.y, walk = aState.z, peck = aState.w;
            float stride = aMotion.x, hop = aMotion.y;
            int part = int(aPart + 0.5);
            // The comb: smooth on some chickens, pointed on others (by the phase); it moves with
            // the head, and the one this chicken does not have is dropped (collapsed to a point).
            if (part >= 5)
            {
                bool pointed = fract(aState.y * 0.37) < 0.5;
                if (pointed != (part == 6)) { gl_Position = vec4(2.0, 2.0, 2.0, 1.0); return; }
                part = 1;
            }
            vec3 p = aPos, n = aNormal;
            if (part == 1)
            {
                // Looking about when idle, bobbing with the steps, pecking: lowered, jabbing.
                float idle = (1.0 - walk) * (1.0 - peck);
                turnY(p, n, Neck, idle * (0.55 * sin(t * 0.7) + 0.25 * sin(t * 1.9)));
                float jab = pow(max(sin(t * 10.0), 0.0), 3.0);
                turnZ(p, n, Neck, -peck * (uPeck.y + uPeck.z * jab));
                p.x += walk * 0.008 * sin(stride * 2.0); // only a little to and fro while walking
            }
            else if (part == 2 || part == 3)
            {
                float step = stride + (part == 3 ? 3.14159 : 0.0);
                turnZ(p, n, Hip, walk * 0.55 * sin(step) - hop * 0.8); // tucked back in a hop
                p.y += walk * 0.04 * max(cos(step), 0.0) * smoothstep(0.08, 0.0, aPos.y); // the foot lifts coming forward
            }
            else if (part == 4)
            {
                // The wings flap in a hop, out from their top edge.
                float side = sign(aPos.z);
                float flap = hop * (0.9 + 0.6 * sin(uTime * 35.0));
                turnX(p, n, vec3(0.0, uShoulder.x, uShoulder.y * side), -side * flap);
            }
            if (part != 2 && part != 3)
            {
                turnZ(p, n, Hip, -peck * uPeck.x + hop * 0.2);
                p.y += walk * 0.015 * abs(sin(stride));
            }

            float c = cos(aInstance.w), s = sin(aInstance.w);
            p *= aState.x;
            vec3 world = aInstance.xyz + vec3(c * p.x - s * p.z, p.y, s * p.x + c * p.z);
            vWorldPos = world;
            vNormal = vec3(c * n.x - s * n.z, n.y, s * n.x + c * n.z);

            // Two glow colours each (the body's, the second), in pairs: cyan and pink, violet and
            // gold, pink and cyan, gold and violet.
            float k = fract(aState.y * 0.618);
            vec3 cyan = vec3(0.3, 1.0, 0.9), violet = vec3(0.55, 0.45, 1.0), pink = vec3(1.0, 0.4, 0.8), gold = vec3(1.0, 0.8, 0.4);
            vec3 main = k < 0.25 ? cyan : k < 0.5 ? violet : k < 0.75 ? pink : gold;
            vec3 second = k < 0.25 ? pink : k < 0.5 ? gold : k < 0.75 ? cyan : violet;
            vec3 glow = (aColor.r * main + aColor.g * second + aColor.b * vec3(0.9, 1.0, 1.0)) * mix(1.0, 0.75, uNight); // (at night a soft glow, not a lamp)
            // (A negative glow: a fixed colour, the beak's and the wattle's, glowing that much.)
            vColor = aEmissive < 0.0 ? aColor * mix(1.0, 0.7, uNight) : aEmissive > 0.0 ? glow : aColor;
            vEmissive = abs(aEmissive) * (0.85 + 0.15 * sin(t * 1.7)) * mix(1.0, 0.45, uNight);
            gl_Position = uViewProj * vec4(world, 1.0);
        }
        """;

    // ---- Objects -------------------------------------------------------------------------

    public const string ObjectVertex = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in float aEmissive;

        uniform mat4 uViewProj;
        uniform mat4 uModel;

        out vec3 vWorldPos;
        out vec3 vNormal;
        out vec3 vColor;
        out float vEmissive;

        void main()
        {
            vec4 world = uModel * vec4(aPos, 1.0);
            vWorldPos = world.xyz;
            vNormal = mat3(uModel) * aNormal; // rotation and translation only
            vColor = aColor;
            vEmissive = aEmissive;
            gl_Position = uViewProj * world;
        }
        """;

    /// <summary>
    /// Small instanced cubes (chips and material cubes, see Debris): one shared model placed, sized,
    /// turned (a quaternion) and tinted per instance; drawn with <see cref="ObjectFragment"/>.
    /// </summary>
    public const string CubeVertex = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in float aEmissive;
        layout(location = 4) in vec4 aPlace; // position, size
        layout(location = 5) in vec4 aTurn;  // rotation (quaternion)
        layout(location = 6) in vec3 aTint;

        uniform mat4 uViewProj;

        out vec3 vWorldPos;
        out vec3 vNormal;
        out vec3 vColor;
        out float vEmissive;

        vec3 turn(vec4 q, vec3 v) { return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }

        void main()
        {
            vec3 world = aPlace.xyz + turn(aTurn, aPos * aPlace.w);
            vWorldPos = world;
            vNormal = turn(aTurn, aNormal);
            vColor = aColor * aTint;
            vEmissive = aEmissive;
            gl_Position = uViewProj * vec4(world, 1.0);
        }
        """;

    public const string ObjectFragment = FragmentHeader + """

        in vec3 vWorldPos;
        in vec3 vNormal;
        in vec3 vColor;
        in float vEmissive;

        uniform float uGlass;     // 1 for glass: see-through, premultiplied alpha (glassColor)
        uniform float uSnowless;  // 1 for what the player holds: no snow settles on it
        uniform float uCharred;   // a skeleton on fire: how dark it has burnt (0 to 1); 0 for all else

        out vec4 FragColor;

        void main()
        {
            vec3 n = normalize(vNormal);
            if (uGlass > 0.5)
            {
                FragColor = glassColor(vWorldPos, n, vColor, vEmissive);
                return;
            }
            vec3 albedo = mix(vColor, SnowColor, snowCover(vWorldPos, n.y) * (1.0 - vEmissive) * (1.0 - uSnowless));
            // Burnt: darker, a sooty brown, at most to a quarter of its light so its shape still reads;
            // the eyes (fully glowing) shine on, the pale glow of the bones goes. (An orange glow and a
            // char to black were rejected: 23 October 2026.)
            albedo *= mix(vec3(1.0), vec3(0.27, 0.24, 0.22), uCharred);
            float emissive = vEmissive * (1.0 - uCharred * (1.0 - vEmissive));
            vec3 color = litColor(albedo, vWorldPos, n, 0.0);
            // Glowing parts shine with their own colour, brighter at night.
            color = mix(color, vColor * mix(1.4, 2.2, uNight), emissive);
            FragColor = finishColor(color, vWorldPos, 1.0 - 0.8 * emissive);
        }
        """;

    // ---- Blocks --------------------------------------------------------------------------

    /// <summary>
    /// The blocks (world-space vertices): the object layout, then where the vertex is in its
    /// material's picture and which picture (a layer of <c>uBlockAtlas</c>; under 0: none, the
    /// vertex colour alone, as for the rock of the spires). Drawn with <see cref="BlockFragment"/>.
    /// </summary>
    public const string BlockVertex = """
        #version 330 core
        layout(location = 0) in vec3 aPos;
        layout(location = 1) in vec3 aNormal;
        layout(location = 2) in vec3 aColor;
        layout(location = 3) in float aEmissive;
        layout(location = 4) in vec3 aPicture; // u, v, layer

        uniform mat4 uViewProj;

        out vec3 vWorldPos;
        out vec3 vNormal;
        out vec3 vColor;
        out float vEmissive;
        out vec3 vPicture;

        void main()
        {
            vWorldPos = aPos;
            vNormal = aNormal;
            vColor = aColor;
            vEmissive = aEmissive;
            vPicture = aPicture;
            gl_Position = uViewProj * vec4(aPos, 1.0);
        }
        """;

    /// <summary>
    /// The blocks, lit like every object: the material's picture (colour, and glow in alpha) where
    /// the vertex names one, crisp texel by texel up close.
    /// </summary>
    public const string BlockFragment = FragmentHeader + """

        in vec3 vWorldPos;
        in vec3 vNormal;
        in vec3 vColor;
        in float vEmissive;
        in vec3 vPicture;

        uniform sampler2DArray uBlockAtlas;
        // The tower's pictures (StonePictures) hold a height in alpha, not a glow: uRelief is how many
        // metres its whole range stands for (0 for the blocks). The light then follows each stone's
        // bulge and each joint (the user, 26 October 2026: up close "sono palesemente disegni").
        uniform float uRelief;

        out vec4 FragColor;

        // The normal bent by the picture's height: its slope across the picture (from the texels
        // either side) turned into the world along the picture's own directions on the face.
        vec3 relieved(vec3 n, vec3 uvw, float layerSize)
        {
            float step = 1.0 / layerSize;
            float hu = textureOffset(uBlockAtlas, uvw, ivec2(1, 0)).a - textureOffset(uBlockAtlas, uvw, ivec2(-1, 0)).a;
            float hv = textureOffset(uBlockAtlas, uvw, ivec2(0, 1)).a - textureOffset(uBlockAtlas, uvw, ivec2(0, -1)).a;
            vec3 dp1 = dFdx(vWorldPos), dp2 = dFdy(vWorldPos);
            vec2 duv1 = dFdx(uvw.xy), duv2 = dFdy(uvw.xy);
            float det = duv1.x * duv2.y - duv1.y * duv2.x;
            if (abs(det) < 1e-12) return n;
            vec3 dpdu = (dp1 * duv2.y - dp2 * duv1.y) / det, dpdv = (dp2 * duv1.x - dp1 * duv2.x) / det;
            // (Height per unit of the picture, over the metres a unit spans: a slope.)
            vec3 slope = dpdu * (hu * uRelief / (2.0 * step)) / max(dot(dpdu, dpdu), 1e-8)
                       + dpdv * (hv * uRelief / (2.0 * step)) / max(dot(dpdv, dpdv), 1e-8);
            slope -= n * dot(slope, n);
            return normalize(n - slope);
        }

        void main()
        {
            vec3 n = normalize(vNormal), face = n;
            vec3 base = vColor;
            float glow = vEmissive;
            if (vPicture.z > -0.5)
            {
                vec3 uvw = vec3(vPicture.xy, floor(vPicture.z + 0.5));
                vec4 texel = texture(uBlockAtlas, uvw);
                base *= texel.rgb;
                glow = texel.a;
                if (uRelief > 0.0)
                {
                    // (Deep in a joint less light reaches.)
                    base *= mix(0.7, 1.0, texel.a);
                    glow = 0.0;
                    n = relieved(n, uvw, float(textureSize(uBlockAtlas, 0).x));
                }
            }
            vec3 albedo = mix(base, SnowColor, snowCover(vWorldPos, n.y) * (1.0 - glow));
            vec3 color = litColor(albedo, vWorldPos, n, 0.0);
            // In the shade the relief still reads: the sky lights from above, so what the bulges
            // turn up is lighter and what they turn down darker (the ambient alone hardly felt them).
            if (uRelief > 0.0) color *= clamp(1.0 + 0.9 * (n.y - face.y), 0.7, 1.3);
            // Glowing parts shine with their own colour, brighter at night.
            color = mix(color, base * mix(1.4, 2.2, uNight), glow);
            FragColor = finishColor(color, vWorldPos, 1.0 - 0.8 * glow);
        }
        """;
    /// <summary>The footprints (FootprintRenderer): a quad per print laid on the ground along its normal.</summary>
    public const string FootprintVertex = """
        #version 330 core
        layout(location = 0) in vec3 iPos;
        layout(location = 1) in vec4 iShape;  // heading, length, width, kind
        layout(location = 2) in vec4 iNormal; // the ground's normal, and how fresh the print is
        uniform mat4 uViewProj;
        out vec2 vUv;
        out vec3 vWorldPos;
        out float vFresh;
        out float vKind;
        out float vUp;

        void main()
        {
            vec2 c = vec2(float(gl_VertexID & 1) * 2.0 - 1.0, float(gl_VertexID >> 1) * 2.0 - 1.0);
            vec3 n = normalize(iNormal.xyz);
            vec3 ahead = vec3(cos(iShape.x), 0.0, sin(iShape.x));
            ahead = normalize(ahead - n * dot(ahead, n));
            vec3 side = cross(n, ahead);
            vec3 p = iPos + ahead * (c.y * iShape.y * 0.5) + side * (c.x * iShape.z * 0.5) + n * 0.06;
            vUv = c;
            vWorldPos = p;
            vFresh = iNormal.w;
            vKind = iShape.w;
            vUp = n.y;
            gl_Position = uViewProj * vec4(p, 1.0);
        }
        """;

    /// <summary>
    /// A print: round for all (the user's wish; a boot's sole and heel, a cloven hoof and a paw with toes
    /// came first), deeper in the middle, multiplied over the snow as a shadowed blue, only where snow is seen.
    /// </summary>
    public const string FootprintFragment = FragmentHeader + """
        in vec2 vUv;
        in vec3 vWorldPos;
        in float vFresh;
        in float vKind;
        in float vUp;
        out vec4 FragColor;

        void main()
        {
            float r = length(vUv);
            float shape = (1.0 - smoothstep(0.7, 1.0, r)) * (0.75 + 0.25 * (1.0 - smoothstep(0.0, 0.7, r)));
            float seen = shape * vFresh * snowCover(vWorldPos, vUp) * (1.0 - smoothstep(45.0, 70.0, length(vWorldPos - uCameraPos)));
            if (seen < 0.004) discard;
            FragColor = vec4(mix(vec3(1.0), vec3(0.42, 0.5, 0.78), seen), 1.0);
        }
        """;
}
