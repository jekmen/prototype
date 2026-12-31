# SpaceAI 2 — Guide

Space combat AI for Unity 2022.3+: physics flight, dogfighting, formations, guns, turrets, missiles and point
defense, built to run hundreds of ships. Everything lives in the `SpaceAI2` namespace.

## Quick start

1. Open `Scenes/Quickstart` and press Play. Two wings of six fighters contest a trade route through an asteroid field. Bastion and three fighters escort two Meridian freighters. Reaver hunts the convoy. The feed at the top left comes from the ships'
   UnityEvents, F3 toggles the AI overlay, Tab switches the camera.
2. Drop the prefabs from `Prefabs` into your own scene: `SpaceAI Systems` once per scene, then `Fighter`
   (blue team), `Fighter Red`, `Player Fighter`, `Bastion`, `Reaver` or `Transport`. Change pilot, weapon, missile and team on the
   instance's `SpaceShip`.
3. To make your own ship, select a model and run **Tools > SpaceAI2 > Create Ship From Model**, or add one component
   by hand:
   - Add `SpaceShip` to an empty GameObject with your model as a child (nose along +Z).
   - Assign a **Ship profile**. With a profile assigned the ship adds and configures the rest itself:
     `Rigidbody`, `ShipMotor`, a collider (if it has none), `ShipHealth`, `ShipGun`, `MissileLauncher`,
     and `AIPilot` + `CombatBrain` or `PlayerPilot`, depending on **Control**.
   - Pick a **Pilot** (skill), **Weapon** and **Missile** profile. Empty weapon or missile = no gun or launcher.
   - Set **Team**. Ships on different teams fight each other.
4. Press Play. The scene services (`SpaceAIWorld`, `ProjectileSystem`, `MissileSystem`) are created on demand; the
   `SpaceAI Systems` prefab and the wizard add them up front with tracer, trail and effect assets assigned.

Setup never removes components: switching Control from AI to Player leaves the AI components for you to delete.
A ship without a profile on `SpaceShip` is configured entirely by hand.

## Create Ship From Model

**Tools > SpaceAI2 > Create Ship From Model** takes a model asset or a scene object and builds:

- a root with `SpaceShip` and the chosen profiles, the model as the `Model` child (with optional rotation so the nose
  faces +Z) and `ShipBank`, which leans the model in turns without touching physics;
- a sphere, box or convex mesh collider fitted to the model's renderers (colliders on the model are removed);
- gun muzzles at the nose and missile rails under the hull, as child transforms you can move;
- the `SpaceAI Systems` prefab if the scene has no services, and optionally a prefab of the ship.

It warns when the model's size differs a lot from the profile's radius: the AI keeps distance and avoids traffic by
the profile radius, so big ships need their own profile.

## Profiles

All tuning lives in ScriptableObjects (**Create > SpaceAI2 > …**). Examples are in `Profiles/`.

| Profile | What it sets |
|---|---|
| `ShipProfile` | Speeds (min, cruise, max, boost), acceleration, pitch/yaw/roll rates, turn response, grip (how fast velocity follows the nose), strafe speed, hull, shield, radius. |
| `PilotProfile` | Skill: aim error, fire tolerance, spray, turn skill, reaction time, hysteresis and commit time between behaviors, missile warning delay, break timing, aggression, caution, patience, subsystem priority. `PilotAce`, `PilotVeteran`, `PilotRookie` are tuned presets. |
| `WeaponProfile` | Gun or turret weapon: damage, blast radius (flak), fire rate, muzzle speed, range, spread, tracer look, or a hitscan beam. |
| `MissileProfile` | Missiles and torpedoes: guidance (heat, radar, unguided), lock time and cone, salvo, speed, turn, fuel, countermeasure resistance, warhead, whether point defense can shoot it, and the model drawn for it (a box without one). |
| `FormationProfile` | Wedge, echelon, diamond or custom slots, spacing, break-up and rejoin rules. |

## How the AI works

- `AIPilot` flies: it steers toward an aim point with lead and lag pursuit, keeps a firing solution, avoids
  obstacles with a forward probe and evasive maneuvers, and keeps clear of friendly traffic.
