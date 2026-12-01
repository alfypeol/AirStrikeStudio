# AirStrike 3D Script Studio — Definitive Technical Reference & Scripting Guide

**AirStrike Script Studio** is the integrated compiler, disassembler, bytecode inspector, and authoring environment for the **AirStrike 3D**, **AirStrike II**, **AirStrike II: Gulf Thunder**, and **OpenAirStrike** engine.

The game engine drives all enemy unit AI, boss encounters, flight routes, weapon behaviors, pickups, and level events via compiled binary `.scr` files executed by the **RCSL** virtual machine.

---

## Table of Contents
1. [RCSL Virtual Machine & System Architecture](#1-rcsl-virtual-machine--system-architecture)
2. [Script Studio UI & Workflow](#2-script-studio-ui--workflow)
3. [Language Specification (C-Like Source)](#3-language-specification-c-like-source)
   - [3.1 Declarations & Script Headers](#31-declarations--script-headers)
   - [3.2 Variables, Slots & Data Types](#32-variables-slots--data-types)
   - [3.3 Complete Engine Globals Reference (24 AS3D / 28 Sequel)](#33-complete-engine-globals-reference)
   - [3.4 Complete Entity Field Map (`self`, `player`, `other`)](#34-complete-entity-field-map)
   - [3.5 Control Flow & Routines](#35-control-flow--routines)
   - [3.6 Latent Execution & Frame Delays (`latent`)](#36-latent-execution--frame-delays)
4. [Engine Entry Points, Lifecycle & Runtime Quirks](#4-engine-entry-points-lifecycle--runtime-quirks)
5. [Complete Engine API Function Catalog (85 AS3D + 16 Sequel)](#5-complete-engine-api-function-catalog)
   - [5.1 Math, Random & Bitwise Helpers](#51-math-random--bitwise-helpers)
   - [5.2 Vectors & Orientation Matrices](#52-vectors--orientation-matrices)
   - [5.3 Entity Lifecycle & Attachments](#53-entity-lifecycle--attachments)
   - [5.4 Movement, Rotation & Waypoint Navigation](#54-movement-rotation--waypoint-navigation)
   - [5.5 Environment & Terrain](#55-environment--terrain)
   - [5.6 Combat, Targeting & Weapons](#56-combat-targeting--weapons)
   - [5.7 Visual Effects, Camera & Audio](#57-visual-effects-camera--audio)
   - [5.8 Player Inventory, Upgrades & Game State](#58-player-inventory-upgrades--game-state)
6. [Binary `.scr` Container Format & Low-Level Assembly (`.asm`)](#6-binary-scr-container-format--low-level-assembly)
7. [Step-by-Step Practical Tutorials (Compiler-Verified)](#7-step-by-step-practical-tutorials)
   - [Tutorial 1: Explosive Fuel Drum / Destructible Prop](#tutorial-1-explosive-fuel-drum)
   - [Tutorial 2: Ground Convoy Patrol with Pause Delays](#tutorial-2-ground-convoy-patrol)
   - [Tutorial 3: Aggressive Attack Helicopter with Aimed Lasers](#tutorial-3-aggressive-attack-helicopter)
   - [Tutorial 4: Multi-Phase Boss Helicopter Encounter](#tutorial-4-multi-phase-boss-helicopter)
8. [Assigning, Compiling & Playtesting (F5 & F6)](#8-assigning-compiling--playtesting)
9. [Dual-Engine Test Runner, Headless Map Verification & IntelliSense](#9-dual-engine-test-runner-headless-map-verification--intellisense)

---

## 1. RCSL Virtual Machine & System Architecture

Each scripted entity in the world (including attached child entities) owns a dedicated **RCSL `ScriptThread`** executed synchronously by the engine's simulation loop.

```
┌─────────────────────────────────────────────────────────────────────────┐
│                       Per-Frame Engine Update Loop                      │
│  1. Camera & map scroll (g_map_pos += scroll_speed * frametime)         │
│  2. Map spawner (creates entities entering window -> runs entry: init)  │
│  3. Player input & logic                                                │
│  4. Entity pass (newest first -> runs entry: main, then children)       │
│  5. Touch pass (bounding-box overlaps -> runs entry: touched)           │
│  6. Projectiles & area damage (-> runs entry: damaged)                  │
│  7. Rendering                                                           │
└─────────────────────────────────────────────────────────────────────────┘
                                    │
                                    ▼
┌─────────────────────────────────────────────────────────────────────────┐
│                       RCSL Virtual Machine Core                         │
│  • Per-thread frame: t0..t15 (temps/args) + v16..vN (persistent vars)   │
│  • Per-thread 512-word stack (PUSH / POP) & latent timeout register     │
│  • Shared engine return register (written by RET and returning builtins)│
│  • Host address space: entity fields, camera fields, engine globals     │
│  • Engine builtin table (85 in AirStrike 3D, 101 in AS2 / Gulf Thunder) │
└─────────────────────────────────────────────────────────────────────────┘
```

### Memory & Execution Model
- **Temporary Registers `t0`–`t15` (slots `0..15`)**: 16 temporary 32-bit slots used for expression evaluation and passing arguments to engine builtins (`t0` = arg 0, `t1` = arg 1, …) and script routines (`arg0`, `arg1`, …). These are automatically saved and restored around non-`main` event handlers (`init`, `damaged`, `touched`, `callback`).
- **Persistent Variable Slots `v16`–`vN` (slots `16..frameSlots-1`)**: Preserved across frames for the lifetime of the entity. Initialized once at thread creation from the `DATA` section (otherwise zero).
- **Value Representation**: All scalar script values are 32-bit IEEE-754 floats. Integer operations (`&`, `|`, `&&`, `||`, `==`, `!=`, `!`, and `int` builtin parameters) truncate floats toward zero. Boolean results are `0.0` (false) and `1.0` (true). Pointers (entity references, `vec` addresses, `camera`) and `STRG` string byte offsets are stored as raw 32-bit values in the same slots.
- **Per-Thread Stack & Stall Guard**: Each thread has a 512-entry stack for `PUSH`/`POP` and a per-invocation limit of **10,000 instructions** (`Script stall detected.`). In the original executable, a stall or stack fault terminates the game; in OpenAirStrike, a faulted non-player entity is logged and safely removed/deactivated.

---

## 2. Script Studio UI & Workflow

Script Studio can be opened anytime inside **AirStrike 3D Map Studio** via:
- Selecting any unit in the map and clicking **Script…** in the property panel.
- Pressing `Ctrl + Alt + S` anywhere in the editor.
- Top Menu: *Tools → Script Studio…*.

![Script Studio Interface](docs/images/screenshot_script_studio.png)

### Studio Tabs:
1. **Decompiled Source (C-like)**: High-level structured C-syntax editor. Supports direct code edits and one-key compilation (`F5`).
2. **Assembly (`.asm — Editable`)**: Low-level 1-to-1 lossless symbolic bytecode mnemonics.
3. **Assembly Diff (Disk vs Edit)**: Real-time side-by-side diff comparing working memory against the original file on disk.
4. **Engine API & Functions**: Searchable catalog (`Search API:` + **Insert Function**) of all 101 built-in functions, signatures, and engine compatibility tags.
5. **String Table & RCSL Info**: Displays slot allocations, active entry points, `STRG` string constant pool, and `CASH` precache manifests.
6. **Object Definitions (`.obj`)**: Displays the `.obj` definition blocks and script references associated with the active unit/script.

### Toolbar, `Tools ▾` Menu & Script Explorer:
- **Compile & Save (`F5`)**: Compiles the active C-like source or `.asm` tab directly into verified `.scr` bytecode and saves to disk.
- **Target Engine Selector**: Switches API validation and IntelliSense between `Target: Auto-Detect`, `Target: AirStrike 3D [85 Builtins]`, and `Target: Sequel / OpenAirStrike [101]`.
- **`📁 Scripts (Ctrl+B)` / Explorer**: Toggles the left Script Explorer sidebar, with **Refresh** and **Open .scr…** to load any external `.scr` file.
- **`Tools ▾` Dropdown**:
  - **Assign to Selected Map Unit**: Sets the active script as the **Script override** on the currently selected map object.
  - **New / Clone Script…**: Creates a new `.scr` by cloning an existing template script.
  - **Find in Script… (`Ctrl+F`)** / **Find & Replace… (`Ctrl+H`)** / **Go to Line… (`Ctrl+G`)**.
  - **Compile Source to ASM View**: Compiles the C-like source into the `.asm` tab for inspection without saving to disk.
  - **Export Decompiled C (`.c`)…** / **Export Assembly (`.asm`)…**: Exports the active script's source or assembly to a file.
  - **Open in External `ScriptStudio.py`…**: Launches the standalone Python `ScriptStudio` GUI (`scrstudio.py` / `scrstudio_gui.py`, backed by `scrcore.py`, `scrcomp.py`, `scrasm.py`, `scrdec.py`, and `scrsrc.py`).

### IDE Keyboard Shortcuts:
| Shortcut | Action | Description |
| :--- | :--- | :--- |
| **`F5` / `Ctrl + S`** | **Compile & Save** | Compiles C-source or assembly directly to verified binary `.scr` bytecode. |
| **`Ctrl + Z`** | **Undo** | Reliable multi-level snapshot undo. |
| **`Ctrl + Y` / `Ctrl + Shift + Z`** | **Redo** | Redoes previously undone changes. |
| **`Ctrl + /`** | **Toggle Comment** | Toggles line comments `//` on the current line or highlighted block. |
| **`Tab` / `Shift + Tab`** | **Indent / Outdent** | Indents or outdents selected multi-line blocks by 4 spaces. |
| **`Ctrl + F`** | **Find in Script** | Opens floating in-editor search bar with forward/backward wrap and match case. |
| **`Ctrl + H`** | **Find & Replace** | Expands search bar to replace individual occurrences or Replace All. |
| **`Ctrl + G`** | **Go to Line…** | Prompts for a line number and jumps cursor straight to target. |
| **`Ctrl + D`** | **Duplicate Line** | Clones current line directly beneath. |
| **`Alt + Up` / `Alt + Down`** | **Move Line** | Swaps current line with the line above or below it. |
| **`Ctrl + Space`** | **IntelliSense** | Opens function autocomplete popup with engine tags and parameter documentation. |
| **`Ctrl + B`** | **Toggle Sidebar** | Collapses or expands the script file explorer panel. |

---

## 3. Language Specification (C-Like Source)

### 3.1 Declarations & Script Headers

Every `.scr` source file begins with top-level declarations before any `routine` blocks:

```c
// 1. Frame slot allocation (minimum 16; slots 0..15 are temps, 16..N-1 are variables)
slots 25;

// 2. Engine entry points
entry init = r0;
entry main = r10;
entry damaged = r30;
entry touched = r40;
entry callback = r50;

// 3. Asset Pre-Caching (kind 0 = object def [default], kind 3 = sound file)
cash "helic_dead", "helic_campfire", "sounds\\expl1.wav" 3;

// 4. Engine Globals (DEFS section)
globals self, other, frametime, g_map_pos, camera, player, l_waterlevel;

// 5. External Engine API Imports (FUNC section)
functions MoveToNextWP, Shoot, Damage, create, remove, random, sin;
```

#### Declaration Keywords:
- `slots <count>;`: Total 4-byte frame slots allocated for this thread (minimum `16`, up to `512` in OpenAirStrike). Every `v<N>` slot used in code must satisfy `16 <= N < slots`.
- `entry <role> = <routine>;`: Binds one of the 5 engine event roles (`init`, `main`, `damaged`, `touched`, `callback`) to a routine name.
- `cash "<name>" [kind], ...;`: Populates the `CASH` precache list. `kind` defaults to `0` (object definition used by `create()`); pass `3` for sound files used by `StartSound()`.
- `globals <name>, ...;`: Declares engine globals imported in `DEFS`. Every global referenced in code must be listed here.
- `functions <name>, ...;`: Declares engine builtins imported in `FUNC`. Every builtin called in code must be listed here.
- `data <kind> <slot> 0x<hex>;`: Low-level escape hatch for emitting a raw `DATA` initializer entry.

---

### 3.2 Variables, Slots & Data Types

All persistent variables live in frame slots **`v16` and above** and **must be named `v<slot>`** (for example `v16`, `v17`, `v20`). There are no local `var` declarations inside routines—use `v<slot>` directly.

```c
// Top-level initializers (emitted into the DATA section):
var float v18 = 0.0;   // DATA kind 2: initializes slot 18 to float 0.0
var vec v20;           // DATA kind 3: slot 20 holds pointer to slots 21, 22, 23!
```

> [!IMPORTANT]
> **`var vec vN;` occupies 4 consecutive slots:** slot `N` stores a pointer to slot `N + 1`, and the 3 float components (`X`, `Y`, `Z`) live in slots `N + 1`, `N + 2`, and `N + 3`. Make sure your next variable starts at `v(N + 4)` and `slots` is at least `N + 4`!

Plain uninitialized float slots (e.g., `v16`, `v17`) do not require a `var float` declaration—the VM zeroes the entire frame at thread creation, so you can simply assign `v16 = 1;` inside a routine as long as `16 < slots`.

#### Vector Component Access:
Components of a `vec` variable or entity vector field can be accessed using either array notation `[0]`, `[1]`, `[2]` or field notation `.f0`, `.f1`, `.f2`:
- `v20[0]` or `v20.f0` = X (lateral / horizontal)
- `v20[1]` or `v20.f1` = Y (forward along map scroll)
- `v20[2]` or `v20.f2` = Z (altitude / elevation)

#### Operators:
- Arithmetic: `+`, `-`, `*`, `/` (IEEE-754 float)
- Bitwise: `&` (truncates operands to 32-bit int; use `SetFlag`/`ClearFlag` for bitwise OR / bit clearing)
- Logical: `&&`, `||`, `!` (integer truthiness, returns `0.0` or `1.0`)
- Comparisons: `==`, `!=` (integer comparison after truncation toward zero!), `<`, `<=`, `>`, `>=` (float comparison)
- Unary: `-`, `!`
- Compound assignments: `+=`, `-=`, `*=`, `/=`

---

### 3.3 Complete Engine Globals Reference

AirStrike 3D defines **24** engine globals; AirStrike II and Gulf Thunder add **4** more (**28** total).

In 2-player co-op, every entity carries a **player index** (`0` or `1`) inherited from its creator or set by the map spawner / touch pass. Reading or writing `player` or any `p_*` global automatically targets that entity's associated player record.

| Name | Type | Game | Meaning |
| :--- | :--- | :--- | :--- |
| `self` | `entity` | All | Reference to the currently executing entity. |
| `other` | `entity` | All | The colliding entity. **Only set during `touched` handlers** (stale outside `touched`). |
| `cb_msg` | `float` | All | 1st argument passed to `callback` / `AttachCallback` / `ParentCallback`. |
| `cb_parm1` | `float` | All | 2nd argument passed to a callback. |
| `cb_parm2` | `float` | All | 3rd argument passed to a callback. |
| `player` | `entity` | All | Reference to this entity's associated player helicopter. |
| `player1` | `entity` | Sequel | Always references Player 1's helicopter. |
| `player2` | `entity` | Sequel | References the *other* player's helicopter relative to `self`'s player index. |
| `p_action` | `float` (bitmask) | All | Player input/action flags (see bitmask table below). |
| `p_maxHealth` | `float` | Sequel | Associated player's maximum health. |
| `p_scores` | `float` | All | Associated player's score. |
| `p_lives` | `float` | All | Associated player's remaining lives. |
| `p_stars` | `float` | All | Associated player's star count. |
| `p_speedfactor` | `float` | All | Associated player's movement speed multiplier. |
| `p_counter1` | `float` | All | Script-owned per-player counter 1. |
| `p_counter2` | `float` | All | Script-owned per-player counter 2. |
| `p_counter3` | `float` | All | Script-owned per-player counter 3 (initialized to `1.0` at level start). |
| `p_weapon` | `float` | All | Associated player's active primary weapon index. |
| `l_night` | `float` (0/1) | All | `1.0` on night missions, `0.0` otherwise. |
| `l_water` | `float` (0/1) | All | `1.0` if the level has water. |
| `l_waterlevel` | `float` | All | World Z elevation of the water plane. |
| `frametime` | `float` | All | Frame delta time in seconds (`min(elapsed_ms, 100) * 0.001`). |
| `time` | `float` | All | Accumulated unpaused level time in seconds. |
| `camera` | `pointer` | All | Pointer to the engine camera structure (not an entity; e.g. `camera.f6[1]` is camera scroll velocity Y). |
| `cameramode` | `float` | Sequel | Active camera mode index. |
| `g_map_pos` | `float` | All | Current forward scroll position along the level track. |
| `g_damage_factor` | `float` | All | Difficulty damage multiplier (`0.5`, `0.7`, `0.8`, `1.25`, `1.4`). |
| `g_health_factor` | `float` | All | Difficulty health multiplier (`0.3`, `0.5`, `0.75`, `1.5`, `2.0`). |

#### `p_action` Input Bitmask (`p_action & bit`)
| Bit (Hex) | Decimal | Action |
| :--- | :--- | :--- |
| `0x001` | `1` | Primary Fire |
| `0x002` | `2` | Fire Missile |
| `0x004` | `4` | Use Power-Up |
| `0x010` | `16` | Move Forward |
| `0x020` | `32` | Move Backward |
| `0x040` | `64` | Move Left |
| `0x080` | `128` | Move Right |
| `0x100` | `256` | Next Missile |
| `0x200` | `512` | Next Power-Up |
| `0x400` | `1024` | Next Weapon |

---

### 3.4 Complete Entity Field Map

Entity references (`self`, `player`, `other`, or a handle returned by `create()` / `LockTarget()`) expose 90 4-byte fields (`f0`–`f89`) via `entity.f<index>`. Vector fields occupy 3 consecutive indices (4 for `color`, 9 for `axis`).

| Field(s) | Type | Name | Description |
| :--- | :--- | :--- | :--- |
| `f0` | `pointer` | `self_ptr` | Internal engine back-pointer to the entity struct. |
| `f1` | `float` | `age` | Seconds since spawn; automatically incremented by `frametime` each unpaused update. |
| `f2` | `float` | `class` | Entity category: `1` = player, `2` = enemy, `4` = projectile, `5` = civilian (sequels). |
| `f3` | `flags` | `flags` | Entity behavior bitmask (see table below). |
| `f4` | `float` | `dead` | Non-zero (`1.0`) when dead/destroyed. Blocks further damage while non-zero. |
| `f5`–`f7` | `vec3` | `origin` | **World Position** `[X, Y, Z]`. Modified by `move*()`. For attached children, recomputed each frame from parent + `attach_offset`. |
| `f8`–`f10` | `vec3` | `attach_offset` | Local offset `[X, Y, Z]` of an attached child in its parent's axes. |
| `f11`–`f13` | `vec3` | `prev_origin` | Engine copy of previous frame's world position. |
| `f14`–`f16` | `vec3` | `angles` | **Euler Orientation** `[Pitch, Roll, Yaw]` in **degrees** (`f14[2] = 180` faces South toward the player). Modified by `rotate*()`. |
| `f17`–`f19` | `vec3` | `velocity` | Velocity vector `[Vx, Vy, Vz]` in units/sec. Not auto-integrated by the engine; scripts apply it with `move(self.f17)`. |
| `f20`–`f22` | `vec3` | `scratch` | Free 3-float vector slot (commonly used by scripts for angular velocity or temporary vectors). |
| `f23` | `float` | `wp_speed` | Speed along the waypoint path used by `MoveToNextWP` / `lMoveToNextWP` (units/sec). |
| `f24` | `float` | `wp_turn_rate` | Turn rate in degrees/sec used by `RotateTo*` and `RotateToNextWP`. |
| `f25` | `float` | `wp_bank` | Banking factor during waypoint turns (`bank = turn * wp_bank / 4.8`). |
| `f28`–`f31` | `vec4` | `color` | RGBA render tint multiplier `[R, G, B, A]` (defaults to `1.0`). |
| `f32` | `float` | `scale` | Uniform 3D model scale override (`0.0` = default scale). |
| `f33` | `float` | `frame` | Model animation frame index (truncated to int by renderer). |
| `f34` | `float` | `health` | **Hit Points (HP)**. Subtracted by the engine before `entry damaged` runs. |
| `f35` | `float` | `damage` | Base damage dealt by this entity (used by `Damage(other, self.f35)` in `touched` handlers and by `Lightning`). |
| `f36` | `float` | `score` | Points awarded when this entity is destroyed. |
| `f37` | `float` | `wp_wait` | Wait delay of the most recently reached waypoint (written by `MoveToNextWP`). |
| `f38` | `int` | `render_type` | Internal renderer state block start. |
| `f44`–`f52` | `mat3` | `axis` | 3×3 orientation rotation matrix (written by `ClearAxis` / `AnglesToAxis`). |

#### Entity Flags Bitmask (`self.f3`)
| Bit (Hex) | Decimal | Meaning |
| :--- | :--- | :--- |
| `0x0001` | `1` | `FL_ONGROUND` — snap Z to terrain height |
| `0x0002` | `2` | `FL_ONGROUND_NORMAL` — align orientation to terrain slope |
| `0x0004` | `4` | `FL_ONWATER` — snap to water surface (sequels add `0x0008` for wave tilt, `0x0200` for flat) |
| `0x0010` | `16` | `FL_NODRAW` — hidden from rendering |
| `0x0020` | `32` | `FL_NOVIEWSTATE` — ignore viewport visibility culling |
| `0x0100` | `256` | `FL_NONTARGET` — excluded from enemy count and targeting |
| `0x1000` | `4096` | Precise collision flag |

---

### 3.5 Control Flow & Routines

Routines are defined with `routine <name> { ... }`. **Curly braces `{ ... }` are always required** on `if`, `else`, and `while` blocks.

```c
routine r31 {
    if (self.f34 < 50) {
        AttachActivate("CAMPFIRE_ALMOSTDEAD");
    } else if (self.f34 < 100) {
        AttachActivate("smoke_light");
    } else {
        return;
    }
}
```

- **Arguments & Return Values**: Arguments passed to a routine arrive in `arg0`, `arg1`, `arg2`, … (which map to temporary slots `t0`, `t1`, `t2`). Because subroutines share the caller's frame, copy `arg0` into a `v<slot>` variable if you will call another function before using it:
  ```c
  routine r237 {
      v19 = arg0;
      vec_sub(player.f5, self.f5, v20);
      Shoot("e_wpn_laser_orange_small", v19, v20);
  }
  ```
- **Loops & Exits**: `while (<cond>) { ... }`, `break;`, `continue;`, `return;`, `return <expr>;`.

---

### 3.6 Latent Execution & Frame Delays (`latent`)

The RCSL VM supports **cooperative multi-frame execution** via `LCALL` (`0x1D`) and `TMO` (`0x1E`):

```c
// 1. Sleep for a fixed or dynamic duration (seconds)
latent sleep(0.5);
latent sleep(v18);

// 2. Run a subroutine once per frame until it executes `return;` OR timeout expires
latent r138(2.0);      // Runs r138 every frame for up to 2.0 seconds
latent r102();         // Runs r102 every frame until r102 executes `return;`

// 3. Call a motion/waypoint builtin until it signals done (or optional timeout expires)
latent lMoveToNextWP(1);         // Advance until next waypoint is reached
latent(3.0) lRotateTo(player, 1);// Rotate yaw toward player for at most 3.0 seconds

// 4. Dynamic timeout with any latent builtin
pushf(v18);
latent lRotateTo(player, 1);
```

#### How Latent Execution Works Under the Hood
- On each frame, `LCALL` clears the engine's `done` flag and invokes the target:
  - For a **builtin**: `sleep()` leaves `done = 0` (so it always waits for the timeout); `lMoveToNextWP`, `lRotateTo`, `lRotateToClamp`, and `lRotateToNextWP` perform **one frame step** and set `done = 1` when finished.
  - For a **script subroutine**: `END` (falling off the end of the routine) sets `done = 0`; executing `return;` (`RET`) sets `done = 1`.
- If `done == 0` and a timeout was set via `TMO`, the VM subtracts `frametime` from the timeout and completes when `timeout <= 0`.
- Whether waiting or just completed, `LCALL` yields for the rest of the frame. If still waiting, `pc` stays on the `LCALL` so `entry main` resumes right there on the next frame; when complete, `pc` advances to the next instruction.
- **Note on `l*` builtins**: `MoveToNextWP`/`lMoveToNextWP`, `RotateTo`/`lRotateTo`, `RotateToClamp`/`lRotateToClamp`, and `RotateToNextWP`/`lRotateToNextWP` are **exact aliases** pointing to the same engine C++ function! The only difference is calling the plain name with normal `CALL` (one frame step, continue immediately) vs. calling the `l`-prefixed name with `latent` (`LCALL`, repeat every frame until done).

---

## 4. Engine Entry Points, Lifecycle & Runtime Quirks

```
                 ┌───────────────────────────────┐
                 │ Unit Spawned (Map or create)  │
                 └───────────────────────────────┘
                                 │
                                 ▼
                           [entry init]   ──► One-time setup (angles, altitude,
                                 │            wp_speed, initial attachments)
                                 ▼
      ┌───────────────────► [entry main]  ──► Resumed every frame while active
      │                          │            and visible (AI, movement, firing)
      │                          ▼
      │            ┌─── [Hit / Damage?] ───┐
      │            │                       │
      │           Yes                      No
      │            │                       │
      │            ▼                       ▼
      │     [entry damaged]        [Box Overlap?]
      │   (HP already reduced,             │
      │    f4 still 0 on kill)             ▼
      │            │               [entry touched]
      │            │             (`other` is set here)
      └────────────┴───────────────────────┘
```

| Entry Role | Triggered By | Globals Set | Saved & Restored |
| :--- | :--- | :--- | :--- |
| `init` | Map spawner, `create()`, `Shoot()`, player spawn, kill reward. Recurses into attached children. | `self` | `pc` and `t0..t15` |
| `main` | Every unpaused entity update while active & visible. Resumes from saved `pc`; restarts at `main` entry after `END`/`RET`. | `self`, `frametime` | Nothing (state persists across frames) |
| `damaged` | `Damage()`, `RadialDamage()`, projectiles, `TraceLineDamage()`, `Lightning()`. Skipped if `f4 != 0` or health is frozen. | `self` (**`other` is NOT set!**) | `pc` and `t0..t15` |
| `touched` | Per-frame touch pass for top-level entities with a `touch` mode (`TOUCH_PLAYER`, `TOUCH_ENEMIES`, etc.). | `self`, `other` | `pc`, `t0..t15`, and `other` |
| `callback` | `callback()`, `AttachCallback()`, `ParentCallback()`. | `self`, `cb_msg`, `cb_parm1`, `cb_parm2` | `pc` and `t0..t15` (`cb_*` are **not** restored) |

### Crucial Engine Quirks to Know
1. **`damaged` runs *after* HP subtraction and *before* `f4 = 1`**: When a lethal hit lands, `self.f34` is already `<= 0` inside `entry damaged`, while `self.f4` is still `0`. After `entry damaged` returns, the engine sets `self.f4 = 1.0`, awards score, and drops items.
2. **`other` is only valid in `touched`**: Never use `other` inside `damaged` or `main`—it holds a stale value from the last touch event (or `0`).
3. **`create()` runs `init` and first `main` synchronously**: Inside `create("name", pos)`, the new entity's `init` (and its children's `init`) plus its first entity update run immediately before `create()` returns. *AS3D v1.70 quirk*: `create()` writes the new entity handle to the shared return register *before* running `init`, so if the spawned entity's `init` calls a returning builtin or executes `return`, it overwrites the handle returned to the caller! (Fixed in AirStrike II / Gulf Thunder.)
4. **`deactivate()` only pauses `main`**: A deactivated entity still renders, collides (`touched`), and takes damage (`damaged`); only its `main` thread stops ticking.
5. **Do not use `latent` inside event handlers**: Because `init`/`damaged`/`touched`/`callback` restore `pc` when the interpreter yields, any pending `latent` call inside a non-`main` handler abandons the rest of that handler.

---

## 5. Complete Engine API Function Catalog

All **85** AirStrike 3D builtins plus the **16** AirStrike II / Gulf Thunder sequel extensions (**101** total), verified directly against the engine executables and OpenAirStrike's implementation.

**Type legend:** `float`, `int` (float truncated toward zero), `vec` (pointer to 3 floats, read), `vec_out` (pointer to 3 floats, written), `entity` (entity handle), `string` (`STRG` literal), `raw` (3×3 matrix pointer or raw entity pointer), `int_as_float` (`0.0` / `1.0` or integer stored as float).

### 5.1 Math, Random & Bitwise Helpers

| Function | Signature | Returns | Game | Description |
| :--- | :--- | :--- | :--- | :--- |
| `debug` | `debug()` | `void` | All | No-op debug stub. |
| `random` | `random()` | `float` | All | Uniform pseudorandom float in `[0.0, 1.0]` (**takes 0 arguments**). |
| `crandom` | `crandom()` | `float` | All | Centered pseudorandom float in `[-1.0, 1.0]`. |
| `sin` | `sin(deg)` | `float` | All | Sine of angle in **degrees**. |
| `cos` | `cos(deg)` | `float` | All | Cosine of angle in **degrees**. |
| `tan` | `tan(deg)` | `float` | All | Tangent of angle in **degrees**. |
| `atan` | `atan(x)` | `float` | All | Arc tangent. *(AS3D quirk: multiplies `x` by `pi/180` before `atan` and returns radians.)* |
| `atan2` | `atan2(y, x)` | `float` | **Sequel** | Two-argument arc tangent of `(y, x)`. |
| `abs` | `abs(x)` | `float` | All | Absolute value `|x|`. |
| `min` | `min(a, b)` | `float` | All | Lesser of `a` and `b`. |
| `max` | `max(a, b)` | `float` | All | Greater of `a` and `b`. |
| `lerp` | `lerp(t, a, b)` | `float` | All | Linear interpolation `a + (b - a) * t` (**note: `t` is the first argument**). |
| `copysign` | `copysign(x, sign)` | `float` | **Sequel** | Magnitude of `x` with the sign of `sign`. |
| `floor` | `floor(x)` | `float` | **Sequel** | Largest integer `<= x`. |
| `floor2` | `floor2(x, step)` | `float` | **Sequel** | Snaps `x` down to nearest multiple of `step` (`x - fmod(x, step)`). |
| `fmod` | `fmod(x, y)` | `float` | **Sequel** | Floating-point remainder of `x / y`. |
| `SetFlag` | `SetFlag(flags, bit)` | `int_as_float` | All | Pure bitwise OR: returns `int(flags) \| int(bit)` (does not mutate an entity; assign the result to `self.f3`). |
| `ClearFlag` | `ClearFlag(flags, bit)` | `int_as_float` | All | Pure bitwise clear: returns `int(flags) & ~int(bit)`. |

### 5.2 Vectors & Orientation Matrices

| Function | Signature | Returns | Game | Description |
| :--- | :--- | :--- | :--- | :--- |
| `vec_copy` | `vec_copy(src, dst)` | `void` | All | Copies 3 floats: `dst = src` (**`src` first, `dst` second**). |
| `vec_add` | `vec_add(a, b, out)` | `void` | All | Component-wise addition: `out = a + b`. |
| `vec_sub` | `vec_sub(a, b, out)` | `void` | All | Component-wise subtraction: `out = a - b`. |
| `vec_ma` | `vec_ma(a, scale, b, out)` | `void` | All | Multiply-accumulate: `out = a + b * scale`. |
| `vec_length` | `vec_length(v)` | `float` | All | Euclidean magnitude `sqrt(x² + y² + z²)`. |
| `vec_norm` | `vec_norm(v)` | `float` | All | Normalizes `v` in place (unchanged if zero) and returns original length. |
| `vec_scale` | `vec_scale(v, s)` | `void` | All | Scales `v` in place: `v *= s`. |
| `vec_setlen` | `vec_setlen(v, len)` | `void` | All | Rescales `v` in place to length `len` (unchanged if zero). |
| `vec_toyaw` | `vec_toyaw(v)` | `float` | All | Yaw angle of `v` in degrees (`atan2(y, x) - 90`; returns `-90` when `x == 0`). |
| `vec_toangles` | `vec_toangles(v, out)` | `void` | All | Converts direction `v` to Euler angles `(-pitch, 0, yaw - 90)` in degrees. |
| `ClearAxis` | `ClearAxis(axis)` | `void` | All | Writes 3×3 identity matrix into 9 floats at `axis` (e.g. `self.f44`). |
| `AnglesToAxis` | `AnglesToAxis(angles, axis)` | `void` | All | Builds 3×3 rotation matrix at `axis` from Euler `angles` (degrees). |

### 5.3 Entity Lifecycle & Attachments

| Function | Signature | Returns | Game | Description |
| :--- | :--- | :--- | :--- | :--- |
| `create` | `create(defName, posVec)` | `entity` | All | Spawns object `defName` (looked up in `CASH` kind 0 first) at `posVec` with `self`'s angles and player index; runs its `init` synchronously. Returns new entity or `0`. |
| `remove` | `remove(ent)` | `void` | All | Marks `ent` and its attached children for removal and detaches it. |
| `activate` | `activate(ent)` | `void` | All | Sets active bit on `ent` and its children (enables `main`). |
| `deactivate` | `deactivate(ent)` | `void` | All | Clears active bit on `ent` and its children (pauses `main`). |
| `getentity` | `getentity(rawPtr)` | `entity` | All | Converts a raw entity pointer (`f0`) to an entity reference (`ptr + 0x7B`). |
| `setskin` | `setskin(ent, skinName)` | `void` | All | Changes `ent`'s texture skin by name. |
| `SetModel` | `SetModel(modelName)` | `void` | All | Changes `self`'s 3D model mesh by name. |
| `AttachEntity` | `AttachEntity(child, parent, tagName, flag)` | `void` | All | Attaches `child` to `parent` at named model tag (`flag` stored as boolean). |
| `DetachEntity` | `DetachEntity(ent)` | `void` | **Sequel** | Detaches `ent` from its parent. |
| `AttachActivate` | `AttachActivate(attachId)` | `void` | All | Activates the first non-removed child of `self` with attachment id/name `attachId`. |
| `AttachDeactivate` | `AttachDeactivate(attachId)` | `void` | All | Deactivates the first non-removed child of `self` with attachment id/name `attachId`. |
| `AttachCallback` | `AttachCallback(attachId, msg, p1, p2)` | `void` | All | Synchronously runs `entry callback` on the first active child with `attachId`. |
| `ParentCallback` | `ParentCallback(msg, p1, p2)` | `void` | All | Synchronously runs `entry callback` on `self`'s parent entity. |
| `callback` | `callback(ent, msg, p1, p2)` | `void` | All | Synchronously sets `cb_msg`/`cb_parm1`/`cb_parm2` and runs `ent`'s `entry callback`. |

### 5.4 Movement, Rotation & Waypoint Navigation

| Function | Signature | Returns | Latent? | Game | Description |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `move` | `move(velVec)` | `void` | No | All | `self.f5 += velVec * frametime`. |
| `movex` | `movex(speed)` | `void` | No | All | `self.f5[0] += speed * frametime`. |
| `movey` | `movey(speed)` | `void` | No | All | `self.f5[1] += speed * frametime`. |
| `movez` | `movez(speed)` | `void` | No | All | `self.f5[2] += speed * frametime`. |
| `rotate` | `rotate(rateVec)` | `void` | No | All | `self.f14 += rateVec * frametime` (deg/sec). |
| `rotatex` | `rotatex(rate)` | `void` | No | All | `self.f14[0] += rate * frametime` (pitch, deg/sec). |
| `rotatey` | `rotatey(rate)` | `void` | No | All | `self.f14[1] += rate * frametime` (roll, deg/sec). |
| `rotatez` | `rotatez(rate)` | `void` | No | All | `self.f14[2] += rate * frametime` (yaw, deg/sec). |
| `sleep` | `sleep()` | `void` | **Yes (timeout)** | All | Always sets `done = 0`; waits until `TMO` timeout expires (`latent sleep(sec);`). |
| `RotateTo` / `lRotateTo` | `RotateTo(targetEnt, axes)` | `void` | **Computed** | All | Turns `self` toward `targetEnt` at `self.f24` deg/sec (`axes`: bit `1` = yaw, bit `2` = pitch). Sets `done = 1` when aligned. |
| `RotateToClamp` / `lRotateToClamp` | `RotateToClamp(targetEnt, axes, maxAng, minAng)` | `void` | **Computed** | All | Same as `RotateTo`, clamping turned axes to `[minAng, maxAng]`. |
| `MoveToNextWP` / `lMoveToNextWP` | `MoveToNextWP(align)` | `void` | **Computed** | All | Advances `self` along its route at `self.f23` (`wp_speed`) units/sec. If `align != 0`, aligns yaw to path tangent and banks by `self.f25`. Writes waypoint wait delay to `self.f37` and sets `done = 1` on waypoint arrival or path end. |
| `RotateToNextWP` / `lRotateToNextWP` | `RotateToNextWP()` | `void` | **Computed** | All | Turns `self` yaw toward the next waypoint direction at `self.f24` deg/sec; `done = 1` within 0.1°. |
| `GetWaypointDelay` | `GetWaypointDelay(index)` | `float` | No | All | Returns configured wait delay of waypoint `int(index) mod count` (`0.0` if no path). |

### 5.5 Environment & Terrain

| Function | Signature | Returns | Game | Description |
| :--- | :--- | :--- | :--- | :--- |
| `TerrainHeight` | `TerrainHeight(x, y)` | `float` | All | Samples terrain elevation Z at world `(x, y)`. |
| `WaterHeight` | `WaterHeight(x, y)` | `float` | **Sequel** | Samples water surface elevation Z at world `(x, y)`. |
| `TerraMorph` | `TerraMorph(posVec, name)` | `void` | **Sequel** | Applies named terrain deformation / crater stamp at `posVec`. |
| `GetMapPosOfs` | `GetMapPosOfs()` | `float` | **Sequel** | Returns map scroll offset for the current camera mode. |

### 5.6 Combat, Targeting & Weapons

| Function | Signature | Returns | Game | Description |
| :--- | :--- | :--- | :--- | :--- |
| `Shoot` | `Shoot(weaponName, tagName, dirVec)` | `void` | All | Fires weapon definition `weaponName` from model socket `tagName` along `dirVec`; spawns projectile(s) and runs their `init`. |
| `Damage` | `Damage(targetEnt, amount)` | `void` | All | Applies `amount * g_damage_factor` damage to `targetEnt` and runs its `damaged` handler. |
| `RadialDamage` | `RadialDamage(centerVec, radius, damage)` | `void` | All | Area-of-effect damage within `radius` (scaled by distance, `frametime`, and `g_damage_factor`). |
| `RadialDamagePlayer` | `RadialDamagePlayer(centerVec, radius, damage)` | `void` | **Sequel** | Area-of-effect damage targeting only player entities. |
| `LockTarget` | `LockTarget()` | `entity` | All | Picks nearest lockable enemy for `self`'s player, marks it locked, and returns it (or `0`). |
| `IsValidTarget` | `IsValidTarget(ent)` | `int_as_float` | All | Returns `1.0` if `ent != 0`, `ent.f4 == 0`, and `ent.f34 > 0`; else `0.0`. |
| `TraceLine` | `TraceLine(fromVec, toVec, mask)` | `entity` | All | Raycasts segment against entities (`mask` bit `1`) and players (`mask` bit `2`); returns first hit entity or `0`. |
| `TraceLineDamage` | `TraceLineDamage(fromVec, toVec, damage)` | `void` | All | Damages every opposing entity/player crossed by the segment. |
| `Lightning` | AS3D: `Lightning()`<br>Sequel: `Lightning(radius)` | `void` | All *(arity changed)* | Draws lightning and damages targetable entities within `500` units (AS3D) or `radius` units (AS2 / Gulf Thunder). |
| `FreezeHealth` | `FreezeHealth(ent, on)` | `void` | All | Sets (`on != 0`) or clears (`on == 0`) invulnerability on `ent`. |

### 5.7 Visual Effects, Camera & Audio

| Function | Signature | Returns | Game | Description |
| :--- | :--- | :--- | :--- | :--- |
| `PlaceLight` | `PlaceLight(posVec, colorVec, radius)` | `void` | All | Adds a dynamic point light for the current frame (max 32). |
| `CameraQuake` | `CameraQuake(amount)` | `void` | All | Triggers camera shake of intensity `amount`. |
| `StartSound` | `StartSound(file)` | `void` | All | Plays one-shot 3D sound at `self` (looked up in `CASH` kind 3 first). |
| `StartLoopingSound` | `StartLoopingSound(file)` | `void` | All | Stops any current looping sound on `self` and starts `file` looping. |
| `StopLoopingSound` | `StopLoopingSound()` | `void` | All | Stops `self`'s active looping sound (**takes 0 arguments**). |

### 5.8 Player Inventory, Upgrades & Game State

| Function | Signature | Returns | Game | Description |
| :--- | :--- | :--- | :--- | :--- |
| `RespawnPlayer` | `RespawnPlayer()` | `void` | All | Respawns `self`'s player if `self` is a player entity. |
| `PushPlayer` | `PushPlayer()` | `void` | All | Pushes `self`'s player horizontally away from `self` (**takes 0 arguments**). |
| `PlayerFreezeHealth` | `PlayerFreezeHealth(on)` | `void` | All | Increments (`on != 0`) or decrements (`on == 0`) the player's invulnerability counter. |
| `PlayerDisableAction` | `PlayerDisableAction(on)` | `void` | All | Disables (`on != 0`) or re-enables player input (clears `p_action` while disabled). |
| `GetPlayerAccel` | `GetPlayerAccel(outVec)` | `void` | **Sequel** | Writes 3-float player acceleration vector into `outVec` when `self` is a player entity. |
| `GetPlayersDistance` | `GetPlayersDistance()` | `float` | **Sequel** | Returns distance between Player 1 and Player 2 in co-op. |
| `IsMultiplayer` | `IsMultiplayer()` | `int_as_float` | **Sequel** | Returns `1.0` in 2-player co-op, `0.0` in single-player. |
| `IsPlayerInGame` | `IsPlayerInGame(index)` | `int_as_float` | **Sequel** | Returns `1.0` if player `index` (`0` or `1`) is currently active. |
| `G_AddPowerUp` | `G_AddPowerUp(type, count)` | `void` | All | Adds `count` charges of power-up `type` (`< 16`, capped at 99). |
| `G_UsePowerUp` | `G_UsePowerUp()` | `int_as_float` | All | Activates current power-up and returns result code. |
| `G_GetPowerUp` | `G_GetPowerUp()` | `int_as_float` | All | Returns currently selected power-up type. |
| `G_SetPowerUpCount` | `G_SetPowerUpCount(type, count)` | `void` | **Sequel** | Sets charge count of power-up `type` directly. |
| `G_AddMissiles` | `G_AddMissiles(type, count)` | `void` | All | Adds `count` missiles of `type` (`< 5`, capped at 99). |
| `G_UseMissile` | `G_UseMissile()` | `int_as_float` | All | Fires current missile and returns result code. |
| `G_GetMissiles` | `G_GetMissiles()` | `int_as_float` | All | Returns currently selected missile type. |
| `G_GetUpgrade` | `G_GetUpgrade(index)` | `int_as_float` | All | Reads weapon upgrade slot (`index < 20` in AS3D, `< 9` in sequels). |
| `G_SetUpgrade` | `G_SetUpgrade(index, value)` | `void` | All | Sets weapon upgrade slot (`index < 20` in AS3D, `< 9` in sequels). |
| `ShowTutorialHint` | `ShowTutorialHint(text)` | `void` | All | Displays tutorial banner string `text`. |
| `EndLevel` | `EndLevel()` | `void` | All | Marks mission complete and pauses simulation. |
| `GameOver` | `GameOver()` | `void` | **Sequel** | Triggers mission failure / game over. |

---

## 6. Binary `.scr` Container Format & Low-Level Assembly (`.asm`)

### Binary Container (`RCSL`)
Every `.scr` file begins with a **56-byte (`0x38`) little-endian header** (`14 × uint32`):
- `[0]` Magic `"RCSL"` (`0x4C534352`), `[1]` `16` (unused header version/size)
- `[2..8]` Section counts/sizes: `cashCount`, `defsCount`, `funcCount`, `dataCount`, `frameSlots` (`>= 16`), `strgSize`, `codeCount`
- `[9..13]` Entry-point instruction indices: `init`, `main`, `damage`, `touch`, `callback` (`0xFFFFFFFF` = absent)

Followed by tagged chunks `{ char tag[4]; uint32 length; uint8 payload[length] }`: `CASH`, `DEFS`, `FUNC`, `DATA` (8 bytes/entry), `STRG` (NUL-terminated strings), and `CODE` (**14 bytes/instruction**).

### Instruction Layout (14 Bytes)
```
Byte 0:     op   (uint8)  — Opcode 0x00..0x1E
Byte 1:     mode (uint8)  — Operand addressing flags:
                            0x01 = IMM1 (A is immediate)
                            0x02 = IND1 (dereference A)
                            0x10 = IMM2 (B is immediate)
                            0x20 = IND2 (dereference B)
                            0x80 = IND3 (dereference C)
Bytes 2..5: a    (int32)  — Operand A (slot >= 0, DEFS/FUNC = -(idx+1), or raw immediate/offset)
Bytes 6..9: b    (int32)  — Operand B
Bytes 10..13: c  (int32)  — Operand C (never immediate)
```
*(In Script Studio's `.asm` view, bytes 0–1 are often shown combined as a 16-bit word `(mode << 8) | op`.)*

### Complete Opcode Table (`0x00`–`0x1E`)

Script Studio's lossless `.asm` view uses historical mnemonic names (`LOAD`, `ENTER`, `LEAVE`, `CALLP`, `PUSHF`); the OpenAirStrike VM names are shown alongside for cross-referencing:

| Hex | Studio `.asm` | OpenAirStrike VM | Semantics |
| :--- | :--- | :--- | :--- |
| `0x00` | `END` | `OP_END` | Stop invocation; returns status `0` (does not advance `pc`). |
| `0x01` | `MUL` | `OP_MUL` | `C = A * B` (float) |
| `0x02` | `DIV` | `OP_DIV` | `C = A / B` (float) |
| `0x03` | `ADD` | `OP_ADD` | `C = A + B` (float) |
| `0x04` | `SUB` | `OP_SUB` | `C = A - B` (float) |
| `0x05` | `BAND` | `OP_BAND` | `C = float(int(A) & int(B))` |
| `0x06` | *(unused)* | `OP_BOR` | `C = float(int(A) \| int(B))` |
| `0x07` | `OR` | `OP_LOR` | `C = float(int(A) != 0 \|\| int(B) != 0)` |
| `0x08` | `AND` | `OP_LAND` | `C = float(int(A) != 0 && int(B) != 0)` |
| `0x09` | `EQ` | `OP_EQ` | `C = float(int(A) == int(B))` (integer compare) |
| `0x0A` | `NE` | `OP_NE` | `C = float(int(A) != int(B))` (integer compare) |
| `0x0B` | `GT` | `OP_GT` | `C = float(A > B)` (float compare) |
| `0x0C` | `LT` | `OP_LT` | `C = float(A < B)` (float compare) |
| `0x0D` | `GE` | `OP_GE` | `C = float(A >= B)` (float compare) |
| `0x0E` | `LE` | `OP_LE` | `C = float(A <= B)` (float compare) |
| `0x0F` | `NOT` | `OP_NOT` | `C = float(int(A) == 0)` |
| `0x10` | `NEG` | `OP_NEG` | `C = -A` (flips IEEE-754 sign bit) |
| `0x11` | `MOV` | `OP_MOV` | `A = B` (copies 4 bytes) |
| `0x12` | `LOAD` | `OP_LEA` | `C = pointer(A) + 4 * B` (`B` is raw field index) |
| `0x13` | `ENTER` | `OP_PUSH` | Push 4-byte value `A` onto the thread's 512-word stack. |
| `0x14` | `LEAVE` | `OP_POP` | Pop top of stack into **`B`** *(engine quirk: writes `B`, even though compilers place the register number in `A` and `C` and `0` in `B`, so popped values land in `t0`)*. |
| `0x15` | *(unused)* | `OP_ALLOC` | Heap allocation (unused in all shipped scripts; disabled in OpenAirStrike). |
| `0x16`–`0x17` | *(unused)* | `OP_NOP16` / `OP_NOP17` | No-op. |
| `0x18` | `RETURN` | `OP_RET` | `retreg = A`; stop invocation with status `1` (signals `done = 1` for latent subroutine calls). |
| `0x19` | *(unused)* | `OP_JNZ` | If `A != 0.0` (or NaN): `pc = this + B` (`B` raw relative offset). |
| `0x1A` | `JZ` | `OP_JZ` | If `A == 0.0`: `pc = this + B` (`B` raw relative offset). |
| `0x1B` | `JMP` | `OP_JMP` | Unconditional relative jump: `pc = this + A`. |
| `0x1C` | `CALL` | `OP_CALL` | If `A < 0`: call builtin `FUNC[-A - 1]`; if `A >= 0`: call script subroutine at instruction `A`; then `B = retreg`. |
| `0x1D` | `CALLP` | `OP_LCALL` | **Latent call** (builtin or subroutine). Repeats across frames until `done != 0` or `TMO` expires, then sets `B = retreg` and advances `pc`. |
| `0x1E` | `PUSHF` | `OP_TMO` | **Set latent timeout** (`thread.timeout = A` in seconds) for the next `LCALL`. |

---

## 7. Step-by-Step Practical Tutorials

All four tutorials below are **verified to compile cleanly** in Script Studio (`F5`) and match the real engine runtime contract.

### Tutorial 1: Explosive Fuel Drum / Destructible Prop
*Goal: A stationary fuel barrel that detonates when shot by the player, damaging nearby units and occasionally dropping a bonus life.*

```c
// File: scripts\props\exploding_drum.scr
slots 18;
entry init = r0;
entry damaged = r10;
cash "expl_big", "barrel_debris", "item_life";
globals self;
functions RadialDamage, create, remove, random;

routine r0 {
    self.f34 = 25; // 25 Hit Points
}

routine r10 {
    // Entry damaged runs AFTER HP subtraction and BEFORE self.f4 is set to 1
    if (self.f34 <= 0) {
        RadialDamage(self.f5, 120, 250); // 120 radius, 250 damage
        create("expl_big", self.f5);
        create("barrel_debris", self.f5);

        // 50% chance to drop extra life
        if (random() < 0.5) {
            create("item_life", self.f5);
        }

        remove(self);
    }
}
```

**Matching `.obj` & Custom Asset Exercise (`docs/examples/models/exploding_drum.mdl` + `.tga`):**

![Explosive Fuel Drum Example Model](docs/examples/models/exploding_drum.png)

```text
exploding_drum {
    health  25
    enemy
    flag    FL_NONTARGET
    flag    FL_ONGROUND

    model   "models\custom\exploding_drum.mdl"
    skin    "models\custom\exploding_drum.tga"
    shadow  SHADOW_PROJECTED
    attach  id "GAZ" PS_BALON_GAZ "tag_fire"
    script  "scripts\props\exploding_drum.scr"
}
```
*Try it:* Copy `exploding_drum.mdl` and `exploding_drum.tga` from `docs/examples/models/` into `data\models\custom\`, add the block above to `data\objects\mapobjects.obj`, place it in Map Studio, and press `F6` to test shooting it next to enemies.

---

### Tutorial 2: Ground Convoy Patrol with Pause Delays
*Goal: An armored truck that travels along its map waypoints using `lMoveToNextWP(1)` (speed from `self.f23`) and pauses at checkpoints using the waypoint's configured wait delay (`self.f37`).*

```c
// File: scripts\vehicles\convoy_truck.scr
slots 20;
entry init = r0;
entry main = r10;
entry damaged = r20;
cash "expl1", "truck_dead";
globals self;
functions lMoveToNextWP, sleep, create, remove;

routine r0 {
    self.f34 = 80;     // 80 HP
    self.f23 = 45;     // Waypoint travel speed: 45 units/sec
    self.f14[2] = 180; // Face South
}

routine r10 {
    if (self.f4) {
        return;
    }

    // Advance along route until reaching the next waypoint (align yaw = 1).
    // On arrival, the engine stores that waypoint's wait delay in self.f37.
    latent lMoveToNextWP(1);

    // Pause if this waypoint has a wait delay configured in Map Studio
    if (self.f37 > 0) {
        latent sleep(self.f37);
    }
}

routine r20 {
    if (self.f34 <= 0) {
        self.f4 = 1;
        create("expl1", self.f5);
        create("truck_dead", self.f5);
        remove(self);
    }
}
```

**Matching `.obj` & Custom Asset Exercise (`docs/examples/models/convoy_truck.mdl` + `.tga`):**

![Convoy Truck Example Model](docs/examples/models/convoy_truck.png)

```text
convoy_truck {
    health  80
    enemy
    flag    FL_ONGROUND_NORMAL
    score   300

    model   "models\custom\convoy_truck.mdl"
    skin    "models\custom\convoy_truck.tga"
    shadow  SHADOW_PLANAR_LOW

    attach  id "CAMPFIRE_ALMOSTDEAD" "PS_CAMPFIRE_ALMOSTDEAD" origin
    script  "scripts\vehicles\convoy_truck.scr"
}
```
*Try it:* Copy `convoy_truck.mdl` and `convoy_truck.tga` into `data\models\custom\`, add the block to `data\objects\tanks.obj`, place it on a road, and add 3–4 waypoints in **Routes** with `wait = 2.0` on a middle waypoint.

---

### Tutorial 3: Aggressive Attack Helicopter with Aimed Lasers
*Goal: A patrol gunship that flies along its route, banks into turns (`self.f25`), tracks the player, and fires dual aimed lasers.*

```c
// File: scripts\helic\patrol_gunship.scr
slots 25;
entry init = r0;
entry main = r10;
entry damaged = r30;
cash "expl1_helic", "helic_dead", "smoke_black";
globals self, player;
functions MoveToNextWP, Shoot, AttachActivate, vec_sub, vec_length, random, create, remove;

// v16 = distance to player
// v20 = aim vector (occupies slots 20..23)
var vec v20;

routine r0 {
    self.f34 = 120;  // 120 HP
    self.f23 = 75;   // Waypoint flight speed: 75 units/sec
    self.f25 = 1.0;  // Banking factor during turns
    self.f5[2] = 95; // Cruise altitude: 95
}

routine r10 {
    if (self.f4) {
        return;
    }

    // 1. Step along Bézier flight route for this frame (align yaw = 1)
    MoveToNextWP(1);

    // 2. Player targeting
    vec_sub(player.f5, self.f5, v20);
    v16 = vec_length(v20);

    // If player is within 400 world units and ahead
    if (v16 < 400 && v20[1] < 0) {
        if (random() < 0.08) {
            Shoot("e_wpn_laser_orange_small", "tag_gun1", v20);
            Shoot("e_wpn_laser_orange_small", "tag_gun2", v20);
        }
    }
}

routine r30 {
    // Smoking engine damage effect at low health
    if (self.f34 < 40) {
        AttachActivate("smoke_black");
    }

    if (self.f34 <= 0) {
        self.f4 = 1;
        create("expl1_helic", self.f5);
        create("helic_dead", self.f5);
        remove(self);
    }
}
```

**Matching `.obj` & Custom Asset Exercise (`docs/examples/models/patrol_gunship.mdl` + `.tga`):**

![Patrol Gunship Example Model](docs/examples/models/patrol_gunship.png)

```text
patrol_gunship {
    touch   TOUCH_PLAYER
    model   "models\custom\patrol_gunship.mdl"
    skin    "models\custom\patrol_gunship.tga"
    shadow  SHADOW_PLANAR_LOW

    health  120
    enemy
    score   400

    attach      "helic_redflare"    "tag_flare1"
    attach      "helic_redflare"    "tag_flare2"
    attach abs  "vint_a3_red_big"   "tag_vint1"
    attach id   "smoke_black"       "PS_CAMPFIRE_HELIC_ALMOSTDEAD" origin
    script  "scripts\helic\patrol_gunship.scr"
}
```
*Try it:* Copy `patrol_gunship.mdl` and `patrol_gunship.tga` into `data\models\custom\`, add the block to `data\objects\helics.obj`, add a looping flight path (`Loop route = Repeat`), and test `tag_gun1`/`tag_gun2` lasers + smoke damage in `F6`.

---

### Tutorial 4: Multi-Phase Boss Helicopter Encounter
*Goal: A massive boss helicopter with 2 combat phases, faster movement and missile salvos below 50% HP, and a camera-shaking death explosion.*

```c
// File: scripts\boss\boss_overlord.scr
slots 24;
entry init = r0;
entry main = r10;
entry damaged = r20;
cash "expl_big", "boss_dead";
globals self, player;
functions MoveToNextWP, Shoot, CameraQuake, AttachActivate, vec_sub, random, create, remove;

// v16 = current combat phase (1 or 2)
// v20 = aim direction vector (occupies slots 20..23)
var float v16 = 1.0;
var vec v20;

routine r0 {
    self.f34 = 1500; // 1,500 Boss HP
    self.f23 = 60;   // Phase 1 waypoint speed
    self.f5[2] = 110;
}

routine r10 {
    if (self.f4) {
        return;
    }

    // Compute direction from boss to player
    vec_sub(player.f5, self.f5, v20);

    // Phase 1: Patrol with twin machine guns
    if (v16 == 1) {
        MoveToNextWP(1);
        if (random() < 0.15) {
            Shoot("e_wpn_bullet_green", "tag_lgun", v20);
            Shoot("e_wpn_bullet_green", "tag_rgun", v20);
        }
    } else if (v16 == 2) {
        // Phase 2 (< 750 HP): Faster patrol + heavy rockets
        MoveToNextWP(1);
        if (random() < 0.05) {
            Shoot("e_wpn_rocket_small", "tag_missile1", v20);
            Shoot("e_wpn_rocket_small", "tag_missile2", v20);
        }
    }
}

routine r20 {
    // Phase transition check
    if (self.f34 < 750 && v16 == 1) {
        v16 = 2;
        self.f23 = 90; // Increase waypoint speed in Phase 2
        AttachActivate("smoke_black");
        CameraQuake(1.5);
    }

    // Boss Defeat
    if (self.f34 <= 0) {
        self.f4 = 1;
        CameraQuake(3.0);
        create("expl_big", self.f5);
        create("boss_dead", self.f5);
        remove(self);
    }
}
```

**Matching `.obj` & Custom Asset Exercise (`docs/examples/models/boss_overlord.mdl` + `.tga`):**

![Boss Overlord Example Model](docs/examples/models/boss_overlord.png)

```text
boss_overlord {
    touch   TOUCH_PLAYER
    model   "models\custom\boss_overlord.mdl"
    skin    "models\custom\boss_overlord.tga"
    shadow  SHADOW_PLANAR_HIGH

    health  1500
    enemy
    score   2000

    attach      "helic_redflare"    "tag_flare1"
    attach      "helic_redflare"    "tag_flare2"
    attach abs  "vint_a3_red_big_i" "tag_vint1"
    attach abs  "vint_a3_red_big"   "tag_vint2"
    attach abs  "satellite_vint"    "tag_vint_small"
    attach id   "smoke_black"       "PS_CAMPFIRE_HELIC_ALMOSTDEAD" origin
    script  "scripts\boss\boss_overlord.scr"
}
```
*Try it:* Copy `boss_overlord.mdl` and `boss_overlord.tga` into `data\models\custom\`, add the block to `data\objects\helics.obj`, place `boss_overlord` near the end of a level with a boss patrol loop, and test both phases in `F6`.

---

## 8. Assigning, Compiling & Playtesting (F5 & F6)

### Assigning Scripts to Units in Map Studio:
1. Select the enemy unit or structure in the 3D viewport.
2. In the right-hand **Selected object** inspector panel, locate the **Script** row under **Object settings**.
3. Type the relative script path (e.g. `scripts\helic\patrol_gunship.scr`) or click the browse button.

### Compiling and Testing Workflow:
1. In Script Studio, press **`F5`** (or click **Compile & Save**). The code compiles in milliseconds, performs verification checks, and commits binary `.scr` bytecode to disk.
2. Switch back to the main map editor.
3. Press **`F6`** (**▶ Test Mission**).
4. The editor launches the game engine (auto-detecting OpenAirStrike Native or Legacy Original Engine). In OpenAirStrike, the map boots immediately via direct command-line arguments without altering `levels.txt`. In Legacy Direct3D 8 engines, the journal backup preserves original files.
5. Exit the game to immediately return to the editor with zero file corruption.

---

## 9. Dual-Engine Test Runner, Headless Map Verification & IntelliSense

### 9.1 Dual-Engine Test Runner (F6)
- **OpenAirStrike Native Win64 Engine (`as3d_game.exe`):**
  - Direct mission launch via command-line flags: `--data "<gameRoot>" --level <N> --god`.
  - Bypasses game menu screens and boots straight into gameplay.
  - Zero journal locking or file overwriting on `levels.txt`.
  - God Mode toggle option for safe in-game unit inspection.
- **Legacy Direct3D 8 Trilogy Engine (`AirStrike3D.exe`, `as3d2.exe`, `AirStrike3D II - Gulf.exe`):**
  - Full backward compatibility using safe journaled backup and restore.
  - Automatic DWM 8/16-bit mitigation and high DPI awareness applied.

### 9.2 Headless Map Integrity Verification (F7)
- Press **`F7`** in Map Studio or click **`🔍 Verify Map (Headless)…`** in the Test Mission dialog.
- OpenAirStrike executes in headless simulation mode (60–120 frames at 60 FPS) in under 1 second without opening a 3D window.
- Audits and verifies:
  1. Map boundaries and terrain mesh elevation.
  2. Mission initialization and helicopter spawn definitions.
  3. Missing script files (`.scr`).
  4. Missing 3D models (`.mdl`, `.obj`), texture skins, and audio samples.
  5. Waypoint route continuity and scroll progression.

### 9.3 101-Builtin Engine IntelliSense & Compatibility Linter
- **101 Complete Built-in Engine Database:**
  - 85 Original AirStrike 3D functions.
  - 16 Sequel Extensions (`TerraMorph`, `RadialDamagePlayer`, `WaterHeight`, `DetachEntity`, `GameOver`, `atan2`, `copysign`, `floor`, `floor2`, `fmod`, `G_SetPowerUpCount`, `IsMultiplayer`, `IsPlayerInGame`, `GetMapPosOfs`, `GetPlayerAccel`, `GetPlayersDistance`).
- **Live Autocomplete (Ctrl+Space):**
  - Typing an identifier or pressing `Ctrl+Space` displays matching builtins with `[AS3D]` or `[Sequel]` tags.
  - Pressing `Enter` or `Tab` completes the call and moves the cursor inside `()`.
- **Live Parameter Hints:**
  - Typing `(` after any builtin opens a parameter tooltip showing the full signature, return type, category, and description.
- **Sequel Engine Compatibility Filter & Linter:**
  - Set target engine to **Auto-Detect**, **AirStrike 3D [Original (85 Builtins)]**, or **Sequel Trilogy [101 Builtins]**.
  - If a script uses sequel-only functions like `TerraMorph` while targeting original AirStrike 3D, Script Studio displays an instant amber/red compatibility warning banner to prevent engine crashes.
- **Engine API Reference Tab:**
  - Search by keyword, filter between all 101 builtins vs functions called in the current script, and filter by engine target.
  - Double-click any entry to insert the function snippet directly into your code.
