# Creatures and chickens

Butterflies, birds, fish, and the kraft rooster and hens (the user's favourite model: do not reshape it).

## Creatures (`Creatures`, `CreatureRenderer`)

Both kinds of fish have small black eyes (diamonds just off the flanks behind the snout; an emissive of -1 in the mesh tells `CreatureVertex` to draw them black). Surface fish have a silvery body and coloured fins (a dorsal sail, fluttering side fins, a keel fin, a long forked tail): the mesh colour channel marks body (1,0,0) or fin (0,1,tip), and the vertex shader picks one fin colour per fish from its phase (red, violet, yellow, orange, cyan, magenta). Butterflies and fish respawn around the player; `Update` takes the `Atmosphere`: butterflies go from `DayButterflies` 7 by day (15 until 25 October 2026, "di meno") to `ButterflyCount` (45) at night, and none while it rains or snows (`Creatures.Wet`, from `Weather.Rain`/`Snow` over 0.05); they are born and go only out of the view (`Creatures.View`, set by the game from the camera; `OutOfSight`: farther than `ViewCone` 1.4 rad either side of where it looks, flat), never before the eyes: those beyond the wanted count, strayed past `ButterflyRange` or walked into go once out of sight (one walked into in sight flies off), and new ones are born out of it (the user's wish, 25 October 2026). The check "farfalle" turns the view round the player through night, day and rain. Fish (`FishCount` 22) spawn in water at least `FishSpawnDepth` 3 m deep, with water `FishMinDepth` 1.6 m deep for `FishSpawnClearance` 7 m all around, so some swim near the shores in sight of a player standing there (they used to keep 3 m deep, far out; 44 reaching 1.1 m were too many, so were 32); each keeps to a minimum depth (`FishMinDepth`, or `BraveFishMinDepth` for one in `BraveFishEvery`): when the water 5 m ahead gets shallower it turns toward the nearest heading that stays deep (`TryDeepHeading`), and despawns if it finds none or ends up in water half that depth. Deep fish (`CreatureKind.DeepFish`, bigger deep-bodied mesh with fins and glowing flank spots, one of four glows per school via the phase band of 20) swim in `DeepSchools` (4) small schools (`SchoolSize`: a lone fish 30%, a pair 35%, three 20%, four 15%; `MaxPerSchool` 4) within `DeepRange`, born only where the water is `DeepSpawnDepth` deep and stays `DeepMinDepth` deep for `DeepClearance` metres all around (`AcceptSchool`), at least `SchoolSpacing` apart (they also steer away from each other). A school is a point that roams at its own level (the whole school kept clear of bottom and surface), meandering and turning at a limited `TurnRate` away from other schools and toward deep water (probing 12 m ahead and both flanks, `TryDeepHeading` with a longer reach). Its fish are not a rigid formation (that made them move in lockstep): each is its own swimmer with a heading that turns at most 1 rad/s, a pace between 40% and 180% of the school's, and its own lag (`_deepResponse`), easing toward a slowly drifting place (`SchoolTarget`, slots at least `MinGap` fish lengths apart from `SchoolSlot`), steering away from and, if needed, nudged apart from its neighbours. Seven bird flocks of different sizes (2 to 12) fill the day sky; as the sun sinks below ~21° (sun Y 0.36 → 0.2, i.e. from the late afternoon into the evening twilight) they leave, until only `NightFlocks` (1: the first flock, a pair) stays through the evening and night: each flock has an eased `Presence` that widens its orbit out to `FlockAwayDistance` and hides it, so flocks fly in and out instead of popping. Flocks are never neat (no files or lines): ragged, lopsided Vs with uneven arms, gaps and stragglers, clouds, two or three knots drifting apart and together, and swirling balls; each bird has its own random spot and quirks (`_birdSlots`, `_birdQuirks`), wanders around it at its own pace, and every flock slowly stretches and squeezes. Flocks of different spacing, height and orbit direction wheel around an anchor that follows the player, each bird drifting around its slot. Flock altitude follows `SmoothHeight`, eased, never the layered tiles (their steps made flocks jump).

## Chickens (`Chickens`, `ChickenRenderer`)

The first creature of its own: bioluminescent chickens scratching about the short grass in small flocks. `Chickens` (src/World, built in `BuildWorld` with the terrain and `Ground`): up to `FlockCount` 4 flocks of 3–6, each born `SpawnMin`..`SpawnMax` (22–45 m) from the player where `Meadow` holds (`GroundMaterials.ShortGrass` > 0.5, grass not torn up (`GrassFor`), dry, gentle, no spire, no block), forgotten past `ForgetDistance` 60 m; a flock's centre wanders `FlockRoam` 6 m every 8–18 s over short grass, and each chicken goes its own way about it (`Choose`: walk at `WalkSpeed` 0.55 m/s to a spot within `FlockSpread` 2.5 m of the centre, peck 1.5–4 s, or stand looking about 1–3 s), turning before it goes. Ground heights come from `Ground.Height` (terrain and blocks); a terrace step probed 0.25 m ahead is a hop (`HopSeconds` 0.32 s, an arc over the edge at `HopSpeed`, up to `MaxUp` 0.55 m, down to `MaxDown` 1.05 m); higher walls, water and trunks (`TrunkIn`) turn it back. Within each bird's individual startle distance (2.6-3.8 m), a chicken runs off with its own base speed
spread across 4-8 m/s within each flock. Approaching player velocity increases its personal space
slightly; stationary proximity produces only a short retreat. Its desired speed eases down as it
reaches its individual safe distance (startle distance + 1.8-3 m). There is no travel budget,
forced stop or immunity cooldown: close pursuit keeps it moving, and a renewed approach can
interrupt watchfulness immediately. Once clear and moving slowly it enters `Alert`, turns sideways to inspect the player with one eye (a stable preferred side, 66-89 degrees
off the frontal direction, with 8% of glances nearly frontal), using collision-safe body rotation, then resumes foraging after an individual settling
interval when the player is no longer approaching. Every 1.1-2.8 s it independently reconsiders
its escape course: 85% of decisions keep the heading, 15% choose a small turn to either side.
Nearby flock mates encourage restrained separation. Reaching an intermediate waypoint extends
the course without scheduling another random turn. Pace varies mildly, with acceleration and
limited deceleration; 4-8 m/s are running speeds, with slower movement while turning or settling.
Refuge routes are checked, not just their endpoints. Collision tests cover conservative heading-dependent body bounds (including head and tail), placed/natural blocks and trunks, while walking, turning and hopping; simulation steps are at most 1/60 s. Blocked birds look for a detour at most every 0.3 s, preserving flight from the player; cornered birds wait outside the obstacle. The ground cache uses static stateful factories, avoiding delegate allocation on every cached lake/spire lookup. `ChickenRenderer` builds a Minecraft chicken of boxes (`Box`, in model pixels of `Px` 0.043 m: body 8×6×6 on short legs 3 high, head 5×4×6 at the front (drawn back over the nape, nearly a cube), a thin red comb along the middle of its top, smooth on half the chickens and pointed like a rooster's (three points) on the others (both in the mesh as parts 5 and 6; `ChickenVertex` picks one by the phase and drops the other outside the clip volume), beak, wattle, black eyes, wings flat on the flanks, a little cube of a tail at the back (like a rabbit's), thin orange legs with flat feet; ~0.56 m tall at scale 1, instance scales 1.495–1.84, facing +X, feet at the origin), wholly bioluminescent like the deep fish: the body glows softly in its own colour, the wings brighter, the beak orange and the wattle red whatever its colours (a negative emissive in the mesh marks a fixed colour: `ChickenVertex` keeps it, dimmed a little at night so the bloom does not wash it to yellow), the legs orange like the beak, the eyes black; at night the glow is soft (glow colours ×0.75, emissive ×0.45), not a lamp (pairs from the phase: cyan+pink, violet+gold, pink+cyan, gold+violet; brighter at night). The user is reshaping it from there step by step (the previous shape, legs 5 high, scales 0.9–1.15, beak and wattle in the second glow colour, is tagged `polli-blocchi-v1`, local); tried and replaced: a faceted low-poly chicken with beak, comb and toes, then a deep-sea "chicken-fish" with an anglerfish lure, fins and photophores ("polli-pesce"). Vertex layout position, normal, colour (weights of the glow colours), emissive, part (0 body, 1 head, 2/3 legs, 4 wings). Instances: position, heading, scale, phase, `Walk`, `Peck` (0..1, eased), `Stride` (radians stepped, advanced with the ground covered, faster running) and `Hop`. `TerrainShaders.ChickenVertex` animates the parts about their pivots: legs swinging in turn with the feet lifting forward, tucked back in a hop with the wings flapping; the head bobbing only a little with the steps, looking about when idle, lowered and jabbing when pecking with the body tipped forward; drawn with the object fragment shader after the other creatures, and into the shadow map by `ChickenRenderer.DrawShadow` (the same vertex shader with an empty fragment shader, so shadows move with the poses; drawn last in the shadow callback, as it binds its own shader). About 20 are round the classic start. `ALONE_CHICKENS=1` puts a flock 5 m ahead of the player wherever that is (`PlaceFlock`); `ALONE_FPS_LOG=1` prints how many are about. **Two kinds** (`ChickenStyle`, one per flock, half and half; `ALONE_CHICKEN_STYLE=blocks|origami` forces one): the blocks chicken above (its current shape tagged `polli-blocchi-v2`, local), and the **origami hen** (`ChickenRenderer.BuildOrigami`, after a photo of paper hens the user shared): flat folded faces like the fish, a body that is a tent of two sheets meeting along a ridge rising to the tail's point at the back, closed below, a flattened prism of a neck at the front with the head on top, a paper beak (a little pyramid), a red wattle flap, black square eyes, a red comb of flat paper along the top (a band, or a zigzag of four points, the same parts 5/6 choice), a triangular flap on each flank for a wing (laid on the sheet's plane, its top edge the hinge) and short legs of folded orange paper with triangular feet; pale paper tinged 22% with the chicken's colour, barely glowing. And the **origami rooster** (`ChickenStyle.Rooster`, `BuildRooster`, after another photo the user shared), the first of every flock of paper hens (all of them with `ALONE_CHICKEN_STYLE=rooster`): kraft paper (a fixed colour, a little light of its own so it reads under the violet sky), a faceted body shaped like a real bird's (a kite of paper lying almost level, high at the back by the tail, low and forward at the breast, bulging well out at the flanks, `Plump` 0.135 m each side; the wings lie just off the flanks, `WingTop`/`WingTip`), legs that are long pointed folds reaching forward to the ground, a neck that grows out of the breast (its front edge going on from the breast's line) and rises forward, the head ahead of the body (mounted on the back, as at first, it looked broken off and the head sat behind the chest; the head's features are placed by `Hd`, moving them to the neck's top), a little kraft beak, a red wattle, a tall red comb of five points, black eyes, a small flap for a wing on each flank, and a great symmetric tail of seven orange paper blades, each folded along its middle, arching back from the body to a crest and down to a point near the ground; about 0.67 m tall at scale 1. Nothing of it is a single sheet: the legs, wings, comb, wattle and tail blades are pieces of paper with thickness (`ChickenRenderer.Slab`: a convex polygon and its copy moved through, joined by its edges; legs 4.4 cm thick, the comb 2.2–2.8 cm, blades 2.2 cm), so they read from the front and the back too, not only in profile. And his **kraft hen** (`ChickenStyle.KraftHen`, `BuildRooster(hen: true)`), the user's favourite body made female: a fuller kraft body (25% wider and about 11% longer, with a slightly higher back), the same neck and legs, a low comb of three small points, a smaller wattle, a short symmetric fan of five caramel paper blades rising behind instead of the great orange tail, drawn 12% smaller. Both kraft birds now use a 15% larger instance scale for visibility in tall grass. Tail profiles are paired across the centre plane, keeping a single central blade; the hen has its own wider wing placement and matching hinge. **For now every flock is a kraft rooster (the first) with his kraft hens**: the chickens of blocks and the white paper hens are kept in the code but left out (`ALONE_CHICKEN_STYLE=blocks|origami|rooster|krafthen` shows only one kind). Each model has its own pivots and peck (`uHip`, `uNeck`, `uShoulder`, `uPeck`: body tip, neck turn and jab; the kraft birds bow 0.5 + 1.4 rad so the beak reaches the ground ahead of the feet) (`uHip`, `uNeck`, `uShoulder` in `ChickenVertex`, set per model by `ChickenRenderer.Draw(shader)`), so both move alike: same walk, peck, look about, hop and flap.

## Walkers of the night (`Walkers`): out of the game since 8 October 2026

**Removed from play on the user's request (8 October 2026), the code and the model kept**: `Game.UpdateWalkers` returns at once unless the constant `Game.WalkersOn` is set to true, so the nights are safe again; the class, its headless check and the cubes are untouched. What follows describes them as they were, and as they are with that variable.

Plan approved by the user on 7 October 2026 (only blocks keep them away; the bed comes later). The first version was veiled ghosts of light on additive sheets (`Ghosts`, `GhostRenderer`) that drew back after each touch: the user did not like them and asked for something solid made of blocks that comes on and does not retreat, like the zombies of block games. `Walkers` (src/World, pure rules: `Ground`, `Blocks`, a seeded `Random`) holds at most `Max` 4. While it is night by the clock (`DayCycle.Dark`, 19:00 to 05:00), the player is not under a roof (`Blocks.Indoors`) nor within `LightRadius` 8 m of a crystal or glowstone block, one rises every 4 s at 30–40 m (`SpawnNear`, `SpawnFar`; not in the water), coming out of the ground in 2 s. Each walks toward the player at `Speed` 2 m/s (a walk is 5.5) on the ground and on blocks (`Ground.Height` with a 0.55 m step, `Blocks.ResolveCollision`: walls stop it; it does not go round them, and trees do not stop it), up to 0.84 m; within `Reach` 1.2 m on the ground (and 2 m in height) it takes `Damage` 10 every `StrikeEvery` 1.2 s, staying there. It never steps into a light's reach (the step is refused, so it waits at the edge) and sinks back into the ground in 1.5 s if it stands in one, at dawn, or more than `LostBeyond` 70 m from the player. `Update` returns the health taken; `Game.UpdateWalkers` (after the chickens; skipped during the opening and in debug flight) gathers the lit blocks with `Blocks.LightsNear`, applies the damage through `Vitals` and calls `Die`, which clears them. Nothing is saved. Flower lights do not count (the user's choice: the cosmic meadows would be safe for free).