- `CombatBrain` decides: every tick it scores behaviors — patrol, intercept, pursuit, yo-yo, defend, extend, head-on,
  merge, formation, missile evasion, attack runs on large ships, orders, flee — and switches with hysteresis. Target selection
  weighs distance, angle, threat, damage and how many allies already engage that target. Each pilot's choice
  is visible to the next pilot in the same frame. Changing targets resets the pilot's patience.
  A recent hit on a damaged hull makes a short breakaway more likely. The pilot extends
  for up to five seconds, stops once clear of gun range and waits at least ten seconds between starts.
  A patrol that loses contact far from its area boosts back once aligned.
- `Formation` leads a squad: wingmen hold slots, break off to engage and rejoin. Orders: `HoldFormation()`,
  `Cover()`, `Attack(target)`, `Attack(target, priority)`, `Return()`.
- Large ships carry `ShipTurret`s (guns, flak, point defense against missiles) and `Subsystem`s (engines, weapons,
  shields) that fighters target by the pilot's or the wing's priority. Set `CombatBrain.PriorityOverride` (for
  example `TargetPriority.Turrets`) to make a pilot hit only that kind of part; it moves on to the next one as each
  is destroyed. A subsystem's hitbox may sit inside the hull collider: shots that hit the hull carry inward as far
  as the hull's thinnest half and damage the first hitbox on their line. Pilots aiming at a part don't spray, and
  their wing guns converge at the target's range.

### Coordinating attacks

`PilotProfile.Teamwork` sets how strongly a pilot prefers an unengaged fighter and helps allies under pursuit.
The rookie, veteran and ace presets use 0.25, 0.65 and 1. A pilot looks for a hostile behind an ally and
pointing toward it within gun range. Escorts also prioritize fighters targeting their charge.

A second pilot is more likely to join to give cover, return fire or finish an unshielded fighter at or below
35% hull within gun range. A third pilot usually looks elsewhere. These preferences allow a wing to engage
the last enemy together. Large ships can draw several attackers on separate approach lines.
`ForcedTarget` and explicit wing attack orders take precedence over the scoring rules.

## Scripting

```csharp
using SpaceAI2;

ship.Team = 1;
brain.ForcedTarget = enemy;              // attack this ship while it lives
brain.ForcedSubsystem = enemy.Subsystems[0];
formation.Attack(capitalShip, TargetPriority.Engines);
launcher.LockTarget = enemy; launcher.Launch();
launcher.Lock(capitalShip, capitalShip.Subsystems[0]);  // missiles home on that part
SpaceShip nearest = SpaceAIWorld.Instance.Registry.FindNearestEnemy(ship, 3000f);
```

### Factions

A `Faction` asset (**Create > SpaceAI2 > Faction**) names a side. Put it in the ship's **Faction** field. Ships of
one faction never fight each other; toward other factions each asset sets a **Default Stance** and per-faction
**Relations** (hostile, neutral or friendly). When two factions list each other differently, the less friendly
stance wins. AI ships attack only hostile ships, guard friendly ones and leave neutrals alone, so a neutral
faction with `CombatBrain` just patrols until something attacks it. Ships without a faction use **Team**: different
teams fight.

**When Attacked** decides what a faction does when a ship that is not its enemy damages one of its ships:
`AttackerShip` makes that one ship an enemy of the whole faction until it is disabled (or `Factions.Forgive`),
`AttackerFaction` turns the faction hostile to the attacker's faction, `Ignore` lets it pass. Friendly fire from
allies is ignored unless **Respond To Friendly Fire** is on.

At runtime relations are a reputation from -100 to 100 per pair of factions: hostile at -30 or less, friendly at 30
or more. Examples are in `Profiles/Factions` (patrol, pirates, traders).

```csharp
Factions.SetStance(pirates, traders, Stance.Neutral);   // a truce
Factions.AddReputation(player, traders, 10f);           // a delivered cargo
Factions.MarkHostile(playerShip, patrol);               // wanted by the patrol
Factions.RelationChanged += (a, b, stance) => Debug.Log($"{a.name} and {b.name} are now {stance}");
bool fight = ship.IsEnemy(other), ally = ship.IsAlly(other);
```

### Orders

