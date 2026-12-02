using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// Master repository containing all 101 script built-in functions discovered in the engine.
    /// Original AirStrike 3D: 85 built-in functions.
    /// AirStrike II / Gulf Thunder: 101 built-in functions (16 sequel extensions).
    /// Signatures, argument order, and return types are verified against the engine executables
    /// and OpenAirStrike's RCSL builtin specification.
    /// </summary>
    public static class EngineBuiltinCatalog
    {
        public static readonly List<EngineBuiltin> All = new List<EngineBuiltin>
        {
            new EngineBuiltin { Name = "debug", Signature = "debug()", ReturnType = "void", Category = "Math / Debug", IsSequelOnly = false, Description = "No-op debug stub in release builds." },
            new EngineBuiltin { Name = "random", Signature = "random()", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Returns uniform pseudorandom float in [0.0, 1.0] (takes 0 arguments)." },
            new EngineBuiltin { Name = "crandom", Signature = "crandom()", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Returns centered pseudorandom float in [-1.0, +1.0]." },
            new EngineBuiltin { Name = "sin", Signature = "sin(deg)", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Calculates trigonometric sine of angle in degrees." },
            new EngineBuiltin { Name = "cos", Signature = "cos(deg)", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Calculates trigonometric cosine of angle in degrees." },
            new EngineBuiltin { Name = "tan", Signature = "tan(deg)", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Calculates trigonometric tangent of angle in degrees." },
            new EngineBuiltin { Name = "atan", Signature = "atan(x)", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Calculates arc tangent of x (AS3D quirk: scales input by pi/180 and returns radians)." },
            new EngineBuiltin { Name = "atan2", Signature = "atan2(y, x)", ReturnType = "float", Category = "Math", IsSequelOnly = true, Description = "Calculates two-argument arc tangent of (y, x)." },
            new EngineBuiltin { Name = "abs", Signature = "abs(x)", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Returns absolute value |x|." },
            new EngineBuiltin { Name = "min", Signature = "min(a, b)", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Returns lesser of two floats a and b." },
            new EngineBuiltin { Name = "max", Signature = "max(a, b)", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Returns greater of two floats a and b." },
            new EngineBuiltin { Name = "lerp", Signature = "lerp(t, a, b)", ReturnType = "float", Category = "Math", IsSequelOnly = false, Description = "Linear interpolation: a + (b - a) * t (note: t is the first argument)." },
            new EngineBuiltin { Name = "copysign", Signature = "copysign(x, sign)", ReturnType = "float", Category = "Math", IsSequelOnly = true, Description = "Returns magnitude of x with the sign of sign." },
            new EngineBuiltin { Name = "floor", Signature = "floor(x)", ReturnType = "float", Category = "Math", IsSequelOnly = true, Description = "Returns largest integer value less than or equal to x." },
            new EngineBuiltin { Name = "floor2", Signature = "floor2(x, step)", ReturnType = "float", Category = "Math", IsSequelOnly = true, Description = "Snaps x down to nearest multiple of step (x - fmod(x, step))." },
            new EngineBuiltin { Name = "fmod", Signature = "fmod(x, y)", ReturnType = "float", Category = "Math", IsSequelOnly = true, Description = "Floating-point remainder of x divided by y." },
            new EngineBuiltin { Name = "vec_copy", Signature = "vec_copy(src, dst)", ReturnType = "void", Category = "Vector", IsSequelOnly = false, Description = "Copies 3D vector components: dst = src (src first, dst second)." },
            new EngineBuiltin { Name = "vec_add", Signature = "vec_add(a, b, out)", ReturnType = "void", Category = "Vector", IsSequelOnly = false, Description = "Vector addition: out = a + b." },
            new EngineBuiltin { Name = "vec_sub", Signature = "vec_sub(a, b, out)", ReturnType = "void", Category = "Vector", IsSequelOnly = false, Description = "Vector subtraction: out = a - b." },
            new EngineBuiltin { Name = "vec_ma", Signature = "vec_ma(a, scale, b, out)", ReturnType = "void", Category = "Vector", IsSequelOnly = false, Description = "Vector multiply-accumulate: out = a + b * scale." },
            new EngineBuiltin { Name = "vec_length", Signature = "vec_length(v)", ReturnType = "float", Category = "Vector", IsSequelOnly = false, Description = "Returns Euclidean length/magnitude of 3D vector v." },
            new EngineBuiltin { Name = "vec_norm", Signature = "vec_norm(v)", ReturnType = "float", Category = "Vector", IsSequelOnly = false, Description = "Normalizes vector in-place to unit length and returns original length." },
            new EngineBuiltin { Name = "vec_scale", Signature = "vec_scale(v, s)", ReturnType = "void", Category = "Vector", IsSequelOnly = false, Description = "Scales 3D vector components in-place by scalar s." },
            new EngineBuiltin { Name = "vec_setlen", Signature = "vec_setlen(v, newLen)", ReturnType = "void", Category = "Vector", IsSequelOnly = false, Description = "Rescales 3D vector in-place to specified length (unchanged if zero)." },
            new EngineBuiltin { Name = "vec_toyaw", Signature = "vec_toyaw(v)", ReturnType = "float", Category = "Vector", IsSequelOnly = false, Description = "Calculates yaw angle in degrees from vector v (atan2(y, x) - 90; -90 if x == 0)." },
            new EngineBuiltin { Name = "vec_toangles", Signature = "vec_toangles(v, outAngles)", ReturnType = "void", Category = "Vector", IsSequelOnly = false, Description = "Converts directional vector v into Euler angles (-pitch, 0, yaw - 90) in degrees." },
            new EngineBuiltin { Name = "ClearAxis", Signature = "ClearAxis(axis)", ReturnType = "void", Category = "Vector", IsSequelOnly = false, Description = "Writes 3x3 identity matrix into 9 floats at axis pointer (e.g. self.f44)." },
            new EngineBuiltin { Name = "AnglesToAxis", Signature = "AnglesToAxis(angles, axis)", ReturnType = "void", Category = "Vector", IsSequelOnly = false, Description = "Builds 3x3 rotation matrix at axis from Euler angles (degrees)." },
            new EngineBuiltin { Name = "create", Signature = "create(defName, posVec)", ReturnType = "entity", Category = "Entity", IsSequelOnly = false, Description = "Spawns object defName at posVec with self's angles; runs its init synchronously and returns entity handle (or 0)." },
            new EngineBuiltin { Name = "remove", Signature = "remove(entity)", ReturnType = "void", Category = "Entity", IsSequelOnly = false, Description = "Marks entity and its attached children for removal and detaches it." },
            new EngineBuiltin { Name = "activate", Signature = "activate(entity)", ReturnType = "void", Category = "Entity", IsSequelOnly = false, Description = "Sets active bit on entity and its children (enables main execution)." },
            new EngineBuiltin { Name = "deactivate", Signature = "deactivate(entity)", ReturnType = "void", Category = "Entity", IsSequelOnly = false, Description = "Clears active bit on entity and its children (pauses main; render/touch/damage still run)." },
            new EngineBuiltin { Name = "getentity", Signature = "getentity(rawPtr)", ReturnType = "entity", Category = "Entity", IsSequelOnly = false, Description = "Converts a raw entity pointer (field 0) to an entity reference." },
            new EngineBuiltin { Name = "setskin", Signature = "setskin(entity, skinName)", ReturnType = "void", Category = "Entity", IsSequelOnly = false, Description = "Swaps texture skin of entity by name." },
            new EngineBuiltin { Name = "SetModel", Signature = "SetModel(modelName)", ReturnType = "void", Category = "Entity", IsSequelOnly = false, Description = "Replaces self's 3D model mesh by name." },
            new EngineBuiltin { Name = "SetFlag", Signature = "SetFlag(flags, bit)", ReturnType = "float", Category = "Entity", IsSequelOnly = false, Description = "Pure bitwise OR: returns int(flags) | int(bit). Assign result to self.f3." },
            new EngineBuiltin { Name = "ClearFlag", Signature = "ClearFlag(flags, bit)", ReturnType = "float", Category = "Entity", IsSequelOnly = false, Description = "Pure bitwise clear: returns int(flags) & ~int(bit). Assign result to self.f3." },
            new EngineBuiltin { Name = "AttachEntity", Signature = "AttachEntity(child, parent, tagName, flag)", ReturnType = "void", Category = "Attach", IsSequelOnly = false, Description = "Attaches child entity to parent model attachment tag (flag stored as boolean)." },
            new EngineBuiltin { Name = "DetachEntity", Signature = "DetachEntity(entity)", ReturnType = "void", Category = "Attach", IsSequelOnly = true, Description = "Detaches child entity from its parent attachment point." },
            new EngineBuiltin { Name = "AttachActivate", Signature = "AttachActivate(attachId)", ReturnType = "void", Category = "Attach", IsSequelOnly = false, Description = "Activates the first non-removed child of self matching attachId." },
            new EngineBuiltin { Name = "AttachDeactivate", Signature = "AttachDeactivate(attachId)", ReturnType = "void", Category = "Attach", IsSequelOnly = false, Description = "Deactivates the first non-removed child of self matching attachId." },
            new EngineBuiltin { Name = "AttachCallback", Signature = "AttachCallback(attachId, msg, p1, p2)", ReturnType = "void", Category = "Attach", IsSequelOnly = false, Description = "Synchronously dispatches callback event to the first active child matching attachId." },
            new EngineBuiltin { Name = "ParentCallback", Signature = "ParentCallback(msg, p1, p2)", ReturnType = "void", Category = "Attach", IsSequelOnly = false, Description = "Synchronously dispatches callback event upward to self's parent entity." },
            new EngineBuiltin { Name = "callback", Signature = "callback(target, msg, p1, p2)", ReturnType = "void", Category = "Attach", IsSequelOnly = false, Description = "Sets cb_msg/cb_parm1/cb_parm2 and synchronously runs target's callback entry." },
            new EngineBuiltin { Name = "move", Signature = "move(velVec)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Adds velVec * frametime to self.f5 (origin)." },
            new EngineBuiltin { Name = "movex", Signature = "movex(speed)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Adds speed * frametime to self.f5[0] (origin X)." },
            new EngineBuiltin { Name = "movey", Signature = "movey(speed)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Adds speed * frametime to self.f5[1] (origin Y)." },
            new EngineBuiltin { Name = "movez", Signature = "movez(speed)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Adds speed * frametime to self.f5[2] (origin Z)." },
            new EngineBuiltin { Name = "rotate", Signature = "rotate(rateVec)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Adds rateVec * frametime (deg/sec) to self.f14 (angles)." },
            new EngineBuiltin { Name = "rotatex", Signature = "rotatex(rate)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Adds rate * frametime (deg/sec) to self.f14[0] (pitch)." },
            new EngineBuiltin { Name = "rotatey", Signature = "rotatey(rate)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Adds rate * frametime (deg/sec) to self.f14[1] (roll)." },
            new EngineBuiltin { Name = "rotatez", Signature = "rotatez(rate)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Adds rate * frametime (deg/sec) to self.f14[2] (yaw)." },
            new EngineBuiltin { Name = "sleep", Signature = "sleep()", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Latent yield: waits until TMO timeout expires (use `latent sleep(seconds);`)." },
            new EngineBuiltin { Name = "RotateTo", Signature = "RotateTo(targetEnt, axes)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Turns self one frame step toward targetEnt at self.f24 deg/sec (axes: 1=yaw, 2=pitch)." },
            new EngineBuiltin { Name = "lRotateTo", Signature = "lRotateTo(targetEnt, axes)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Latent RotateTo: repeats every frame until aligned (use `latent lRotateTo(targetEnt, axes);`)." },
            new EngineBuiltin { Name = "RotateToClamp", Signature = "RotateToClamp(targetEnt, axes, maxAngle, minAngle)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Same as RotateTo, clamping turned axes to [minAngle, maxAngle]." },
            new EngineBuiltin { Name = "lRotateToClamp", Signature = "lRotateToClamp(targetEnt, axes, maxAngle, minAngle)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Latent RotateToClamp: repeats every frame until aligned within [minAngle, maxAngle]." },
            new EngineBuiltin { Name = "MoveToNextWP", Signature = "MoveToNextWP(align)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Advances self one frame step along waypoint path at self.f23 (wp_speed); aligns yaw if align != 0; writes wait delay to self.f37." },
            new EngineBuiltin { Name = "lMoveToNextWP", Signature = "lMoveToNextWP(align)", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Latent MoveToNextWP: repeats every frame until reaching next waypoint or path end (use `latent lMoveToNextWP(1);`)." },
            new EngineBuiltin { Name = "RotateToNextWP", Signature = "RotateToNextWP()", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Turns self yaw one frame step toward next waypoint direction at self.f24 deg/sec." },
            new EngineBuiltin { Name = "lRotateToNextWP", Signature = "lRotateToNextWP()", ReturnType = "void", Category = "Movement", IsSequelOnly = false, Description = "Latent RotateToNextWP: repeats every frame until aligned within 0.1 deg." },
            new EngineBuiltin { Name = "GetWaypointDelay", Signature = "GetWaypointDelay(wpIndex)", ReturnType = "float", Category = "Movement", IsSequelOnly = false, Description = "Returns wait delay configured on waypoint (wpIndex mod count), or 0.0 without a path." },
            new EngineBuiltin { Name = "TerrainHeight", Signature = "TerrainHeight(x, y)", ReturnType = "float", Category = "Environment", IsSequelOnly = false, Description = "Returns terrain elevation Z at world (x, y)." },
            new EngineBuiltin { Name = "WaterHeight", Signature = "WaterHeight(x, y)", ReturnType = "float", Category = "Environment", IsSequelOnly = true, Description = "Returns water surface elevation Z at world (x, y)." },
            new EngineBuiltin { Name = "TerraMorph", Signature = "TerraMorph(posVec, name)", ReturnType = "void", Category = "Environment", IsSequelOnly = true, Description = "Applies named terrain deformation / crater stamp at posVec." },
            new EngineBuiltin { Name = "Shoot", Signature = "Shoot(weaponName, tagName, dirVec)", ReturnType = "void", Category = "Combat", IsSequelOnly = false, Description = "Fires weapon definition from model socket tagName along dirVec; spawns projectile(s)." },
            new EngineBuiltin { Name = "Damage", Signature = "Damage(targetEnt, amount)", ReturnType = "void", Category = "Combat", IsSequelOnly = false, Description = "Applies amount * g_damage_factor damage to targetEnt and runs its damaged entry." },
            new EngineBuiltin { Name = "RadialDamage", Signature = "RadialDamage(centerVec, radius, damage)", ReturnType = "void", Category = "Combat", IsSequelOnly = false, Description = "Deals area-of-effect blast damage within radius (scaled by distance, frametime, g_damage_factor)." },
            new EngineBuiltin { Name = "RadialDamagePlayer", Signature = "RadialDamagePlayer(centerVec, radius, damage)", ReturnType = "void", Category = "Combat", IsSequelOnly = true, Description = "Deals area-of-effect blast damage targeting only player entities." },
            new EngineBuiltin { Name = "PlaceLight", Signature = "PlaceLight(posVec, colorVec, radius)", ReturnType = "void", Category = "FX", IsSequelOnly = false, Description = "Adds a dynamic point light for the current frame (max 32)." },
            new EngineBuiltin { Name = "CameraQuake", Signature = "CameraQuake(amount)", ReturnType = "void", Category = "FX", IsSequelOnly = false, Description = "Triggers screen-shake camera vibration of intensity amount." },
            new EngineBuiltin { Name = "LockTarget", Signature = "LockTarget()", ReturnType = "entity", Category = "Combat", IsSequelOnly = false, Description = "Picks nearest lockable enemy for self's player, marks it locked, and returns it (or 0)." },
            new EngineBuiltin { Name = "IsValidTarget", Signature = "IsValidTarget(entity)", ReturnType = "float", Category = "Combat", IsSequelOnly = false, Description = "Returns 1.0 if entity != 0, entity.f4 == 0, and entity.f34 > 0; else 0.0." },
            new EngineBuiltin { Name = "TraceLine", Signature = "TraceLine(fromVec, toVec, mask)", ReturnType = "entity", Category = "Combat", IsSequelOnly = false, Description = "Raycasts segment against entities (mask bit 1) and players (bit 2); returns first hit or 0." },
            new EngineBuiltin { Name = "TraceLineDamage", Signature = "TraceLineDamage(fromVec, toVec, damage)", ReturnType = "void", Category = "Combat", IsSequelOnly = false, Description = "Damages every opposing player or entity crossed by the segment." },
            new EngineBuiltin { Name = "Lightning", Signature = "Lightning([radius])", ReturnType = "void", Category = "FX", IsSequelOnly = false, Description = "Damages and draws lightning to targetable entities within 500 units (AS3D: 0 args) or radius units (AS2/Gulf: 1 arg)." },
            new EngineBuiltin { Name = "StartSound", Signature = "StartSound(soundFile)", ReturnType = "void", Category = "Audio", IsSequelOnly = false, Description = "Plays one-shot 3D sound at self (looked up in CASH kind 3 first)." },
            new EngineBuiltin { Name = "StartLoopingSound", Signature = "StartLoopingSound(soundFile)", ReturnType = "void", Category = "Audio", IsSequelOnly = false, Description = "Stops self's current looping sound and starts soundFile looping." },
            new EngineBuiltin { Name = "StopLoopingSound", Signature = "StopLoopingSound()", ReturnType = "void", Category = "Audio", IsSequelOnly = false, Description = "Stops self's active looping sound (takes 0 arguments)." },
            new EngineBuiltin { Name = "RespawnPlayer", Signature = "RespawnPlayer()", ReturnType = "void", Category = "Player", IsSequelOnly = false, Description = "Respawns self's player if self is a player entity." },
            new EngineBuiltin { Name = "EndLevel", Signature = "EndLevel()", ReturnType = "void", Category = "Game", IsSequelOnly = false, Description = "Marks mission victory and pauses simulation." },
            new EngineBuiltin { Name = "GameOver", Signature = "GameOver()", ReturnType = "void", Category = "Game", IsSequelOnly = true, Description = "Triggers immediate mission failure / game over sequence." },
            new EngineBuiltin { Name = "PushPlayer", Signature = "PushPlayer()", ReturnType = "void", Category = "Player", IsSequelOnly = false, Description = "Pushes self's player horizontally away from self (takes 0 arguments)." },
            new EngineBuiltin { Name = "G_AddPowerUp", Signature = "G_AddPowerUp(type, count)", ReturnType = "void", Category = "Player", IsSequelOnly = false, Description = "Adds count charges of power-up type (<16, capped at 99) to self's player." },
            new EngineBuiltin { Name = "G_UsePowerUp", Signature = "G_UsePowerUp()", ReturnType = "float", Category = "Player", IsSequelOnly = false, Description = "Uses current power-up of self's player and returns result code." },
            new EngineBuiltin { Name = "G_GetPowerUp", Signature = "G_GetPowerUp()", ReturnType = "float", Category = "Player", IsSequelOnly = false, Description = "Returns currently selected power-up type of self's player." },
            new EngineBuiltin { Name = "G_SetPowerUpCount", Signature = "G_SetPowerUpCount(type, count)", ReturnType = "void", Category = "Player", IsSequelOnly = true, Description = "Sets inventory charge count for power-up type directly." },
            new EngineBuiltin { Name = "G_AddMissiles", Signature = "G_AddMissiles(type, count)", ReturnType = "void", Category = "Player", IsSequelOnly = false, Description = "Adds count missiles of type (<5, capped at 99) to self's player." },
            new EngineBuiltin { Name = "G_UseMissile", Signature = "G_UseMissile()", ReturnType = "float", Category = "Player", IsSequelOnly = false, Description = "Fires current secondary missile of self's player and returns result code." },
            new EngineBuiltin { Name = "G_GetMissiles", Signature = "G_GetMissiles()", ReturnType = "float", Category = "Player", IsSequelOnly = false, Description = "Returns currently selected missile type of self's player." },
            new EngineBuiltin { Name = "G_GetUpgrade", Signature = "G_GetUpgrade(index)", ReturnType = "float", Category = "Player", IsSequelOnly = false, Description = "Returns weapon upgrade slot value (index < 20 in AS3D, < 9 in sequels)." },
            new EngineBuiltin { Name = "G_SetUpgrade", Signature = "G_SetUpgrade(index, value)", ReturnType = "void", Category = "Player", IsSequelOnly = false, Description = "Sets weapon upgrade slot value (index < 20 in AS3D, < 9 in sequels)." },
            new EngineBuiltin { Name = "ShowTutorialHint", Signature = "ShowTutorialHint(text)", ReturnType = "void", Category = "UI", IsSequelOnly = false, Description = "Displays tutorial banner text string." },
            new EngineBuiltin { Name = "PlayerFreezeHealth", Signature = "PlayerFreezeHealth(on)", ReturnType = "void", Category = "Player", IsSequelOnly = false, Description = "Increments (on != 0) or decrements (on == 0) player invulnerability counter." },
            new EngineBuiltin { Name = "PlayerDisableAction", Signature = "PlayerDisableAction(on)", ReturnType = "void", Category = "Player", IsSequelOnly = false, Description = "Disables (on != 0) or re-enables player input (clears p_action while disabled)." },
            new EngineBuiltin { Name = "FreezeHealth", Signature = "FreezeHealth(entity, on)", ReturnType = "void", Category = "Entity", IsSequelOnly = false, Description = "Sets (on != 0) or clears (on == 0) invulnerability flag on entity." },
            new EngineBuiltin { Name = "IsMultiplayer", Signature = "IsMultiplayer()", ReturnType = "float", Category = "Game", IsSequelOnly = true, Description = "Returns 1.0 in 2-player cooperative mode, 0.0 in single player." },
            new EngineBuiltin { Name = "IsPlayerInGame", Signature = "IsPlayerInGame(playerIndex)", ReturnType = "float", Category = "Player", IsSequelOnly = true, Description = "Returns 1.0 if player index (0 or 1) is currently active." },
            new EngineBuiltin { Name = "GetMapPosOfs", Signature = "GetMapPosOfs()", ReturnType = "float", Category = "Environment", IsSequelOnly = true, Description = "Returns current map scroll offset for the active camera mode." },
            new EngineBuiltin { Name = "GetPlayerAccel", Signature = "GetPlayerAccel(outVec)", ReturnType = "void", Category = "Player", IsSequelOnly = true, Description = "Writes 3-float player acceleration vector into outVec when self is a player entity." },
            new EngineBuiltin { Name = "GetPlayersDistance", Signature = "GetPlayersDistance()", ReturnType = "float", Category = "Player", IsSequelOnly = true, Description = "Returns distance between Player 1 and Player 2 in co-op." },
        };

        public static readonly Dictionary<string, EngineBuiltin> ByName =
            All.ToDictionary(b => b.Name, b => b, StringComparer.OrdinalIgnoreCase);

        public static readonly HashSet<string> SequelOnlyNames =
            new HashSet<string>(All.Where(b => b.IsSequelOnly).Select(b => b.Name), StringComparer.OrdinalIgnoreCase);

        public static readonly Dictionary<string, string> KnownApiDocs =
            All.ToDictionary(b => b.Name, b => b.Description, StringComparer.OrdinalIgnoreCase);

        public static EngineBuiltin Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            ByName.TryGetValue(name, out var b);
            return b;
        }

        public static IEnumerable<EngineBuiltin> Filter(string query, int engineFilter, bool sequelOnlyFilter = false)
        {
            var res = All.AsEnumerable();
            if (engineFilter == 1) // Original only
                res = res.Where(b => !b.IsSequelOnly);
            else if (engineFilter == 2 || sequelOnlyFilter) // Sequel only
                res = res.Where(b => b.IsSequelOnly);

            if (!string.IsNullOrWhiteSpace(query))
            {
                string q = query.Trim();
                res = res.Where(b =>
                    b.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    b.Description.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    b.Category.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    b.Signature.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            return res;
        }

        // ── Engine Globals (24 AS3D + 4 Sequel) ───────────────────────────────
        public static readonly string[] AllGlobals = new[]
        {
            "self", "other", "cb_msg", "cb_parm1", "cb_parm2",
            "player", "p_action", "p_scores", "p_lives", "p_stars",
            "p_speedfactor", "p_counter1", "p_counter2", "p_counter3", "p_weapon",
            "l_night", "l_water", "l_waterlevel", "frametime", "time",
            "camera", "g_map_pos", "g_damage_factor", "g_health_factor",
            // Sequel (AirStrike II / Gulf Thunder)
            "player1", "player2", "p_maxHealth", "cameramode",
        };

        public static readonly HashSet<string> KnownGlobalSet =
            new HashSet<string>(AllGlobals, StringComparer.Ordinal);

        public static readonly HashSet<string> SequelOnlyGlobals =
            new HashSet<string>(new[] { "player1", "player2", "p_maxHealth", "cameramode" }, StringComparer.Ordinal);

        // ── Entity Fields (f0..f52, verified against OpenAirStrike world.h) ───
        public sealed class EntityFieldInfo
        {
            public int Index;
            public string Name;
            public string Type;
            public string Description;
            public string FieldToken => "f" + Index;
            public string TooltipText => string.Format(CultureInfo.InvariantCulture,
                ".f{0} ({1} : {2})\r\n{3}", Index, Name, Type, Description);
        }

        public static readonly List<EntityFieldInfo> EntityFields = new List<EntityFieldInfo>
        {
            new EntityFieldInfo { Index = 0,  Name = "self_ptr",      Type = "pointer", Description = "Internal engine back-pointer to the entity struct." },
            new EntityFieldInfo { Index = 1,  Name = "age",           Type = "float",   Description = "Seconds since spawn; automatically incremented by frametime each frame." },
            new EntityFieldInfo { Index = 2,  Name = "class",         Type = "float",   Description = "Entity category: 1=player, 2=enemy, 4=projectile, 5=civilian (sequels)." },
            new EntityFieldInfo { Index = 3,  Name = "flags",         Type = "flags",   Description = "Bitmask: 0x1 ONGROUND, 0x2 ONGROUND_NORMAL, 0x4 ONWATER, 0x10 NODRAW, 0x20 NOVIEWSTATE, 0x100 NONTARGET, 0x1000 PRECISE." },
            new EntityFieldInfo { Index = 4,  Name = "dead",          Type = "float",   Description = "Non-zero (1.0) when dead/destroyed; blocks further damage." },
            new EntityFieldInfo { Index = 5,  Name = "origin",        Type = "vec3",    Description = "World position [X, Y, Z] (fields f5..f7). Modified by move*()." },
            new EntityFieldInfo { Index = 8,  Name = "attach_offset", Type = "vec3",    Description = "Child attachment offset [X, Y, Z] in parent axes (fields f8..f10)." },
            new EntityFieldInfo { Index = 11, Name = "prev_origin",   Type = "vec3",    Description = "Engine copy of previous frame world position (fields f11..f13)." },
            new EntityFieldInfo { Index = 14, Name = "angles",        Type = "vec3",    Description = "Euler orientation [Pitch, Roll, Yaw] in degrees (fields f14..f16; f14[2]=180 faces South)." },
            new EntityFieldInfo { Index = 17, Name = "velocity",      Type = "vec3",    Description = "Velocity vector [Vx, Vy, Vz] in units/sec (fields f17..f19). Apply with move(self.f17)." },
            new EntityFieldInfo { Index = 20, Name = "scratch",       Type = "vec3",    Description = "Free script vector slot (fields f20..f22; often used for angular velocity)." },
            new EntityFieldInfo { Index = 23, Name = "wp_speed",      Type = "float",   Description = "Waypoint travel speed in units/sec used by MoveToNextWP / lMoveToNextWP." },
            new EntityFieldInfo { Index = 24, Name = "wp_turn_rate",  Type = "float",   Description = "Turn rate in degrees/sec used by RotateTo* and RotateToNextWP." },
            new EntityFieldInfo { Index = 25, Name = "wp_bank",       Type = "float",   Description = "Banking roll factor during waypoint turns (bank = turn * wp_bank / 4.8)." },
            new EntityFieldInfo { Index = 28, Name = "color",         Type = "vec4",    Description = "RGBA render tint multiplier [R, G, B, A] (fields f28..f31, defaults to 1.0)." },
            new EntityFieldInfo { Index = 32, Name = "scale",         Type = "float",   Description = "Uniform 3D model scale override (0.0 = default scale)." },
            new EntityFieldInfo { Index = 33, Name = "frame",         Type = "float",   Description = "Model animation frame index (truncated to int by renderer)." },
            new EntityFieldInfo { Index = 34, Name = "health",        Type = "float",   Description = "Hit Points (HP). Subtracted before entry damaged runs." },
            new EntityFieldInfo { Index = 35, Name = "damage",        Type = "float",   Description = "Base collision/lightning damage dealt by this entity." },
            new EntityFieldInfo { Index = 36, Name = "score",         Type = "float",   Description = "Score awarded to player when this entity is destroyed." },
            new EntityFieldInfo { Index = 37, Name = "wp_wait",       Type = "float",   Description = "Wait delay of most recently reached waypoint (written by MoveToNextWP)." },
            new EntityFieldInfo { Index = 38, Name = "render_type",   Type = "int",     Description = "Internal renderer state block start." },
            new EntityFieldInfo { Index = 44, Name = "axis",          Type = "mat3",    Description = "3x3 orientation rotation matrix (fields f44..f52; ClearAxis / AnglesToAxis)." },
        };

        public static readonly Dictionary<int, EntityFieldInfo> EntityFieldsByIndex =
            EntityFields.ToDictionary(f => f.Index, f => f);

        public static EntityFieldInfo FindEntityField(int index)
        {
            EntityFieldsByIndex.TryGetValue(index, out var info);
            return info;
        }

        public static List<EntityFieldInfo> FilterEntityFields(string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return EntityFields;
            string p = prefix.Trim();
            return EntityFields.Where(f =>
                f.FieldToken.StartsWith(p, StringComparison.OrdinalIgnoreCase) ||
                f.Name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        }

        /// <summary>
        /// Returns the exact argument count expected by the engine for builtin <paramref name="b"/>.
        /// </summary>
        public static int GetExpectedArity(EngineBuiltin b, bool targetOriginalAs3d)
        {
            if (b == null) return -1;
            if (b.Name.Equals("Lightning", StringComparison.OrdinalIgnoreCase))
                return targetOriginalAs3d ? 0 : 1;
            int lp = b.Signature.IndexOf('(');
            int rp = b.Signature.LastIndexOf(')');
            if (lp < 0 || rp <= lp) return 0;
            string inside = b.Signature.Substring(lp + 1, rp - lp - 1).Trim();
            if (inside.Length == 0) return 0;
            return inside.Split(',').Length;
        }
    }

    public sealed class ScriptWarning
    {
        public int Line;
        public string Message;
        public override string ToString() => Line > 0 ? "Ln " + Line + ": " + Message : Message;
    }

    /// <summary>
    /// Static analyzer for C-like RCSL scripts: catches builtin arity mismatches,
    /// target-engine incompatibilities, vec slot overlaps, and engine runtime quirks.
    /// </summary>
    public static class ScriptStaticAnalyzer
    {
        private static string StripComments(string text)
        {
            return Regex.Replace(text ?? "", @"//[^\r\n]*|/\*.*?\*/",
                m => new string('\n', m.Value.Count(c => c == '\n')), RegexOptions.Singleline);
        }

        private static int LineOf(string text, int index)
        {
            int line = 1;
            int lim = Math.Min(index, text.Length);
            for (int i = 0; i < lim; i++)
                if (text[i] == '\n') line++;
            return line;
        }

        private static int CountCallArgs(string argText)
        {
            string s = argText.Trim();
            if (s.Length == 0) return 0;
            int count = 1, depth = 0;
            bool inStr = false;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (inStr)
                {
                    if (ch == '\\' && i + 1 < s.Length) { i++; continue; }
                    if (ch == '"') inStr = false;
                    continue;
                }
                if (ch == '"') { inStr = true; continue; }
                if (ch == '(' || ch == '[') depth++;
                else if (ch == ')' || ch == ']') depth--;
                else if (ch == ',' && depth == 0) count++;
            }
            return count;
        }

        public static List<ScriptWarning> Analyze(string source, bool targetOriginalAs3d)
        {
            var warnings = new List<ScriptWarning>();
            if (string.IsNullOrWhiteSpace(source)) return warnings;

            string clean = StripComments(source);

            // 1. Parse slots, entries, cash, var declarations
            int declaredSlots = 16;
            var mSlots = Regex.Match(clean, @"\bslots\s+(\d+)\s*;");
            if (mSlots.Success) int.TryParse(mSlots.Groups[1].Value, out declaredSlots);

            var entryRoles = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(clean, @"\bentry\s+(init|main|damaged|touched|callback)\s*=\s*([A-Za-z_][A-Za-z0-9_]*)\s*;"))
                entryRoles[m.Groups[2].Value] = m.Groups[1].Value;

            var cashNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match mCash in Regex.Matches(clean, @"\bcash\s+([^;]+);"))
            {
                foreach (Match mStr in Regex.Matches(mCash.Groups[1].Value, @"""((?:[^""\\]|\\.)*)"""))
                    cashNames.Add(mStr.Groups[1].Value.Replace(@"\\", @"\"));
            }

            // 2. Check var vec vN slot bounds & overlaps (vec occupies N..N+3)
            var vecRanges = new List<Tuple<int, int>>(); // (slot, line)
            var varFloatSlots = new List<Tuple<int, int>>();
            foreach (Match m in Regex.Matches(clean, @"\bvar\s+(vec|float)\s+v(\d+)\b"))
            {
                int slot = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                int ln = LineOf(clean, m.Index);
                if (m.Groups[1].Value == "vec")
                {
                    vecRanges.Add(Tuple.Create(slot, ln));
                    if (slot + 3 >= declaredSlots)
                        warnings.Add(new ScriptWarning { Line = ln, Message = string.Format(CultureInfo.InvariantCulture,
                            "`var vec v{0}` occupies slots {0}..{1}, which exceeds `slots {2}`.", slot, slot + 3, declaredSlots) });
                }
                else
                {
                    varFloatSlots.Add(Tuple.Create(slot, ln));
                }
            }
            for (int i = 0; i < vecRanges.Count; i++)
            {
                int sA = vecRanges[i].Item1;
                for (int j = i + 1; j < vecRanges.Count; j++)
                {
                    int sB = vecRanges[j].Item1;
                    if (Math.Abs(sA - sB) < 4)
                        warnings.Add(new ScriptWarning { Line = vecRanges[j].Item2, Message = string.Format(CultureInfo.InvariantCulture,
                            "`var vec v{0}` overlaps with `var vec v{1}` (each vec uses 4 slots).", sB, sA) });
                }
                foreach (var vf in varFloatSlots)
                {
                    if (vf.Item1 > sA && vf.Item1 <= sA + 3)
                        warnings.Add(new ScriptWarning { Line = vf.Item2, Message = string.Format(CultureInfo.InvariantCulture,
                            "`var float v{0}` collides with storage slot of `var vec v{1}` (slots {1}..{2}).", vf.Item1, sA, sA + 3) });
                }
            }

            // Also check direct vN references against vec storage slots and declaredSlots
            var vecStorageWarned = new HashSet<int>();
            foreach (Match m in Regex.Matches(clean, @"\bv(\d+)\b"))
            {
                int slot = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (slot < 16 || slot >= declaredSlots) continue; // compiler catches out-of-range
                foreach (var vr in vecRanges)
                {
                    if (slot > vr.Item1 && slot <= vr.Item1 + 3 && vecStorageWarned.Add(slot))
                        warnings.Add(new ScriptWarning { Line = LineOf(clean, m.Index), Message = string.Format(CultureInfo.InvariantCulture,
                            "`v{0}` overlaps storage of `var vec v{1}` (slots {1}..{2}); use v{1}[{3}] instead.", slot, vr.Item1, vr.Item1 + 3, slot - vr.Item1 - 1) });
                }
            }

            // 3. Sequel-only globals check when targeting original AS3D
            if (targetOriginalAs3d)
            {
                foreach (Match mGlob in Regex.Matches(clean, @"\bglobals\s+([^;]+);"))
                {
                    int ln = LineOf(clean, mGlob.Index);
                    foreach (string g in mGlob.Groups[1].Value.Split(',').Select(x => x.Trim()))
                    {
                        if (EngineBuiltinCatalog.SequelOnlyGlobals.Contains(g))
                            warnings.Add(new ScriptWarning { Line = ln, Message = "Global `" + g + "` is Sequel-only (not present in original AirStrike 3D)." });
                    }
                }
            }

            // 4. Per-routine checks (other in damaged, latent in non-main, builtin arity, cash hints)
            var routineMatches = Regex.Matches(clean, @"\broutine\s+([A-Za-z_][A-Za-z0-9_]*)\s*\{");
            var missingCashWarned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match rm in routineMatches)
            {
                string rName = rm.Groups[1].Value;
                int bodyStart = rm.Index + rm.Length;
                int depth = 1, pos = bodyStart;
                bool inStr = false;
                while (pos < clean.Length && depth > 0)
                {
                    char ch = clean[pos];
                    if (inStr)
                    {
                        if (ch == '\\' && pos + 1 < clean.Length) { pos += 2; continue; }
                        if (ch == '"') inStr = false;
                    }
                    else
                    {
                        if (ch == '"') inStr = true;
                        else if (ch == '{') depth++;
                        else if (ch == '}') depth--;
                    }
                    pos++;
                }
                int bodyLen = Math.Max(0, pos - 1 - bodyStart);
                string body = clean.Substring(bodyStart, bodyLen);

                entryRoles.TryGetValue(rName, out string role);

                // 4a. `other` inside `entry damaged`
                if (role == "damaged")
                {
                    var mOther = Regex.Match(body, @"\bother\b");
                    if (mOther.Success)
                        warnings.Add(new ScriptWarning { Line = LineOf(clean, bodyStart + mOther.Index), Message =
                            "`other` is used in `entry damaged` (" + rName + "), but the engine only sets `other` during `touched`." });
                }

                // 4b. `latent` inside non-main entry handler
                if (!string.IsNullOrEmpty(role) && role != "main")
                {
                    var mLat = Regex.Match(body, @"\blatent\b");
                    if (mLat.Success)
                        warnings.Add(new ScriptWarning { Line = LineOf(clean, bodyStart + mLat.Index), Message =
                            "`latent` call inside `entry " + role + "` (" + rName + "): non-main handlers restore pc on yield, abandoning remaining statements." });
                }

                // 4c. Builtin calls: arity, sequel compatibility, and CASH hints
                foreach (Match cm in Regex.Matches(body, @"(?<lat>\blatent(?:\s*\([^)]*\))?\s+)?(?<fn>[A-Za-z_][A-Za-z0-9_]*)\s*\("))
                {
                    string fn = cm.Groups["fn"].Value;
                    if (fn == "if" || fn == "while" || fn == "bits" || fn == "pushf" || fn == "latent") continue;
                    var b = EngineBuiltinCatalog.Find(fn);
                    if (b == null) continue;

                    int callLine = LineOf(clean, bodyStart + cm.Index);
                    // Extract balanced argument substring
                    int aStart = cm.Index + cm.Length;
                    int aDepth = 1, aPos = aStart;
                    bool aInStr = false;
                    while (aPos < body.Length && aDepth > 0)
                    {
                        char ch = body[aPos];
                        if (aInStr)
                        {
                            if (ch == '\\' && aPos + 1 < body.Length) { aPos += 2; continue; }
                            if (ch == '"') aInStr = false;
                        }
                        else
                        {
                            if (ch == '"') aInStr = true;
                            else if (ch == '(') aDepth++;
                            else if (ch == ')') aDepth--;
                        }
                        aPos++;
                    }
                    string argSub = aDepth == 0 ? body.Substring(aStart, aPos - 1 - aStart) : "";
                    int actualArgs = CountCallArgs(argSub);
                    bool isLatent = cm.Groups["lat"].Success;

                    if (targetOriginalAs3d && b.IsSequelOnly)
                        warnings.Add(new ScriptWarning { Line = callLine, Message = "`" + b.Name + "` is Sequel-only (unsupported in original AirStrike 3D)." });

                    int expected = EngineBuiltinCatalog.GetExpectedArity(b, targetOriginalAs3d);
                    bool isLatentSleep = isLatent && b.Name.Equals("sleep", StringComparison.OrdinalIgnoreCase) && actualArgs == 1;
                    if (expected >= 0 && actualArgs != expected && !isLatentSleep)
                    {
                        warnings.Add(new ScriptWarning { Line = callLine, Message = string.Format(CultureInfo.InvariantCulture,
                            "`{0}` expects {1} argument(s) ({2}), got {3}.", b.Name, expected, b.Signature, actualArgs) });
                    }

                    // CASH precache check for create("name", ...) and StartSound("file")
                    if (b.Name.Equals("create", StringComparison.OrdinalIgnoreCase) || b.Name.Equals("StartSound", StringComparison.OrdinalIgnoreCase))
                    {
                        var mFirstStr = Regex.Match(argSub.TrimStart(), @"^""((?:[^""\\]|\\.)*)""");
                        if (mFirstStr.Success)
                        {
                            string asset = mFirstStr.Groups[1].Value.Replace(@"\\", @"\");
                            if (!string.IsNullOrEmpty(asset) && !cashNames.Contains(asset) && missingCashWarned.Add(asset))
                                warnings.Add(new ScriptWarning { Line = callLine, Message =
                                    "`" + b.Name + "(\"" + asset + "\")` is not precached in `cash` (consider adding it to `cash` to prevent runtime hitching)." });
                        }
                    }
                }
            }

            return warnings;
        }
    }

    /// <summary>
    /// Automatically synchronizes `slots`, `globals`, and `functions` headers with what
    /// the script's routines actually reference.
    /// </summary>
    public static class ScriptHeaderSync
    {
        public static Tuple<string, List<string>> SyncHeaders(string source)
        {
            var changes = new List<string>();
            if (string.IsNullOrWhiteSpace(source)) return Tuple.Create(source ?? "", changes);

            // Strip comments & strings for scanning routine bodies only
            int firstRoutineIdx = Regex.Match(source, @"\broutine\b").Index;
            string bodyRaw = firstRoutineIdx > 0 ? source.Substring(firstRoutineIdx) : source;
            string bodyClean = Regex.Replace(bodyRaw, @"//[^\r\n]*|/\*.*?\*/|""(?:[^""\\]|\\.)*""", " ", RegexOptions.Singleline);

            // Collect referenced globals and builtins in routine bodies
            var usedGlobals = new List<string>();
            var usedGlobalSet = new HashSet<string>(StringComparer.Ordinal);
            var usedFuncs = new List<string>();
            var usedFuncSet = new HashSet<string>(StringComparer.Ordinal);
            int maxSlot = 15;

            foreach (Match m in Regex.Matches(bodyClean, @"\b([A-Za-z_][A-Za-z0-9_]*)\b"))
            {
                string id = m.Groups[1].Value;
                if (EngineBuiltinCatalog.KnownGlobalSet.Contains(id) && usedGlobalSet.Add(id))
                    usedGlobals.Add(id);

                var mVar = Regex.Match(id, @"^v(\d+)$");
                if (mVar.Success)
                {
                    int sl = int.Parse(mVar.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (sl > maxSlot) maxSlot = sl;
                }
            }

            foreach (Match m in Regex.Matches(bodyClean, @"\b([A-Za-z_][A-Za-z0-9_]*)\s*\("))
            {
                string id = m.Groups[1].Value;
                var b = EngineBuiltinCatalog.Find(id);
                if (b != null && usedFuncSet.Add(b.Name))
                    usedFuncs.Add(b.Name);
            }

            // Account for top-level `var vec vN;` (occupies N..N+3) and `var float vN`
            string headerClean = Regex.Replace(firstRoutineIdx > 0 ? source.Substring(0, firstRoutineIdx) : source,
                @"//[^\r\n]*|/\*.*?\*/", " ", RegexOptions.Singleline);
            foreach (Match m in Regex.Matches(headerClean, @"\bvar\s+(vec|float)\s+v(\d+)\b"))
            {
                int sl = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                int end = m.Groups[1].Value == "vec" ? sl + 3 : sl;
                if (end > maxSlot) maxSlot = end;
            }
            int neededSlots = Math.Max(16, maxSlot + 1);

            string result = source;

            // 1. Update `slots N;`
            var mSlots = Regex.Match(result, @"\bslots\s+(\d+)\s*;");
            if (mSlots.Success)
            {
                int curSlots = int.Parse(mSlots.Groups[1].Value, CultureInfo.InvariantCulture);
                if (neededSlots > curSlots)
                {
                    result = result.Substring(0, mSlots.Index) + "slots " + neededSlots + ";" + result.Substring(mSlots.Index + mSlots.Length);
                    changes.Add(string.Format(CultureInfo.InvariantCulture, "slots {0} -> {1}", curSlots, neededSlots));
                }
            }

            // 2. Sync `globals ...;`
            var mGlob = Regex.Match(result, @"\bglobals\s+([^;]+);");
            if (mGlob.Success)
            {
                var existing = mGlob.Groups[1].Value.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                var existingSet = new HashSet<string>(existing, StringComparer.Ordinal);
                var added = usedGlobals.Where(g => existingSet.Add(g)).ToList();
                if (added.Count > 0)
                {
                    existing.AddRange(added);
                    result = result.Substring(0, mGlob.Index) + "globals " + string.Join(", ", existing) + ";" + result.Substring(mGlob.Index + mGlob.Length);
                    changes.Add("globals + " + string.Join(", ", added));
                }
            }
            else if (usedGlobals.Count > 0)
            {
                int insAt = FindHeaderInsertPos(result);
                string line = "globals " + string.Join(", ", usedGlobals) + ";\r\n";
                result = result.Insert(insAt, line);
                changes.Add("added globals: " + string.Join(", ", usedGlobals));
            }

            // 3. Sync `functions ...;`
            var mFunc = Regex.Match(result, @"\bfunctions\s+([^;]+);");
            if (mFunc.Success)
            {
                var existing = mFunc.Groups[1].Value.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                var existingSet = new HashSet<string>(existing, StringComparer.Ordinal);
                var added = usedFuncs.Where(f => existingSet.Add(f)).ToList();
                if (added.Count > 0)
                {
                    existing.AddRange(added);
                    result = result.Substring(0, mFunc.Index) + "functions " + string.Join(", ", existing) + ";" + result.Substring(mFunc.Index + mFunc.Length);
                    changes.Add("functions + " + string.Join(", ", added));
                }
            }
            else if (usedFuncs.Count > 0)
            {
                int insAt = FindHeaderInsertPos(result);
                string line = "functions " + string.Join(", ", usedFuncs) + ";\r\n";
                result = result.Insert(insAt, line);
                changes.Add("added functions: " + string.Join(", ", usedFuncs));
            }

            return Tuple.Create(result, changes);
        }

        private static int FindHeaderInsertPos(string source)
        {
            var m = Regex.Match(source, @"\broutine\b");
            return m.Success ? m.Index : source.Length;
        }
    }
}
