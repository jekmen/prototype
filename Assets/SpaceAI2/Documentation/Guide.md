# SpaceAI 2 | User guide

SpaceAI 2 provides flight control, combat decision-making, formations, turrets, projectiles, missiles and ship damage for Unity. This documentation uses paths relative to `Assets/SpaceAI2`. For an existing 1.x project, see [Migration.md](Migration.md).

## Installation

1. Start with a **3D Built-in Render Pipeline** project. The demonstration shaders target Built-in. URP and HDRP would require a material and effects port. Use **Linear** color space for the intended lighting. The sky and fighter materials require shader model 3.5. The tested graphics API is Direct3D 11.
2. Import the whole `Assets/SpaceAI2` folder, including its profiles and meta files. Keep this location for the ship wizard and effect baking tools. No external post-processing package is required.
3. In **Project Settings → Player → Active Input Handling**, use the input setup below. Restart Unity if prompted. Click the Game view before using keys.
4. Open `Scenes/Quickstart.unity` and press Play. Two wings of six fighters contest a trade route. Bastion and three of the fighters escort two Meridian freighters. Reaver hunts the convoy. Look for an event feed in the upper left. Press Tab to change ships and F3 to toggle the AI overlay.

| Environment | Setup |
| --- | --- |
| Tested desktop editors | Unity 2022.3.62f3 and 6000.3.9f1 on Windows. The desktop builds target Windows x86-64. |
| Input Manager (Old) or Both | Uses `UnityEngine.Input` and the standard Mouse X and Mouse Y axes. Keep those axes in the Input Manager. |
| Input System Package (New) | Install Unity's Input System package. Tested with 1.14.0, keyboard and mouse, processing events in Dynamic Update. The optional `SpaceAI2.InputSystem` assembly registers the backend at startup. No input action asset is required. |

Both input paths use the existing keyboard and mouse bindings. Key codes refer to physical keys in the new backend. For a gamepad or custom actions, drive `ShipMotor.Input` and the weapons directly with a controller of your own.

## Quick start

1. Add one `Prefabs/SpaceAI Systems` and one active camera with an Audio Listener. Place `Fighter` and `Fighter Red` a few hundred metres apart. The supplied Patrol and Pirates factions start hostile. Press Play to watch them engage.
2. To create a ship, select a model and use **Tools → SpaceAI2 → Create Ship From Model**, or add `SpaceShip` to an empty GameObject and parent the model under it with the nose along +Z.
3. Assign a ship profile and choose **Control**. Setup configures the motor and Rigidbody, fits a default collider if needed and adds health when **Destructible** is on. AI adds `AIPilot` and `CombatBrain`. Player adds `PlayerPilot`.
4. Choose the pilot, weapon and missile profiles. **Apply setup** assigns profiles to the forward gun and launcher. Clearing a weapon or missile field disarms that component and keeps its muzzle or rail transforms. The component remains available for rearming. Turrets have their own loadout.
5. Assign factions, or leave them empty and use **Team**. With both factions assigned, their relationship determines hostility. If either ship lacks a faction, distinct team numbers are hostile. Two Patrol fighters stay allied when only their team numbers differ.

Setup runs in `Awake` and from the inspector. After editing profiles in code, call `ship.ApplySetup()`. Changing **Control** keeps the previous controller components. Disable or remove the previous controller before flying with the new one. Set the **Pilot** profile on `SpaceShip` to change AI skill. When assigned, this value takes precedence over the local `AIPilot` profile at setup. For fully manual configuration, leave the ship profile on `SpaceShip` empty and configure the individual components. The scene services can be created on demand. The supplied systems prefab also assigns the tracer, trail, audio and effect assets.

### Troubleshooting