What an AI ship does between fights is its order, set in the **Orders** section of its `CombatBrain` or from code.
Patrol is the default: the ship wanders around its patrol area. A **Route** makes it fly a `ShipRoute` (an object
with the **Ship Route** component; its children in order are the waypoints, and one route serves any number of
ships). An **Escort** keeps station behind its charge. Combat interrupts an order, and the ship resumes it after.

**Engagement** decides when the ship fights. `Attack` takes on any enemy (an escort only those near its charge or
attacking it). `Defend` fights only ships that attack it or its charge. `Flee` never fights: it runs at full boost
from enemies hunting it inside the **Flee Range** (or any enemy at close range), weaving under fire, and returns to
its route once clear. `Passive` ignores enemies and keeps to its order, leaving them to its turrets; it suits large
ships. In Quickstart the two freighters fly a loop with `Passive`. Bastion escorts the first freighter. Two fighters escort Bastion and a third escorts the freighter.
The three fighters intercept enemies within 900 m of their charge or anyone targeting it. The demo restores
escort orders when the protected ship respawns.

```csharp
brain.FollowRoute(tradeRoute);          // from the nearest waypoint
brain.MoveTo(station.transform);        // OrderCompleted fires on arrival, then the ship patrols there
brain.Escort(freighter);
brain.Engagement = Engagement.Defend;
brain.OrderCompleted += (b, order) => b.FollowRoute(homeRoute);
```

A formation follows its leader, so a route or move order on the leader moves the whole squad.

### Events

On `SpaceShip`, as UnityEvents in the inspector (**Events** foldout) and as properties for code:

| UnityEvent | Arguments |
|---|---|
| `OnDestroyed` | the ship |
| `OnDamaged` | the ship, damage |
| `OnTargetAcquired` | the ship, its new target (raised by the AI) |
| `OnMissileLaunched` | the ship, the locked target or null |

C# events for code that needs more detail: `ShipHealth.Damaged/Destroyed` (with `HitInfo`), `SpaceShip.Hit`,
`CombatBrain.BehaviorChanged/TargetChanged`, `AIPilot.ManeuverStarted/Arrived`, `ShipGun.Fired`,
`MissileLauncher.Launched`, `Subsystem.Destroyed`.

A destroyed ship is deactivated, not destroyed: call `Health.Restore()` and `RestoreSubsystems()` and reactivate it
to respawn (see `Demo/ShipEventLog`).

## Debugging

- **Gizmos** (select the object): `SpaceShip` — radius, tightest turn circles at cruise speed, gun range;
  `CombatBrain` — sensor range, patrol area, line to the target; `Formation` — slots and wingmen, broken ones red;
  `ShipTurret` — traverse sector at the elevation limits; `AIPilot` — aim point, obstacle probe, escape direction.
- **`AIDebugOverlay`** (put it on the camera): labels each AI ship with its behavior, avoidance maneuver and target,
  and lists the behavior scores of the ship nearest the screen center or the one you set as **Inspected**. F3 toggles.
- **`PerformanceOverlay`**: the asset's own cost per frame (AI, projectiles, missiles) beside all scripts and physics.
  The Unity profiler shows the same split under `SpaceAI.*` markers.

## Large worlds

Add `FloatingOrigin` to the player ship or the camera rig. Past its threshold (5 km by default) the whole scene,
including trails, particles, projectiles and missiles, shifts back to the origin. Your own systems that store world
positions outside transforms subscribe to `SpaceAI.OriginShifted` and subtract the offset. `SpaceAI.ShiftOrigin`
can also be called directly, e.g. by a networking layer.

## Performance

`SpaceAIWorld` updates all pilots from one `Update`, ships are read through per-frame snapshots, target scoring and
traffic checks are cached and staggered, and projectiles and missiles are plain arrays stepped by one system each.
With 100 v 100 ships, 300 asteroids and half the fighters carrying missiles, the AI costs about 4 ms per frame and
projectiles and missiles under 1 ms together in a release build of the editor scripts. `PerformanceOverlay` on the
Dogfight camera shows the split.

## Combat effects

Effects live in `Content/Effects`. Standard particles use Unity's **Particles/Standard Unlit** shader.
The explosions have dedicated particle shaders. The shield uses `Shield.shader` for refraction. Vigil and Umbra use `ExhaustPlume.shader` and
`SlotExhaust.shader` respectively for the plasma and heat shimmer.