Drawn with no renderer of their own: `Walkers.Collect` adds 21 cubes each to the frame's cube list (`CubeRenderer`, with the debris and the fruit): tinted chips of 0.25 m for the legs (three cubes each, swinging with the distance walked), the trunk (2×3) and the arms (three each, held straight ahead, bobbing, jerking up for a quarter of a second at a blow), one of 0.5 m for the head, and two 0.07 m cubes of the crystal's glowing model, tinted magenta, for eyes that show in the dark. They are 2 m tall, teal-skinned in an indigo shirt and dark violet trousers; they cast no shadow (the cubes are not in the shadow pass). Not done yet: the crystal flash, a warning, sound, the bed; whether the player can strike back.

## Pigs

`World/Pigs.cs`, drawn by a `KenneyPetRenderer` on the Cube Pets pig (`Game.Render.cs`, object shader, casting shadows). Unlike the chickens, which are born round the player, herds belong to places: the world is cut into squares of `Cell` 64 m and `HerdAt(cellX, cellZ)` says from the seed alone whether one lives there (`HerdChance` 0.85, then up to twelve hashed places tried for one that is `Pasture`, dry, gentle, out of snow and desert, no spire, block or trunk, and `Open`, short grass or hardly any; about half the squares end up with a herd. The first version, squares of 96 m at 0.5 with homes anywhere, left the nearest herd 120 m from the start of seed 1337, beyond the waking distance, and hid the others in tall grass: the user found none), where its home is and how many it counts (3 to 6: two grown at scale 0.56 to 0.62, a little larger than the cat at 0.53 (0.64 to 0.72 towered over it), the rest piglets at 0.36 to 0.46). `LookAround` (twice a second) wakes the herds whose home is within `WakeDistance` 85 m and forgets them past `SleepDistance` 110 m; a woken herd starts again from home with a `Random` seeded by its square, so where herds live is the world's but what each pig was doing is not kept (nothing of them is saved). The herd's centre strays up to `HerdRoam` 9 m from home every 12 to 26 s; each pig walks to a spot within `HerdSpread` 3 m of it, grazes (the model's `eat` clip, one dip every `DipSeconds` 0.9 s) or stands. They are calm: only a player within `ShyDistance` 1.5 m sends one trotting 3 to 5 m aside. Steps up to 0.55 m up and 1.05 m down are walked over, the pig seen easing onto the new height; anything higher, water or a trunk stops it and it thinks of something else. `KeepApart` eases overlapping pigs of a herd apart. They do nothing for the player yet (no food, no following); an arrow sticks in a pig at a set place (rump, flank or back) and sends it bolting far, bucking (gameplay.md, the bow). `ALONE_PIGS=1` puts a herd ahead of the player.

Pens (29 October 2026, the tower's lean-to made a pen: "2 maialini massimo 3, di cui uno piccolo"): `Pigs.Pens` (set by `WorldScene.PensNear` to the towers' `Tower.Pen` within reach) gives the insides of the pens near the player; `LookAround` wakes a herd in each within `WakeDistance` under a key of its own (`int.MinValue` and the pen's middle), two or three pigs (even odds), the last young (`Wake`'s `grown`), all kept inside: `Kept` clamps where each would go (a walk, a trot aside, a bolt from an arrow, a jump back) and where it is to `PenKeep` 0.35 m within the fence; the herd's centre stays in the middle. The check "recinto della torre" walks round the pen for 90 s with an arrow falling near and one striking: three pigs, one young, 33 m walked, none out.

Since 25 October 2026 the herds follow the climate of the heights (`world.md`): `Pasture` asks `TerrainField.Cool(x, z, height) <= Kind.Cool` (the mountain ranges counted; rabbits also in the snowy lands, and likelier in a range: `Kind.Mountains`) (pigs and chicks 0.3: the lowlands; rabbits 1: up to the peaks, the user: "conigli sono più adatti alle altitudini elevate") and the desert by its height (`Desert(x, z, y)`). Measured round seed 1337: no pig herd where it is cool, about 300 of rabbits where it is whole.

Cows and giraffes (12 October 2026, the giraffes as a trial): herds of the same making as the pigs', `Pigs` with a `Pigs.Kind` (its `Salt` gives each kind its own squares and homes). `Pigs.Cow`: a herd in 45% of the 64 m squares (229 of 625 round the origin), 3 to 5 head, three grown (model scale 1.25 to 1.45, against the pigs' 0.56 to 0.62) and the rest calves (0.8 to 0.95), roaming 14 m from home and 5 m round the centre, in the tall grass too. `Pigs.Giraffe`: 12% of the squares (74 of 625), two or three together (1.7 to 1.95, young 1.2 to 1.4), also toward the desert (up to 0.75 of it). Models `animal-cow.glb` and `animal-giraffe.glb` of Kenney Cube Pets, drawn like the pigs (`Game.Herds`; the giraffe of that pack is a spotted cube like the rest, with no long neck). `ALONE_COWS=1` and `ALONE_GIRAFFES=1` put a herd of each a few metres ahead; `ALONE_HERDS_LOG=1` on the checks prints how many there are and where the nearest to the start live. The same day the user had cows and giraffes taken out again (the kinds, their models and debug variables are gone; commit `e5c8aef` has them) and asked for rabbits, and for chicks in place of the kraft rooster and his hens. `Pigs.Rabbit`: 60% of the squares (207 of 625), 2 to 5 together, two grown (scale 0.34 to 0.4) and the rest young (0.22 to 0.28), on open ground like the pigs, bolting when the player is within 3 m. `Pigs.Chick`: 70% of the squares (276), broods of 4 to 8 tiny ones (0.2 to 0.28) keeping within 2 m of one another. Models `animal-bunny.glb` and `animal-chick.glb`; `ALONE_RABBITS=1`, `ALONE_CHICKS=1` put a group of each beside the player. The chickens (`Chickens`, `ChickenRenderer`) are still built but no longer updated, so none is about: `ALONE_KRAFT=1` brings the flocks back ("we may put it back"). Since 24 October 2026 the chicks are out of the world too ("elimina momentaneamente le galline dal mondo, lascia il codice"): `WorldScene.ChicksOn` false leaves them unupdated and out of `Herds`. Rabbits take arrows as the pigs do (gameplay.md, the bow).

