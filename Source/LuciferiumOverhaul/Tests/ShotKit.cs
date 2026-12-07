#if JB_TESTS
// Test-only helpers for the Workshop gallery shots and clips (suite lo.shots). Compiled only in test builds; never shipped.
// Same file (with another namespace) in RimWard and Luciferium Overhaul. Frame-driven suites: "yield return N" waits N frames.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using JBFramework.Testing;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LuciferiumOverhaul.Tests
{
    internal static class Cam
    {
        public static bool On; public static Vector3 Pos; public static float Size = 12f;
        public static void Set(IntVec3 c, float size, float dx = 0f, float dz = 0f)
        {
            On = true; Pos = c.ToVector3Shifted() + new Vector3(dx, 0f, dz); Size = size;
            Apply();
        }
        public static void Off() { On = false; }
        public static void Apply() { if (On) { try { Find.CameraDriver.SetRootPosAndSize(Pos, Size); } catch { } } }
    }

    // test only: no tooltip under the (virtual) mouse in the corner, no alert column (what a gallery shot must not show)
    [HarmonyPatch(typeof(TooltipHandler), nameof(TooltipHandler.DoTooltipGUI))]
    internal static class Shot_NoTips { static bool Prefix() => !Sh.NoTips; }
    [HarmonyPatch(typeof(AlertsReadout), "AlertsReadoutOnGUI")]
    internal static class Shot_NoAlerts { static bool Prefix() => !Sh.NoAlerts; }

    [HarmonyPatch(typeof(MouseoverReadout), nameof(MouseoverReadout.MouseoverReadoutOnGUI))]
    internal static class Shot_NoReadout { static bool Prefix() => !Sh.NoTips; }

    [HarmonyPatch(typeof(MoteText), nameof(MoteText.DrawGUIOverlay))]
    internal static class Shot_NoMotes { static bool Prefix() => !Sh.NoTips; }

    internal static class Sh
    {
        public static bool NoTips, NoAlerts;
        /// <summary>Waits <paramref name="frames"/> frames and keeps the camera where the suite put it.</summary>
        public static IEnumerable<int> Wait(int frames) { for (int i = 0; i < frames; i++) { Cam.Apply(); yield return 1; } }

        /// <summary>No dev mode, no loose messages and letters, no debug windows (what must not be in a gallery shot).</summary>
        public static void Tidy()
        {
            try { Prefs.DevMode = false; } catch { }
            if (!KeepMessages) { try { Messages.Clear(); } catch { } }
            try { foreach (var l in Find.LetterStack.LettersListForReading.Where(x => !(x is ChoiceLetter) || KeepLetters == null || !KeepLetters(x)).ToList()) Find.LetterStack.RemoveLetter(l); } catch { }
            try { foreach (var w in Find.WindowStack.Windows.Where(w => w.GetType().Name.StartsWith("EditWindow")).ToList()) Find.WindowStack.TryRemove(w, false); } catch { }
        }
        public static Func<Letter, bool> KeepLetters;
        public static bool KeepMessages;

        /// <summary>One shot: tidy, let the frame settle, capture at the end of a frame, wait for the file to be written.</summary>
        public static IEnumerable<int> Take(TestContext t, string name, int settle = 6)
        {
            Tidy();
            foreach (int y in Wait(settle)) yield return y;
            Tidy();
            t.Shot(name);
            foreach (int y in Wait(4)) yield return y;
            t.Note("shot " + name);
        }

        /// <summary>A frame sequence for a clip: <paramref name="count"/> shots, one every <paramref name="every"/> frames. <paramref name="each"/> may change the scene.</summary>
        public static IEnumerable<int> Clip(TestContext t, string name, int count, int every, Action<int> each = null)
        {
            for (int i = 0; i < count; i++)
            {
                each?.Invoke(i);
                Tidy();
                t.Shot(name + "_" + i.ToString("0000"));
                foreach (int y in Wait(every)) yield return y;
            }
            t.Note("clip " + name + ": " + count + " frames");
        }

        /// <summary>Local noon (sun straight above, no shadows to speak of).</summary>
        public static void Noon(Map map)
        {
            try
            {
                float lon = Find.WorldGrid.LongLatOf(map.Tile).x;
                int hour = GenDate.HourOfDay(Find.TickManager.TicksAbs, lon);
                int add = ((12 - hour + 24) % 24) * 2500;
                if (add != 0) Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + add);
            }
            catch (Exception e) { Log.Warning("[shots] noon: " + e.Message); }
        }

        public static void Pause() { try { Find.TickManager.CurTimeSpeed = TimeSpeed.Paused; } catch { } }
        public static void Speed(TimeSpeed s) { try { Find.TickManager.CurTimeSpeed = s; } catch { } }

        public static void ClearThings(Map map, CellRect rect, bool buildings = false)
        {
            foreach (var c in rect)
            {
                if (!c.InBounds(map)) continue;
                foreach (var th in c.GetThingList(map).ToList())
                {
                    var cat = th.def.category;
                    if (cat == ThingCategory.Plant || cat == ThingCategory.Filth || cat == ThingCategory.Item || (buildings && cat == ThingCategory.Building && !th.def.building.isNaturalRock))
                        { if (!th.Destroyed) th.Destroy(DestroyMode.Vanish); }
                }
                map.fogGrid.Unfog(c);
            }
        }

        /// <summary>An open patch (no rock, no water, no building, buildable ground; plants, items and filth are allowed: they are cleared) with a ring of 3 cells around it.</summary>
        public static bool FindOpen(Map map, int w, int h, out CellRect rect, int startRadius = 4, float maxRadius = 70f)
        {
            rect = default;
            var center = TestCells.Anchor(map);
            foreach (var c in GenRadial.RadialCellsAround(center, maxRadius, true))
            {
                if (c.DistanceTo(center) < startRadius) continue;
                var r = CellRect.CenteredOn(c, w, h);
                var big = r.ExpandedBy(4);
                if (!big.InBounds(map)) continue;
                bool ok = true;
                foreach (var cell in big)
                {
                    var terr = cell.GetTerrain(map);
                    if (terr == null || terr.passability == Traversability.Impassable || terr.IsWater || terr.affordances == null || !terr.affordances.Contains(TerrainAffordanceDefOf.Medium)) { ok = false; break; }
                    if (cell.GetFirstBuilding(map) != null || cell.Roofed(map) && cell.GetRoof(map).isThickRoof) { ok = false; break; }
                }
                if (ok) { rect = r; return true; }
            }
            return false;
        }

        /// <summary>A walled room without roof (full daylight): returns the inner rect; the door is in the middle of the south wall.</summary>
        public static bool Room(Map map, int w, int h, TerrainDef floor, ThingDef wallStuff, out CellRect inner, List<Thing> made = null, int startRadius = 4)
        {
            inner = default;
            if (!FindOpen(map, w + 2, h + 2, out CellRect outer, startRadius)) return false;
            ClearThings(map, outer.ExpandedBy(6));
            inner = outer.ContractedBy(1);
            foreach (var c in inner) { if (floor != null) map.terrainGrid.SetTerrain(c, floor); map.roofGrid.SetRoof(c, null); }
            int doorX = outer.minX + outer.Width / 2;
            foreach (IntVec3 c in outer.EdgeCells)
            {
                bool door = c.z == outer.minZ && c.x == doorX;
                var def = door ? ThingDefOf.Door : ThingDefOf.Wall;
                var th = ThingMaker.MakeThing(def, wallStuff);
                th.SetFaction(Faction.OfPlayer);
                GenSpawn.Spawn(th, c, map);
                made?.Add(th);
            }
            return true;
        }

        public static Thing Put(Map map, ThingDef def, IntVec3 c, Rot4 rot, ThingDef stuff = null, List<Thing> made = null, bool faction = true)
        {
            if (def.MadeFromStuff && stuff == null) stuff = GenStuff.DefaultStuffFor(def);
            var th = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff : null);
            if (faction && def.CanHaveFaction) th.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(th, c, map, rot);
            made?.Add(th);
            return th;
        }

        /// <summary>Tends every tendable wound of a pawn (bandages instead of bare blood).</summary>
        public static void Bandage(Pawn p, float quality = 0.7f)
        {
            try { foreach (var h in p.health.hediffSet.hediffs.OfType<Hediff_Injury>().Where(x => x.TendableNow()).ToList()) h.Tended(quality, quality, 0); } catch (Exception e) { Log.Warning("[shots] bandage: " + e.Message); }
        }

        public static void RemoveBlood(Map map, CellRect around)
        {
            foreach (var c in around) if (c.InBounds(map)) foreach (var th in c.GetThingList(map).ToList()) if (th.def.category == ThingCategory.Filth && !th.Destroyed) th.Destroy(DestroyMode.Vanish);
        }

        /// <summary>Several wounds of different kinds on a pawn (no bleed-out: the harness cares for that by tending).</summary>
        public static void Hurt(Pawn p, int n, System.Random rnd)
        {
            var defs = new[] { DamageDefOf.Cut, DamageDefOf.Bite, DamageDefOf.Blunt, DamageDefOf.Burn, DamageDefOf.Scratch };
            var parts = p.RaceProps.body.AllParts.Where(x => x.depth == BodyPartDepth.Outside && x.def.defName != "Head" && x.def.defName != "Neck").ToList();
            for (int i = 0; i < n; i++)
            {
                var part = parts[rnd.Next(parts.Count)];
                var d = defs[rnd.Next(defs.Length)];
                p.TakeDamage(new DamageInfo(d, 3f + rnd.Next(4), 0f, -1f, null, part));
            }
        }
    }
}
#endif