| Prefab | Played for |
|---|---|
| `MuzzleFlash` | Default gun flash, tinted with the weapon's tracer colour |
| `Sentinel Flash`, `Ravager Flash` | Blue plasma lance on Bastion, amber discharge with four vent jets on Reaver |
| `HitHull`, `HitShield` | Damage to a ship, split by `ShipHealth.LastShieldDamage` |
| `HitSurface` | Shots hitting rocks and other colliders |
| `ExplosionShip`, `ExplosionMissile` | Ship deaths, missile and flak detonations; a small pop for missiles shot down, out of fuel or hitting before arming |
| `EngineExhaust` | Default looping exhaust for each nozzle |
| `Vigil Flash`, `Umbra Flash` | Patrol and pirate fighter cannon bursts, paired with the corresponding `Bolt` tracer materials |
| `Vigil Exhaust`, `Umbra Exhaust` | Blue circular jets on patrol fighters and crimson slot jets on pirate fighters |
| `Bastion Exhaust`, `Bastion Linear Exhaust`, `Reaver Exhaust` | Two blue annular jets and a rectangular centre jet on Bastion, paired red sheets of plasma on Reaver |
| `Meridian Exhaust` | Three cyan annular jets, each linked to its own engine on Transport |
| `MissileFlame` | Each missile and torpedo while its motor burns, scaled by the profile's **Width** and tinted with **Flame Color** |

`CombatEffects` (one per scene) holds the prefab references, listens to `ProjectileSystem` and `MissileSystem`,
and plays pooled copies. Effects beyond **Cull Distance** from the camera are skipped (explosions use their own,
longer distance); **Max Per Effect** caps each pool and reuses the oldest copy. World-space particles follow
`SpaceAI.ShiftOrigin`. Call `CombatEffects.Hit` or `CombatEffects.Explosion` to play effects from your own code.
With a `MissileFlame` prefab set, `CombatEffects` turns off `MissileSystem.DrawFlames`, the built-in flame and
blast spheres. Missile smoke stays a `TrailRenderer`; the `SpaceAI Systems` prefab sets its **Trail Material** to
`MissileTrail.mat`, a soft-edged particle material.

### Combat audio

The demo scenes use `Profiles/Combat Sounds.asset` on `CombatEffects`. Assign one active
`AudioListener` to the main camera. Each event has a clip, volume, pitch and audible range in metres.
Clear a clip to silence that event or clear **Sounds** on the scene component to disable combat audio.
**Output** optionally routes all sounds to an Audio Mixer group.

**Voices** sets the scene-wide one-shot limit at startup. The pool favours nearby sounds over quiet
tails and merges simultaneous shots from the same mount. One additional loop follows the most audible
engine, with pitch and volume driven by throttle, boost and remaining engine power.

### Missiles and explosions

The four missile profiles select their own meshes in `Content/Models`. `MissileHeat` uses Cinder,
`MissileRadar` uses Vector, `MissileSwarm` uses Wisp and `Torpedo` uses Leviathan. Each mesh has
one submesh and shares `Ordnance.mat` with GPU instancing enabled. `MissileSystem` fits the mesh to
the profile's **Length**, preserves its proportions and batches active missiles by profile.

**Prewarm Explosions** reserves copies of each explosion prefab over successive frames at startup.
Set it to zero to grow the pools on demand. Tune the flash, 8 × 8 fire animation, ejecta and sparks on the
prefabs. Both fire layers use frame blending. Keep the UV, UV2, AnimBlend, AgePercent and StableRandomX
particle streams in that order. `ExplosionBurst` limits the light, refractive wave and detailed debris to
**Detail Range** multiplied by the explosion scale.

On fighter death, `ShipEffects` passes the banked hull pose and velocity to the effect. `ExplosionShip`
matches the mesh on `ShipBank.Visual` to a baked wreck. Each wreck draws the fighter's exterior as one mesh
with 13 independently moving sections. Debris is cosmetic and has no collision or damage. Generic explosions
and fighters without a matching wreck use the particle layers alone. After editing the exterior LOD2, run
**Tools → SpaceAI2 → Bake Fighter Wrecks** to update the two meshes. Keep the root particle duration divided
by its simulation speed at least as long as **Debris Time** so the pool can track the entire effect.