## Skeletons and charged-blow reactions (17 October 2026)

At night one active skeleton approaches to body contact (0.62 m); others circle 4.3–5.3 m away.
At 0.8 m horizontally/1.2 m vertically it starts one diagonal sword animation (0.85 s); at 0.34 s
it deals 20 health if still within 1.25 m. Global attack-start cooldown 1.25 s prevents stacked
attacks. A player hit interrupts the enemy's stroke; moving away also avoids its damage. No guard,
random evasion, heavy-enemy indicators, timing parry or dodge mechanic is reintroduced.

Player clicks are broad horizontal cuts (a full charge an overhead one); a new click restarts the
stroke right after its impact (gameplay.md). Each sword hit costs 1–3 of its ten health according to charge. Light hits alternate Hit_A/Hit_B,
with a small alternating sideways recoil, no lift, and 0.65 s stagger. Recoil distance interpolates
0.6–2.4 m with charge, decelerating over 0.5 s. At full charge (any of the heavy cuts), `KnockedDown` adds a 0.65 m hop and
plays Death_A from the current fall pose to its face-up endpoint in 0.8 s, waits 0.65 s, then
`GettingUp` reverses that pose over 0.9 s. Only then does it chase again. These states neither walk
nor deal damage, and retain the active-attacker slot so others wait. At dawn they finish getting
up before fleeing. Repeated hits while down cannot snap it upright; fatal hits preserve its fall
pose and use the ordinary death/sink lifetime.