| Symptom | Check |
| --- | --- |
| Pink hulls or an absent shield | Check that Graphics and the active Quality level both use Built-in, then reimport the complete folder. |
| A ship has no thrust after a repair | Restore its engine subsystems as well as hull health. See [Corvettes and freighters](#corvettes-and-freighters). |
| Keys do nothing | Focus the Game view and check Active Input Handling. Press F in Dogfight to take the controls. Click to recapture the mouse after Escape. |
| Missing sound or doubled sound | Keep one enabled Audio Listener and one systems prefab. Check the Combat Sounds asset and mixer routing. |
| Camera stays fixed in your own scene | The two fighter prefabs supply ship logic. Add a `ChaseCamera` and assign its target, or use your own camera rig. |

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
| `FormationProfile` | Eight built-in formations or custom 3D slots, spacing, changes of shape, leader pace and rejoin distances. |

## How the AI works

- `AIPilot` steers with lead and lag pursuit, keeps a firing solution and avoids obstacles and other ships.
  It checks the current velocity and the projected turn. When both paths clear, it checks the route back
  to the requested course before easing out of the turn. Emergency braking and lateral thrust take effect
  immediately. **Stick Response** controls how quickly the pilot changes steering inputs.
- `CombatBrain` decides: every tick it scores behaviors — patrol, intercept, pursuit, yo-yo, defend, extend, head-on,
  merge, formation, missile evasion, attack runs on large ships, orders, flee — and switches with hysteresis. Target selection
  weighs distance, angle, threat, damage and how many allies already engage that target. Each pilot's choice
  is visible to the next pilot in the same frame. Changing targets resets the pilot's patience.
  A recent hit on a damaged hull makes a short breakaway more likely. The pilot extends
  for up to five seconds, stops once clear of gun range and waits at least ten seconds between starts.
  A patrol that loses contact far from its area boosts back once aligned. During a head-on pass,
  the pilot commits to one side until the ships separate.
- `Formation` assigns stations relative to a leader. Wingmen fly to their stations using their own motors.
  Their pilots still handle missile threats, traffic and obstacles.
- Large ships carry `ShipTurret`s (guns, flak, point defense against missiles) and `Subsystem`s (engines, weapons,
  shields) that fighters target by the pilot's or the wing's priority. Set `CombatBrain.PriorityOverride` (for
  example `TargetPriority.Turrets`) to make a pilot hit only that kind of part; it moves on to the next one as each
  is destroyed. A subsystem's hitbox may sit inside the hull collider: shots that hit the hull carry inward as far
  as the hull's thinnest half and damage the first hitbox on their line. Pilots aiming at a part don't spray, and
  their wing guns converge at the target's range.

### Flights and formations

#### Automatic flights

The **SpaceAI Systems** prefab groups nearby allied AI ships automatically. For a custom `SpaceAIWorld`,
enable **Automatic Formations** and assign **Flight Profile**. The default **Join Radius** is 1,100 m.
**Flight Size** counts the leader and defaults to five ships. Choose a limit from 2 to 12.
Clear **Allow Auto Formation** on an individual `CombatBrain` to keep that ship independent.

Ships on a route or moving to a destination can lead a flight and keep their orders. Assigned escorts
get priority over volunteers. Among patrolling ships, slower and larger hulls tend to lead. A convoy
uses the escort shape. One wingman stays close to the leader while the others can intercept nearby threats.
When the leader drops out, an eligible wingman can take over. A ship that stays outside the wider
separation range for six seconds leaves the flight and can join another one.

Player ships and manually assigned crews stay out of automatic flights. `CombatBrain.AutomaticFlight`
returns the flight for both leader and wingmen. `CombatBrain.Formation` identifies a wingman's assignment.
`SpaceAIWorld.AutomaticFlightCount` reports the number of active automatic flights.

#### Manual flights

Put **Formation** on a separate GameObject that survives the loss of the leader. Assign a **Leader**
(`SpaceShip`, AI or player), the allied **Wingmen** (`CombatBrain`, one entry per pilot) and a profile.
Start with `Profiles/FormationFlight` for fighters. Give the leader a move order, route or patrol area.
To build a flight from code, call `flight.Setup(profile, leader, wingmen)` once. The next AI update assigns stations.

| Action | Effect |
|---|---|
| `flight.SetShape(FormationShape.Diamond)` | Change this flight's shape. A second command blends from the current station positions and velocities. `UseProfileShape()` restores the shared preset. |
| `HoldFormation()` or `Return()` | Keep station and defend the flight against attackers. |
| `Cover()` | Also engage enemies within **Cover Radius** of the leader. |
| `Attack(target, TargetPriority.Engines)` | Send the wingmen against a hostile ship. Omit the priority to use normal subsystem selection. |
| `SplitPairs()` | Element leaders pick targets independently. Each partner follows its element and prioritizes attackers threatening its leader. |
| `Regroup()` | Break pursuit and gather in the selected shape. Normal protection resumes when everyone is in place or **Rejoin Time** expires. Explicit forced targets still take priority. |

**Pairs** as a shape keeps the flight together. **Split pairs** lets the elements separate in combat.
The leader gets the nearest available wingman. Each remaining element leader then picks the closest free partner.
Wingmen may fire on their partner's target without leaving station. They break away for direct threats to their
pair and return when separated by more than **Pair Radius** (at least twice the formation spacing).
Slot 0 covers the flight leader. Slots 2, 4 and so on cover the preceding station. Use `ShipAt(slot)`
for the occupant and `PairLeader(slot)` for the ship a pilot is covering. If the leader goes down, a
surviving pilot takes over its navigation order. A respawned AI leader returns as a wingman.

**Spacing** and **Vertical Step** are in metres. Both automatic and manual flights expand the layout
to fit the ships' radii and traffic clearance. Set **Radius** on each `ShipProfile` to enclose the hull.
Check `flight.EffectiveSpacing` for the resulting spacing. The shared preset stays unchanged.
After changing hull radii in code, call `flight.RefreshLayout()`.
**Transition Time** is a minimum. Long moves take more time according to **Transition Speed**.
**Frame Turn Rate** limits how quickly the whole formation follows a bank or turn. **Automatic Column**
narrows a holding or regrouping flight during obstacle avoidance, then restores its shape after **Clear Delay**.
**Break Distance** marks a straggler and **Join Distance** clears that state. Keep the join distance smaller.

Select the flight in the Scene view to inspect its stations. **Create custom profile from these stations**
saves a copy with draggable handles in leader space. Editing a shared custom profile affects every flight using it.
After editing `CustomSlots` in code, call `RefreshLayout()`. In Play mode the inspector also offers live orders.

### Coordinating attacks

`PilotProfile.Teamwork` sets how strongly a pilot prefers an unengaged fighter and helps allies under pursuit.
The rookie, veteran and ace presets use 0.25, 0.65 and 1. A pilot looks for a hostile behind an ally and
pointing toward it within gun range. Escorts also prioritize fighters targeting their charge.

A second pilot is more likely to join to give cover, return fire or finish an unshielded fighter at or below
35% hull within gun range. A third pilot usually looks elsewhere. These preferences allow a wing to engage
the last enemy together. Large ships can draw several attackers on separate approach lines.
`ForcedTarget` and explicit wing attack orders take precedence over the scoring rules.

## Scripting

These fragments assume `using UnityEngine` and `using SpaceAI2`. Use them in a method after initialization with references to your ships, their components and the desired profiles. The orders below are alternatives. Each new order replaces the previous one.

```csharp
ship.Team = 1;                         // team fallback when a faction is absent
brain.ForcedTarget = enemy;              // attack this ship while it lives
brain.ForcedSubsystem = enemy != null && enemy.Subsystems.Count > 0 ? enemy.Subsystems[0] : null;
formation.Attack(capitalShip, TargetPriority.Engines);
var part = capitalShip != null && capitalShip.Subsystems.Count > 0 ? capitalShip.Subsystems[0] : null;
launcher.Lock(capitalShip, part);        // null part targets the whole ship
if (capitalShip != null && launcher.CanLaunch) launcher.Launch();
SpaceShip nearest = SpaceAIWorld.Instance.Registry.FindNearestEnemy(ship, 3000f);
```

### Factions

A `Faction` asset (**Create > SpaceAI2 > Faction**) names a side. Put it in the ship's **Faction** field. Ships of
one faction never fight each other; toward other factions each asset sets a **Default Stance** and per-faction
**Relations** (hostile, neutral or friendly). When two factions list each other differently, the less friendly
stance wins. AI ships attack only hostile ships, guard friendly ones and leave neutrals alone, so a neutral
faction with `CombatBrain` just patrols until something attacks it. When either ship lacks a faction, different teams fight.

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
The `SpaceAI.Recruitment` marker covers automatic flight membership. The coordinator scans up to four pilots
per frame using the existing spatial registry. It preallocates flights for the initial population and reuses
them as crews change. Spawning more ships than the initial capacity can grow the pool.
The `SpaceAI.Formations` marker covers station updates between sensing and steering. Each flight reuses
its buffers. Slot assignment and path separation run when the layout or roster changes. Automatic Column
reads the existing obstacle maneuvers and adds no physics probes.
To measure your target hardware, start with the supplied Dogfight scene (ten fighters per side). Use a standalone Development Build and attach the Unity Profiler with Deep Profiling off. Let the pools warm for 15 seconds, then record 60 seconds from the same camera at a fixed resolution, quality level and frame cap. Repeat three times. Record CPU, GPU, editor version, active ships, median and 95th-percentile frame times, GC allocations and the physics cost. Compare changes using the same settings. The camera's `PerformanceOverlay` separates AI, projectile and missile time. Rendering, physics and other scripts also contribute to the total frame cost.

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

The demo scenes use `Profiles/Combat Sounds.asset` on `CombatEffects`. The 12 clips are 16-bit mono PCM. Seven original weapon clips use 44.1 kHz.
Five play on firing. The other two play on shield and hull or surface impacts.
The rocket launch, three explosions and four-second engine loop use 48 kHz. Only the engine loops.
Assign one active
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
The effect builder preserves the authored corvette muzzle flashes and explosion prefabs.
`CombatEffects` is part of the `SpaceAI Systems` prefab; the Create Ship wizard adds it to any scene with weapons.

## Prefabs and demo scenes

| Prefab | Contents |
|---|---|
| `SpaceAI Systems` | `SpaceAIWorld`, `ProjectileSystem`, `MissileSystem`, `CombatEffects`, one per scene |
| `Fighter` | Patrol Vigil with twin side guns and a veteran AI pilot |
| `Fighter Red` | Pirate Umbra with forward gun rails. This variant changes the airframe, materials, instruments, muzzle positions, firing effects, exhaust and shield |
| `Player Fighter` | Patrol Vigil with `PlayerPilot`, a cannon, heat seekers, cockpit instruments and a `Cockpit Eye` camera point |
| `Ordnance/Cinder`, `Vector`, `Wisp`, `Leviathan` | Renderable missile models for hangar displays or custom launch rails. In flight the simulation draws the profile meshes in batches. |
| `Bastion` | 42.62 m patrol corvette with eight Sentinel turrets |
| `Reaver` | 35 m pirate corvette with eight Ravager turrets |
| `Sentinel Turret`, `Ravager Turret` | Reusable twin guns with independent targeting, recoil and subsystem damage |
| `Transport` | MF-47 Meridian, a 137.28 m Traders freighter with four Sentinel point defense turrets and three engines, `Passive` |

| Scene | Shows | Keys |
|---|---|---|
| Quickstart | Six Vigil and six Umbra fighters, two Meridian freighters, Bastion as escort and Reaver as attacker. Includes an event log, respawns and an AI overlay. | Tab, F3 |
| Turret Strike | Six fighters attack Reaver. Switch priority between turrets, point defense, engines and hull. Repair the target or switch camera. | 1–4, R, Tab |
| Corvette Duel | Bastion and Reaver follow opposing patrol routes. Tab changes ships and F3 toggles the AI overlay. Both ships respawn after destruction. | Tab, F3 |
| Fighter Showcase | Inspect Vigil and Umbra side by side or select one fighter to view its cockpit and fire its guns. | 1–3, C, F, Space, H |
| Flight School | Two flights of six fighters fly the same course. Watch both from above or ride along with any pilot. | 1–8, Space, P, R, B, V, Tab, C, H, F3 |
| Dogfight | 10 vs. 10 in two fields of 300 asteroids each. G cycles automatic flights, split pairs, regroup and free combat. Four aces carry radar missiles and six veterans carry heat seekers. | Tab, Shift+Tab, F, C, G, R |
| Dogfight Player | Start in a Vigil cockpit. Reaver fights for the pirates. Point the nose at one of its HUD-marked subsystems to lock missiles on it. | C, R |

Ships start at rest. Hold W to accelerate or S to brake to a complete stop. Release both keys to keep
the selected speed. Shift temporarily boosts the ship. Taking over a moving AI ship starts from its current speed.
The supplied ship profiles have **Min Speed** set to zero. Set a positive minimum for a ship that must keep moving.
For a custom controller, `ShipInput.Idle` requests minimum speed. A throttle value of zero requests cruise speed.

`PlayerPilot` flies with a mouse stick (A/D strafe, Q/E roll, Space recenters, Esc frees
the cursor), fires the guns on the left button and launches a missile on the right. The seeker picks the enemy
closest to the nose within twice the missile's lock angle and locks once it is inside the lock cone for the lock
time. `FlightHud` frames the target in yellow while locking and red when locked. Lead rings appear within
1.5 gun ranges, dim beyond gun range and turn red when aligned with the sight.

In Fighter Showcase, drag with the left mouse button to orbit and scroll to zoom. Keys 1, 2 and 3 select Vigil, Umbra and the pair. C enters the selected cockpit and F fires the guns. Space toggles rotation and H toggles hints. `ShowcaseLighting` adds a highlight roll-off and quarter-resolution bloom only to this camera. Adjust **Bloom** and **Threshold** or disable the component for an unprocessed view.

In **Flight School**, keys 1–8 select wedge, diamond, line abreast, column, box, echelon, pairs and escort.
Space toggles the ten-second cycle. P splits the flight into pairs and R recalls them. V switches flights and
B frames both. Drag with the left mouse button to orbit and scroll to zoom. Tab cycles through the ships and
back to the overview. C toggles the cockpit while following a ship. H hides the hints and F3 shows AI decisions.

### Fighter cockpits

In **Dogfight**, Tab selects the next fighter and Shift+Tab jumps to a live fighter on the other team.
Press F to fly the selected fighter with its current weapons and health. Press F again to return control
to the AI before changing ships. **Dogfight Player** starts in Vigil and keeps you in that seat.
C toggles cockpit and chase views. The chase view shows the demo diagnostics.

The banking model carries its own canopy, deck, displays and sight. `FighterCockpit` links the **Eye**, **Flight Deck**, **Static Displays** and **Interior** references. `ChaseCamera` instantiates the instrument prefab from `Content/Fighters/Vigil` or `Content/Fighters/Umbra` only for the occupied seat. The dynamic instruments replace the static displays while the pilot is aboard. Keep each prefab paired with its own deck. The combat scenes use a 70° vertical cockpit field of view and Fighter Showcase uses 76°.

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

Bastion has a unit-scale physics root. The Hull child carries the 1.2 scale for the model and turret mounts. The root colliders are already sized in metres. Keep the nozzle positions and shield
dimensions in model space. The profile's 23.2 m avoidance radius is in world space.

Reaver is 35.12 m long at unit scale. Its 19.1 m profile radius includes the swept tips of the engine
shrouds. The hooked nose has a separate lower collider. The eight Ravager mounts and the split exhaust
outlets retain their original positions.

`ShipEffects` places three exhausts on Bastion. The two outer drives use three plasma arcs each, aligned with
the curved petals. The centre nozzle uses the rectangular `Bastion Linear Exhaust`. On Reaver, **Split chevron**
starts two sheets of plasma at the angled lips of each nozzle and merges them downstream. Adjust
**Heat refraction** and **Shock cells** on the corresponding plasma material to tune the wake.

### Fighter hulls

Choose `Fighter` for Vigil and `Fighter Red` for Umbra. Faction changes affect combat relationships while the chosen prefab determines the airframe. The model banks separately from the Rigidbody. Preserve the muzzle transforms and the local nozzle positions when editing it.

Each LOD group has seven renderers at the nearest level. The hull, canopy, cockpit, displays, drives, guns and sight have separate meshes. The next two levels each use a combined exterior mesh. The table counts imported triangles, before view-dependent culling or material passes.

| Fighter | Hull only at LOD0 | All LOD0 meshes | LOD1 exterior | LOD2 exterior |
| --- | ---: | ---: | ---: | ---: |
| Vigil | 28,286 | 98,571 | 20,231 | 10,484 |
| Umbra | 56,329 | 117,059 | 25,498 | 12,223 |

Transitions are at 18% and 6.4% of screen height before LOD bias. Use **Maximum LOD Level** 0 to see all three levels. If a quality preset skips every level, `ShipBank` adds references to the closest mesh in the skipped slots at startup or forces the coarsest level if the group would exceed eight slots.

`SpaceAI2/Flight Paint` combines livery, emission, finish, grain, ambient occlusion and normal maps. Finish stores coat, roughness, metal and variation in RGBA. Keep separate normal and occlusion maps for the hull and flight deck. The distant exterior uses a single UV layout. Each fighter folder under `Content/Fighters` holds its model, materials, textures and instrument prefab.

The asteroids use six rock meshes and three materials from `Content/Asteroids`. The Dogfight backdrop adds another 150 rocks. Dogfight Player uses a single 300-asteroid field and the same backdrop.

The sky material at `Content/Skybox/SpaceSky.mat` combines a nebula panorama with procedural stars. Use the material settings to adjust density, brightness, size in pixels and rotation.

Moving from SpaceAI 1.x? See [Migration.md](Migration.md).