The ship prefabs store nozzle positions and shield dimensions on `ShipEffects`. For ships without this component,
`SpaceShip` adds it at startup when the scene has `CombatEffects` and **Visual Effects** is enabled.
Turn off **Visual Effects** before play to disable the effects on either kind of ship.
`ShipEffects` puts an exhaust at each nozzle under `ShipBank.Visual`, scales it with throttle, boost
and engine power, and plays hits and the death explosion. A destroyed subsystem explodes and its model stays
charred until `Subsystem.Restore()`.

**Shield Size** sets the diameters of the ellipsoid around the model. `ShipEffects` traces the shot back from
the collider to the shield surface. The flash, sparks and refracted wave follow that point as the ship moves.
Absorbed damage controls the wave's reach and brightness. The shader draws up to four local impacts for
about a second each. Closely grouped hits share a wave. Damage that gets through still sparks on the hull.
Use **Shield Material** on `CombatEffects` to adjust the intensity and refraction in pixels on `Shield.mat`.
All shields share one background capture per camera.

On a turret with **Sliding Barrels**, assign **Muzzle Flash** on `ShipTurret`. The effect faces local +Z and
follows the firing barrel through recoil. Point defence uses 70% scale and double playback speed.
The `TurretFlash` component drives the plasma pulse and a short, shadowless point light. Edit **Duration**,
**Detail Distance** and **Light Distance** on each flash prefab. The default limits are 150 m for the plasma
and 60 m for the light. The particle flash and streaks continue to **Cull Distance**.
The matching flash material controls core colour, gas, afterglow, cross vents and intensity.

On fighters, **Muzzle Flash** and **Tracer** on `ShipGun` override the cannon visuals for that airframe.
Vigil's twin jets converge into a blue lance. Umbra vents hot gas sideways around a red bolt.
Each flash follows the selected muzzle and its firing direction as the ship banks. The near-field plasma
and light stop at 118 m and 52 m respectively. The particles use the scene's **Cull Distance**.
Both fighters share the same cannon profile. Laser and flak overrides keep their own effects.

Use **Exhaust Prefab** to select a particle system per hull. The `Vigil Exhaust` and `Umbra Exhaust` variants in
`Content/Effects` set the emission shape, colors and size over lifetime. Leave the field empty to use the scene's
`EngineExhaust`. Increase **Exhaust Scale** for large nozzles.

The fighter exhausts combine local particles with a volumetric jet. The `Plasma` child points along local +Z.
Its scale sets the width, height and full-throttle length. Place the front face inside the nozzle.
`ShipEffects` smooths thrust changes and keeps this face fixed through boost and shutdown. Edit the
`Vigil Plasma` or `Umbra Plasma` material to tune the hot core, outer plasma, intensity, shock cells and heat
refraction in pixels. On Umbra, **Inner plasma** controls the transition from the white core to the red wake.
`ExhaustPlume` mirrors the slot profile using the nozzle's local X position. Keep the exhaust root at the
nozzle and the `Plasma` child directly under it. The **Turbulence** texture (`PlasmaFlow.png`) drives
both the flow and the heat shimmer. Use a tileable RGB texture with sRGB off, Repeat wrapping and mipmaps.
Both shaders share a single background capture per camera in the Built-in pipeline.
The volume fades out at **Detail Distance** (150 m by default). Particles continue to **Cull Distance**.

Edit the prefabs directly to change the look. **Tools > SpaceAI2 > Build Effect Prefabs** regenerates the default
muzzle flash, hits, exhaust, missile flame and trail material. It creates the shield material if missing.
The corvette muzzle flashes and explosion prefabs are hand-tuned and are never rebuilt.
`CombatEffects` is part of the `SpaceAI Systems` prefab; the Create Ship wizard adds it to any scene with weapons.

## Prefabs and demo scenes