Recoil is collision-tested in steps up to 0.12 m, including fatal hits, so long frames cannot throw
it through walls or into deep water. Position follows ground, Lift offsets drawing/attachments.
`AssistTarget` replaces the rejected persistent lock: it only returns the nearest eligible foe
within 2.7 m, queried when the player releases a stroke. No target history or camera control.

Turns (20 October 2026, the user's wish: "never together, but now and then one replaces the
other"): when the attacker's blow ends, or a light hit's stagger ends, it gives way with chance
`TurnChance` 0.35 (always after `TurnStrokes` 3 blows of its turn, and when knocked down) if another
chaser waits within `TurnReach` 9 m. It goes back to the ring and cannot take the turn again for
`TurnRest` 3 s; the next attacker is the nearest without that wait. The global `TouchInterval` still
keeps all blows 1.25 s apart. Damage is thus shared among those that come (the check sees 3 handovers
in 15 s of clicks).

The guard (20 October 2026, the user's idea: no harm from the one in front, but stand on guard
too long and another comes from behind): the host sets `Guarding` and `GuardFacing` each step. A
blow landing from within `GuardCone` 1.2 rad (about 70°) of the facing is parried: no damage,
`Parries`/`LastParried` counted, the striker thrown back `ParryPush` 0.8 m. After `GuardPatience`
1.5 s on guard the nearest other chaser within 9 m becomes the `Flanker`: it goes round the ring
(`FlankRing` 3.4 m) to within `FlankBehind` 0.6 rad of behind, then closes and strikes, its blows
`TouchInterval` + 0.85 s apart and apart from the turn's (the one time two come at once); from behind
there is no guard. Lowering it, the flanker goes back to the ring. The check sees 3 parries and a
blow from behind 1.8 s after the flank began.

Arrows (21 October 2026): `Shot` takes an arrow's step and wounds the first skeleton its line
passes through as a blow of the sword from behind the arrow (`Wound`, shared with `Strike`): its
guard halves it, a dodging or downed one is not struck.

Their own guard, dodge and flank (20 October 2026, the user's wish: "as I do"; the parry and dodge
system rejected on 17 October was another, the player's own): the host tells `PlayerSwings` each
stroke the player starts; the nearest chasing one in front within `ReactReach` 3 m, not within
`ReactRest` 1.5 s of its last reaction, raises its guard (`GuardChance` 0.3: `Guarding` for 0.9–1.6
s, facing the player, the pack's `Melee_Block`, `Melee_Blocking` held, `Melee_Block_Hit` when struck)
or dodges (`DodgeChance` 0.2: `Dodging`, a hop of `DodgeDistance` 1.8 m aside and a little back on
the recoil, `Jump_Start`, untouchable meanwhile). A blow on its guard from within `GuardCone` of its
facing does `BlockedShare` 0.5 of its harm and throws it back `ParryPush`, the guard holding
(`LastBlocked`: fewer sparks, a little higher); a heavy one breaks it (staggered, still halved); from
behind there is no guard. The attacker, taking its turn from more than 1.6 m or after each of its
blows, sometimes (`FlankChance` 0.35) means to come at the player's side (60%) or back first
(`FlankAngle` from `PlayerFacing`, round the ring by `RoundTo`, giving up after `FlankMost` 4 s). The
check sees 4 guards and a dodge in 8 swings and 5 of 30 attacks from the side or back.

Hiding and mending (20 October 2026, the user's wish: in trouble it breaks off to flee and hide,
then soon attacks again; it mends so that fleeing is worth it): when a stagger or a getting-up ends
with `Health` at or under `FleeBelow` 4, it gives up its turn and enters `Hiding` (at most
`MostEscapes` 2 times each). Its hideout is behind the nearest trunk (`TreeModels.TrunkRadius` times
scale at least 0.12 m: flowers and reeds hide nothing) within 22 m that is at least 10 m from the
player on the far side, the trunk between them; with none, a dry spot `HideFar` 14 m away from the
player. It runs there at the dawn flight's speed, then stands facing the player's way. It comes
back (`Chasing`) once it has stood `HideLeast` 1.5 s and has `ComeBackAt` 8, after `HideMost` 12 s
anyway, or at once if the player comes within `Found` 3 m of it standing there. All mend
`HealRate` 0.35 a second once `HealDelay` 2.5 s have passed since the sword last hurt them (not
while down), `HideHealRate` 1.2 standing hidden; the bar over them shows it. The check sees it
flee at 3.9 to 13.4 m and come back after 6.3 s. With the global turn the others go on attacking
meanwhile.

Spawning (superseded on 23 October by the paths and the sun, below; 20 October 2026, the woods no longer where they rise; since 22 October as Minecraft's
monsters spawn, the user's wish and the plan they chose, `Skeletons.Rise`): every `SpawnEvery` 0.5 s
once trees are ready (Minecraft tries each tick), while fewer than nine live and fewer than six are
within 50 m (Minecraft's cap is 70 monsters of all kinds: ours stays low, one fights at a time), a
pack of 1 to `PackMost` 4 assorted kinds tries to rise round a centre `SpawnNear` 24 – `SpawnFar`
64 m from the player (Minecraft: never within 24 blocks, up to 128, past our sight), 14 m from other
packs' homes, each member up to `PackSpread` 5 m from the centre (triangular, as Minecraft's ±5
blocks) where it may rise (`CanRise`: dry, at least 24 m from the player, outside every one of
`Skeletons.Lights`, the game's lantern in the hand over `LanternRadius` 12 m, as Minecraft's block
light 0; and in the dark). The dark is the night, or by day the shade of thick boughs (`Shaded`: at
least `ShadeTrees` 7 trees that cast a shadow within `ShadeRadius` 6 m, about 2% of the ground round
the start: Minecraft's monsters spawn in dense woods by day too); `Skeleton.InDark` is worked out each
step, and only those in the dark fight: in the sun they flee to where they rose and sink, but one that
reaches the shade by day stays there (Minecraft's skeletons seek shade; burning was not copied).
Gone as Minecraft's (`Rising` on): past `SpawnFar` at once; farther than `LonelyFar` 32 m for more
than `LonelySeconds` 30 s (`Lonely`, cleared when struck) one chance in `LonelyChance` 800 a
twentieth of a second (2.5% a second; the check saw one go after 91 s); they sink (`Vanishing`).
Out of sight (23 October 2026, "la notte vedo gli scheletri nascere e sparire continuamente"): packs
rise, and skeletons go, only farther than `ViewCone` 1.4 rad from where the view looks
(`Skeletons.ViewFacing`, the game's `LookDirection`; NaN in the checks: all unseen); seen, they
stay. By day one in the shade never steps into the sun (`Moved` refuses the step: it stands at the
edge facing the player); it used to step out, flee back in, notice the player and turn again,
trembling at the wood's edge. Wander points by day are in the shade too. Blocked by a trunk, a wall
or the water (a step that gets less than 0.4 of its length on), `Steer` goes round by a side kept
`DetourHold` 1.2 s, turning 0.5 to 2 rad until a step gets on (they stuck against trunks among dense
trees: the check walks one past a thick trunk from 8 sides, 2 of 8 got by before).
On the old paths and burnt by the sun (23 October 2026, the user's wish: none by day, not even in the
shade; at night not seen rising but walking the paths slowly, alone, in twos or more, as if they had
somewhere to go, the sight of the player blinding them with rage; in the sun hurt, the bar going down
slowly, glowing, then black, bursting into earth and bones). `Rise` now only at night: a pack comes on
a path (`AncientWorld.TrailsNear`, the introductory one too) `MarchNear` 40 (30 until the user found them
too near, then 50) – `MarchFar` 110 m away (120 until 24 October 2026), by no light, unseen (`Unseen`, 24 October 2026: out of the view, or past `FarUnseen` 95 m, or hidden from the eyes by the land, sampled every 3 m; their light comes on over `SkeletonLightIn` 3 s), where the trees are built (`TreeField.Built`, not the whole 950 m `Ready`), the most ahead of where the player goes (smoothed `_motion`, or the view standing) of `PlaceTries` 40, `TowardShare` 70% walking toward the player. The user ran many paths at night and met none: only out of the view, at 50–80 m, going either way and gone past 100 m, they came behind a player on the run and stayed there; a check now runs the paths all night at 6 m/s and meets 3 of the 4 packs (6 seen ahead within 40 m), and in the game, standing at the start, one came at 80 m within 3 minutes. Already `Marching`. A
rare meeting (the user: "un incontro raro", other creatures will people the world, skeletons will keep to
paths, ghost villages and towers): the first pack of a night `FirstPack` 2–6 s after it falls (also when the time is turned back with R; 6–40 s until the user, turning the time back to night, found none for minutes), the others `PackWait`
40–100 s apart, the wait running `EmptyHurry` 3 times as fast while none is alive within `MarchFar` (150–330 until the user wanted the rounds more often, then 60–150 until 24 October 2026:
"Non riesco mai a trovare uno scheletro. Aumentiamo la probabilità che questi si palesino del 50%", half
as many packs again; the checks set 0), at most `MostAlive` 7 (was 9, then 5) and `MostNear` 5 within 50 m; the check
sees 11 packs in a night of 15 minutes standing, the first after 1 s, and 14 met running the paths (9 packs and 6 met before the hurry and the nearer 40–110 m; 3 of 4 earlier). Packs: 1 (40%), 2 abreast (35%), 3 or 4 in rows
of two (`RowGap` 2.2 m, `Abreast` ±0.85 m), one pace for the pack (`MarchSpeed` 0.85 m/s times 0.8–1.2;
about 0.87 m/s kept), each steering `MarchAhead` 2 points ahead and hurrying or slowing to its place.
A pack born where a path went to and fro on itself walked on the spot (the average pace read 0.44): the
paths were mended at the source (`Trail.MostBend`, world.md); a cleaned copy of their points, used for a day, is gone.
Packmates keep only `PackApart` 1 m
apart (1.6 wedged one against a trunk by the path), and one held up (`Held`) closes in to the middle of the
path over `HeldInFile` 0.6 s, in file, until it is past; the check wants each one 15 m on in 30 s. Their
legs keep to the pace: `SkinnedAnimalRenderer.MatchWalk` (rendering.md). At a path's end (`TurnAtEnds`) the pack goes on along a path that ends within 10
m, by chance, else turns back with the rows reversed. Noticing is as before (9 m, ±60°, or struck); lost,
one goes back to the nearest point of its path and walks on. At a path's end also when it stands within 2.5 m of the last point (its count along the path, kept from the way it went, fell short and one waited there for ever). Gone only past `MarchGone` 140 m, unseen
(no lonely chance). 56% of the land is within 120 m of a path (36% within 80 m before; the network has a joint every 512 m):
elsewhere nights are empty. No `Spawn_Ground` for them. The sun (`!InDark`, worked out in each one's own
step: done before the step, newcomers counted as in the sun for a moment) sets any of them on fire
(`Burning`; the dawn flight and `Fleeing` are gone): it drops its turn, forgets the player (`Aware` off) and,
the user's wish, runs about wildly (`Panic`; "caotica... momenti in cui scappano, altri in cui girano in un
senso, altri in cui sembra che si girino a destra e poi a sinistra"): spells by chance of bolting nearly
straight (`BoltSpeed` 7 m/s, 35%, 0.5–1.3 s), running round (`CircleSpeed` 5.5 m/s, 2.5–4.5 rad/s either way,
35%, 0.8–1.8 s) or lurching (`WhipSpeed` 5 m/s, `WhipTurn` 7 rad/s flipping every 0.18–0.4 s, 0.7–1.5 s);
first round circles at 2.6 m/s were too slow for the user. The check sees 63 m in 12 s (5.3 m/s), 15
turns of way, all three spells, up to 24 m off. Sword blows hurt and throw it back but do not stop
it. It burns to the end, even in the shade (my choice): `Burn` += 1/`BurnSeconds` 12 s, the health as much
of ten, no mending (`BurnSeconds` 6 s since the user halved the agony: half the health in 3 s, the burst at 7.4 s; with half the time it shows two or three of its spells). Burnt out, `Burnt` for `CharSeconds` 1.3 s (trembling 3.5 cm, untouchable), then
`Crumbled` and gone; the host throws darkened bone, charred and earth chips (`Debris.Burst`) and a cloud
(`Debris.Dust` at three times the grain). Looks: wrapped in flames (`World/Flames`, drawn by
`SlashRenderer`: `FlameRate` 180 tongues a second per skeleton, 0.5 m tall, born over its body up to 1.15 m
and left behind as it runs, rising and dying in 0.3–0.65 s; a fan of 12 triangles from a bright heart to a
black rim, added in, yellow to orange to dim red), and darkened (object shader's `uCharred`, `Charred` from
the burn: the albedo down to (0.27, 0.24, 0.22) of itself, the bones' pale glow gone, the eyes still
shining). Rejected by the user ("non mi piace"): an orange glow of the bones and a char to black. Softer
flames (110 a second, rounder, paler) read as puffs of light in full sun. The ghostly light turns to a
flickering (1.2, 0.55, 0.16) (2.4 yellowed the path by day), a few embers (`Sparks`) fly, the bar turns
orange. Seen in screenshots by day and at dawn (`ALONE_SKELETONS=1`); at dawn in Release with 2–4 on fire,
350 FPS against 347 without (vsync off, Windows).
Seen in screenshots: a pack of four walking a path at night (`ALONE_SKELETONS=2`).
Before (22 October): from 8 s after nightfall a group of 1–3 every 9 s at 30–45 m, close together, and only
unaware ones past 90 m sank away. Each faces a random way and is
unaware (`Aware` false): it wanders within 8 m of where it rose, walking to a point and lingering
1.5–5 s while slowly turning. It notices the player only within `NoticeRange` 9 m and
`NoticeCone` ±60° of its facing, or when struck; then it alerts its group (within 20 m) and, aware,
sees omnidirectionally to 20 m as before. Losing the player past 50 m makes it unaware again and it
walks back to its home. `Summon` (checks,
combat start) still makes aware ones. Rise 1.6 s, dawn return 5 m/s then sink. Pace 0.8–1.2, chase
4.5 m/s, wander 1 m/s; dry ground, tree/architecture collision and separation remain. Death lasts 4.5 s, sinking over the final 1.3 s. Pooled models, hand attachments,
glowing eyes, pale bones and the 9 m green-white light are retained.

Checks cover charge/release through damage and knockdown/get-up/chasing, normal hits with survival,
contact/height/range/cooldown, no damage while down, interruption, ten light hits to kill, waiting
opponents, recoil at varied frame rates, wall blocking, and nonpersistent direction assistance.