| Prefab | Contents |
|---|---|
| `SpaceAI Systems` | `SpaceAIWorld`, `ProjectileSystem`, `MissileSystem`, `CombatEffects`, one per scene |
| `Fighter` | Patrol Vigil with twin side guns and a veteran AI pilot |
| `Fighter Red` | Pirate Umbra with forward gun rails. This variant replaces all three hull meshes, the material, cockpit, muzzle positions, cannon effects, exhaust settings and shield size |
| `Player Fighter` | Patrol Vigil with `PlayerPilot`, a cannon, heat seekers, cockpit instruments and a `Cockpit Eye` camera point |
| `Vigil Cockpit`, `Umbra Cockpit` | First-person interiors for the patrol and pirate airframes |
| `Bastion` | 42.62 m patrol corvette with eight Sentinel turrets |
| `Reaver` | 35 m pirate corvette with eight Ravager turrets |
| `Sentinel Turret`, `Ravager Turret` | Reusable twin guns with independent targeting, recoil and subsystem damage |
| `Transport` | MF-47 Meridian, a 137.28 m Traders freighter with four Sentinel point defense turrets and three engines, `Passive` |

| Scene | Shows | Keys |
|---|---|---|
| Quickstart | Six Vigil and six Umbra fighters, two Meridian freighters, Bastion as escort and Reaver as attacker. Includes an event log, respawns and an AI overlay. | Tab, F3 |
| Turret Strike | Six aces attack Reaver. Switch priority between turrets, point defense, engines and hull. Repair the target or switch camera. | 1–4, R, Tab |
| Corvette Duel | Bastion and Reaver follow opposing patrol routes. Tab changes ships and F3 toggles the AI overlay. Both ships respawn after destruction. | Tab, F3 |
| Fighter Showcase | Inspect Vigil and Umbra side by side or select one fighter to view its cockpit and fire its guns. | 1–3, C, F, Space, H |
| Dogfight | 10 v 10 among 300 asteroids. Spectate either side or take control of a fighter. Aces have radar missiles and veterans have heat seekers. | Tab, Shift+Tab, F, C, R |
| Dogfight Player | Start in a Vigil cockpit. Reaver fights for the pirates. Point the nose at one of its HUD-marked subsystems to lock missiles on it. | C, R |

`PlayerPilot` flies with a mouse stick (W/S throttle, Shift boost, A/D strafe, Q/E roll, Space recenters, Esc frees
the cursor), fires the guns on the left button and launches a missile on the right. The seeker picks the enemy
closest to the nose within twice the missile's lock angle and locks once it is inside the lock cone for the lock
time. `FlightHud` frames the target in yellow while locking and red when locked. Lead rings appear within
1.5 gun ranges, dim beyond gun range and turn red when aligned with the sight.

### Fighter cockpits

In **Dogfight**, Tab selects the next fighter and Shift+Tab jumps to a live fighter on the other team.
Press F to fly the selected fighter with its current weapons and health. Press F again to return control
to the AI before changing ships. **Dogfight Player** starts in Vigil and keeps you in that seat.
C toggles cockpit and chase views. The chase view shows the demo diagnostics.

`FighterCockpit` links the **Eye** on the banking model to a separate **Interior** prefab. `ChaseCamera`
creates the interior only for the current seat. The default 70° vertical field of view frames the console.
Each cockpit combines its canopy and console into one mesh. Keep UV0 for the console texture and UV1.x
for the surface finish. Each **Cabin Mask** stores occlusion, sky lighting and edge detail in RGB, baked
from the eye point. Moving a panel in the mesh changes where it samples the mask. The cockpit material
uses the skybox's nebula panorama for reflections. The frame casts and receives directional shadows
when shadows are enabled. Keep the two renderer transforms aligned with the interior root.

`CockpitDisplays` draws the instruments as one dynamic mesh. **Instrument Type** is an 8 × 8 grid of
signed distance glyphs in the order defined by `InstrumentGraphics.Glyphs`. Import it as linear data
with bilinear filtering and mipmaps off. The centre console and side screens sit on angled mounts.
If you change their angles in the model, update `InstrumentGraphics.Console` and `SwitchBank` to match.

- The left display tracks shields and hull integrity. Hits briefly light the cockpit and the affected gauge.
- The radar points forward. Squares mark friendly contacts, chevrons mark enemies and a circle marks the
  selected contact. A square-root scale separates nearby ships. Rings show 25%, 50% and 100% of
  **Radar Range**. Contacts just outside the range stay at the rim.
- The right display shows missile inventory and distance in metres to the target or nearest hostile.
  Umbra shows lock progress above the radar. Vigil shows pilot mode and throttle mode on the hood.
- The side displays repeat commanded speed and missile readiness. The switches are decorative.

The HUD shows actual speed, heading, attitude and a pulse for each shot. The camera rests 5 cm behind
the **Eye** anchor. Acceleration and roll shift the viewpoint a few centimetres within the fixed cockpit.
Set **Instrument Sway** on either cockpit prefab to zero to disable this motion. The projected sight
stays aligned with the gun axis. `CockpitView.cginc` uses the pilot's local position for both the
frame and instruments to preserve subpixel detail far from the world origin.

### Corvettes and freighters

Add one `SpaceAI Systems` prefab to the scene and assign a `ShipRoute` to each ship's `CombatBrain`.
The pilots use `Passive` engagement to stay on their routes while the turrets select targets independently.
Each corvette deck carries two main guns and two smaller aft mounts for point defense. The Meridian
has two point defense mounts on each deck, one facing forward and one aft. Each turret is a nested
prefab with its own `Subsystem` and two hitboxes.

In Quickstart, `Freighter` and `Freighter 2` use the `Transport` prefab and follow `Trade Route`.
The twelve cargo containers share the hull's material and three LODs. Both outboard engines have
240 HP each. The centre engine has 400 HP. Each turret has 150 HP.

The shield absorbs damage first. On a direct hit, the struck subsystem takes the remaining damage.
**Hull Share** passes a fraction of what the part absorbs to the hull. Damage beyond its remaining HP
goes straight to the hull. A blast damages the hull and nearby parts, with falloff from the impact.
A disabled turret stops firing. Each engine supplies one third of the thrust and turn authority on
Bastion and Meridian, or one half on Reaver. Losing all engines leaves the ship drifting. Working guns can still fire.
Repair a single engine with `Subsystem.Restore()` or all parts with `SpaceShip.RestoreSubsystems()`.

Assign each **Nozzle Engines** slot on `ShipEffects` to the engine driving the matching nozzle.
On Bastion, Reaver and Meridian a failure switches the affected drive to a torn housing with an
exposed, cooling core. Repair switches it back and restarts its exhaust. The two versions share
one hull renderer per LOD. Enable **Independent engine damage** on the hull material and keep
**Generate Lightmap UVs** off. UV1.x is zero on fixed parts, +1 to +3 on intact parts and
−1 to −3 on their replacements, in nozzle order. All three corners must use the same signed slot.
UV1.y sets the heat of the exposed metal. **Damage effect scale** controls the scorch radius.
The wreck baker carries the same data in UV3. Each breakup retains its own snapshot of the damage.

`DriveRupture` ejects burning fuel and metal along local +Z at a failed drive or compartment.
`BreachVent` supplies the smaller leaks. `ReactorRupture` follows the ship's orientation,
spreads fuel along the spine and emits a radial shock front. Both rupture prefabs inherit the
ship's velocity and use the explosion pool. Tune their timings and particle counts on the prefabs.
Keep UV, AgePercent and StableRandomX in that order on the plasma and shock layers. **Detail Range**
on each burst limits fragments, refraction, shock filaments, rolling gas and the spill light.

At zero hull the ship leaves combat immediately. `CapitalBreakup` carries a visual snapshot along the
last velocity vector. **Overload Time** controls the chain of compartment explosions before the reactor
ruptures. **Debris Lifetime** controls the cooling and dispersal of the sections and turret mounts.
The duel camera follows this sequence. Tab can switch to a live ship at any time.

After changing either corvette's LOD1, run **Tools → SpaceAI2 → Bake Corvette Wrecks** to rebuild
its 19 sections. For Meridian, run **Tools → SpaceAI2 → Bake Merchant Wreck** to rebuild the
21 sections of `Meridian Wreck`. **Wreck Material** uses the ship's albedo
and the **Heavy sections** shader variant. Large ships with subsystems and no fracture mesh
still get the staged blasts and ejected guns.

To reuse a turret, parent it to a ship with local +Y pointing away from the deck and +Z along its resting
aim. Set **Role** and **Weapon** on the instance. The two **Sliding Barrels** are direct children of
`Yaw/Pitch`. Place their origins at the muzzle tips in the resting pose. `ShipTurret` fires in array order
and moves each barrel back along local Z. Leave the array empty to use barrel count, spacing and length.

Set **Yaw Limit** for the maximum turn to either side and **Min Pitch** / **Max Pitch** for barrel
elevation in degrees. Positive pitch points away from the deck, including on ventral mounts.
Under **Deck clearance**, **Left Yaw Stop** and **Right Yaw Stop** restrict travel toward local
−X and +X below **Clearance Pitch**. The barrels must rise to this angle before swinging over an
obstruction and turn clear before lowering. Set it above **Max Pitch** for permanent side stops.
Leave both stops at 180° for an unobstructed mount. Select the turret in Scene view to see its arcs.

The hull and each turret have separate three-level LOD groups. Triangle counts for a turret include both
barrels. Hull counts include the intact and damaged drive geometry in the mesh. All levels share
one set of base color, normal and mask maps per model.

| Model | LOD0 | LOD1 | LOD2 | Maps |
|---|---:|---:|---:|---:|
| Bastion hull | 52,099 | 14,672 | 5,650 | 4K |
| Reaver hull | 42,349 | 15,744 | 6,425 | 4K |
| Meridian hull | 52,223 | 15,631 | 4,997 | 4K |
| Sentinel turret | 12,988 | 2,822 | 808 | 2K |
| Ravager turret | 15,152 | 2,820 | 808 | 2K |

Bastion's prefab scales the hull and turret mounts uniformly by 1.2. Keep the nozzle positions and shield
dimensions in model space. The profile's 23.2 m avoidance radius is in world space.

Reaver is 35.12 m long at unit scale. Its 19.1 m profile radius includes the swept tips of the engine
shrouds. The hooked nose has a separate lower collider. The eight Ravager mounts and the split exhaust
outlets retain their original positions.

`ShipEffects` places three exhausts on Bastion. The two outer drives use three plasma arcs each, aligned with
the curved petals. The centre nozzle uses the rectangular `Bastion Linear Exhaust`. On Reaver, **Split chevron**
starts two sheets of plasma at the angled lips of each nozzle and merges them downstream. Adjust
**Heat refraction** and **Shock cells** on the corresponding plasma material to tune the wake.

### Fighter hulls

Choose the prefab to select the hull. Changing the faction or team changes combat relationships and leaves
the hull in place. Each `Model` has an `LODGroup` with three mesh renderers. Only the hull switches.
The cockpit, muzzle transforms and exhausts stay attached to the banking model.

The guns are part of each hull mesh. On Vigil, the upper and lower barrel centers sit 0.156 units above
and below each muzzle transform. On Umbra, each transform sits at the center of the rectangular rail gun
opening. Keep these positions aligned across all three levels when editing the hulls.

| Hull | LOD0 | LOD1 | LOD2 |
|---|---:|---:|---:|
| Vigil | 30,448 | 6,936 | 1,576 |
| Umbra | 21,852 | 6,434 | 1,644 |

Counts are triangles per hull. Unity switches at 18% and 6.4% relative screen height before applying
the quality setting's LOD bias. Set **Maximum LOD Level** to 0 in the active quality preset to use all three
levels in the editor. If a preset skips every level, `ShipBank` adds references to the closest mesh in the
skipped slots at startup so Unity can still switch between the three meshes. If the group would exceed
Unity's eight slots, it shows the coarsest mesh. The last level stays visible out to the camera's far clip plane.
All levels share one instanced material per hull. `SpaceAI2/Fighter Hull` uses the Built-in Standard lighting model
with a 4K sRGB base color, a tangent-space normal map and a linear mask. Mask channels store metallic in red,
ambient occlusion in green, emission in blue and smoothness in alpha. **Running lights** sets the emission color.
**Space fill** controls the cool light on the shadowed side of the hull.

The asteroids use six low-poly rock meshes and three materials from `Content/Asteroids`. The sky is `Content/Skybox/SpaceSky.mat`: a
nebula panorama with stars drawn by its shader (`SpaceAI2/Skybox/Space`), so they stay one pixel sharp at any
resolution; density, brightness, size and rotation are material settings.

Moving from SpaceAI 1.x? See [Migration.md](Migration.md).
